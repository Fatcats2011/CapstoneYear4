using System;
using System.Collections.Generic;

/// <summary>How a match's waves last (MATCH RULES)</summary>
public enum MatchLength { Short, Normal, Long }

/// <summary>How hard players bounce off walls and other hard objects (the Bounce mutator): Normal is today's game</summary>
public enum BounceLevel { Low, Normal, High }

/// <summary>
/// The match rules the host sets in player select or Dispatch (Start opens MATCH RULES): the mode, the waves' length
/// and count, whether boosting into a rival steals, whether the match ends with the golden round, whether empty online
/// seats fill with bots, and the mutators (speed, gravity, bounce, round timer). Normal is today's game. Which rules a
/// mode uses is ModeRules' table; the game reads the effective values (StealsOn, GoldenOn, WavesPlayed...). Online,
/// the host shares the packed rules with clients (OnlineMatch.rules) so every machine plays the same mode and physics.
/// A public lobby always plays normal. See docs/superpowers/specs/2026-10-24-match-rules-design.md and
/// docs/game-modes-ideas.md
/// </summary>
public readonly struct HouseRules : IEquatable<HouseRules>
{
    public static readonly int[] SpeedChoices = { 50, 75, 100, 125, 150, 200 };
    public static readonly int[] WaveChoices = { 1, 2, 3, 4, 5, 6 };
    public static readonly int[] RoundChoices = { 2, 3, 5 };
    public const int DEFAULT_WAVES = 3;
    public const int DEFAULT_SPEED = 100;
    public const int DEFAULT_ROUND = 3;
    /// <summary>Gravity's multiples of the project's: the Low and High gravity mutators</summary>
    public const float LOW_GRAVITY = 0.5f, HIGH_GRAVITY = 1.6f;

    public readonly MatchLength Length;
    public readonly bool Steals;
    public readonly bool GoldenOrder;
    /// <summary>Whether a match with empty seats fills them with CPU bots: online (BotFill) and local (LocalBots)</summary>
    public readonly bool Bots;
    public readonly GameMode Mode;
    /// <summary>How many waves a match with deliveries has</summary>
    public readonly int Waves;
    /// <summary>Everyone's driving force, in percent</summary>
    public readonly int SpeedPercent;
    /// <summary>Gravity: low and high are exclusive (the panel's one Gravity row); neither is normal</summary>
    public readonly bool LowGravity;
    public readonly bool HighGravity;
    /// <summary>How hard players bounce off walls and hard objects</summary>
    public readonly BounceLevel Bounce;
    /// <summary>How long a match without waves lasts, in minutes</summary>
    public readonly int RoundMinutes;
    /// <summary>Whether a local match opens with the tutorial (online never has one): off, its area is gone too (TutorialAreaDisabler)</summary>
    public readonly bool Tutorial;
    /// <summary>The CPU drivers' difficulty: false is Normal (the older, gentler driver), true Hard (BotDriver.UsePlanner)</summary>
    public readonly bool HardBots;

    public static readonly HouseRules Normal = new HouseRules(MatchLength.Normal, true, true, true);

    /// <summary>The rules the host picked (from settings.cfg and the panel)</summary>
    public static HouseRules Current = Normal;

    /// <summary>The rules this match plays by: Current, or normal in a public lobby. Set as the match starts (OrderManager; a client: OnlineGame)</summary>
    public static HouseRules Playing = Normal;

    public HouseRules(MatchLength length, bool steals, bool goldenOrder, bool bots = true, GameMode mode = GameMode.Standard,
        int waves = DEFAULT_WAVES, int speedPercent = DEFAULT_SPEED, bool lowGravity = false, int roundMinutes = DEFAULT_ROUND,
        bool highGravity = false, BounceLevel bounce = BounceLevel.Normal, bool tutorial = true,
        bool hardBots = false)
    {
        Length = length;
        Steals = steals;
        GoldenOrder = goldenOrder;
        Bots = bots;
        Mode = mode;
        Waves = waves;
        SpeedPercent = speedPercent;
        LowGravity = lowGravity;
        HighGravity = highGravity && !lowGravity; // one or the other
        RoundMinutes = roundMinutes;
        Bounce = bounce;
        Tutorial = tutorial;
        HardBots = hardBots;
    }

    /// <summary>How much longer than normal each wave lasts</summary>
    public float WaveFactor => Length == MatchLength.Short ? 0.75f : Length == MatchLength.Long ? 1.5f : 1f;

    /// <summary>Whether boosting into a rival steals: the mode may lock it on or have none</summary>
    public bool StealsOn => Effective(Rule.Steals, Steals);
    /// <summary>Whether the match ends with the golden round: only modes with deliveries have one</summary>
    public bool GoldenOn => Effective(Rule.GoldenOrder, GoldenOrder);
    /// <summary>How many waves are played: a mode without deliveries plays one, as long as its Round Timer (OrderManager.WaveLength)</summary>
    public int WavesPlayed => ModeRules.HasDeliveries(Mode) ? Waves : 1;
    public float SpeedScale => SpeedPercent / 100f;
    public float GravityScale => LowGravity ? LOW_GRAVITY : HighGravity ? HIGH_GRAVITY : 1f;

    /// <summary>Not the game as designed: another mode, or a mutator changed (the panel says so)</summary>
    public bool IsExperimental => Mode != GameMode.Standard || Waves != DEFAULT_WAVES || SpeedPercent != DEFAULT_SPEED || LowGravity || HighGravity || Bounce != BounceLevel.Normal;

    bool Effective(Rule rule, bool picked)
    {
        RuleShow show = ModeRules.For(Mode, rule);
        return show == RuleShow.LockedOn || (show == RuleShow.Shown && picked);
    }

    /// <summary>The modifier names that differ from normal, for the lobby's card ("SHORT", "SPEED 150%"), without the mode</summary>
    public List<string> Modifiers
    {
        get
        {
            List<string> parts = new List<string>();
            if (Shows(Rule.WaveLength) && Length != MatchLength.Normal)
                parts.Add(Loc.Get(Length == MatchLength.Short ? "rules.length.short" : "rules.length.long"));
            if (Shows(Rule.Steals) && !Steals)
                parts.Add(Loc.Get("rules.nosteals"));
            if (Shows(Rule.GoldenOrder) && !GoldenOrder)
                parts.Add(Loc.Get("rules.nogolden"));
            if (!Bots)
                parts.Add(Loc.Get("rules.nobots"));
            else if (HardBots)
                parts.Add(Loc.Get("rules.summary.hardbots"));
            if (SpeedPercent != DEFAULT_SPEED)
                parts.Add(Loc.Get("rules.summary.speed", SpeedPercent));
            if (LowGravity)
                parts.Add(Loc.Get("rules.lowgravity"));
            if (HighGravity)
                parts.Add(Loc.Get("rules.highgravity"));
            if (Bounce != BounceLevel.Normal)
                parts.Add(Loc.Get(Bounce == BounceLevel.Low ? "rules.summary.lowbounce" : "rules.summary.highbounce"));
            if (Shows(Rule.Waves) && Waves != DEFAULT_WAVES)
                parts.Add(Loc.Get("rules.summary.waves", Waves));
            if (Shows(Rule.RoundTimer) && RoundMinutes != DEFAULT_ROUND)
                parts.Add(Loc.Get("rules.summary.round", RoundMinutes));
            return parts;
        }
    }

    /// <summary>The rules a match plays by: a public lobby's are always normal</summary>
    public HouseRules ForMatch(bool publicLobby)
    {
        return publicLobby ? Normal : this;
    }

    /// <summary>What differs from normal, in a line ("GOLD RUSH · SHORT · NO STEALS"); "" for normal</summary>
    public string Summary
    {
        get
        {
            List<string> parts = Modifiers;
            if (Mode != GameMode.Standard)
                parts.Insert(0, Loc.Get(GameModes.Key(Mode)));
            return string.Join(" · ", parts);
        }
    }

    bool Shows(Rule rule) => ModeRules.For(Mode, rule) == RuleShow.Shown;

    /// <summary>
    /// The saved rules, as the menus load. Every pick lasts until the player changes it (playtest, 2026-12-12: they were
    /// cleared after each match): through the results, the lobby, a rematch and the next match
    /// </summary>
    public static void LoadSaved(GameSettings settings)
    {
        Current = From(settings);
    }

    /// <summary>The rules saved in settings.cfg</summary>
    public static HouseRules From(GameSettings settings)
    {
        return new HouseRules((MatchLength)settings.matchLength, settings.steals == 1, settings.goldenOrder == 1, settings.bots == 1,
            (GameMode)settings.mode, settings.waves, settings.speed, settings.lowGravity == 1, settings.roundMinutes,
            settings.highGravity == 1, (BounceLevel)settings.bounce, settings.tutorial == 1, settings.hardBots == 1);
    }

    /// <summary>Puts the rules in the settings, to be saved</summary>
    public void Into(GameSettings settings)
    {
        settings.matchLength = (int)Length;
        settings.steals = Steals ? 1 : 0;
        settings.goldenOrder = GoldenOrder ? 1 : 0;
        settings.bots = Bots ? 1 : 0;
        settings.mode = (int)Mode;
        settings.waves = Waves;
        settings.speed = SpeedPercent;
        settings.lowGravity = LowGravity ? 1 : 0;
        settings.highGravity = HighGravity ? 1 : 0;
        settings.bounce = (int)Bounce;
        settings.roundMinutes = RoundMinutes;
        settings.tutorial = Tutorial ? 1 : 0;
        settings.hardBots = HardBots ? 1 : 0;
    }

    /// <summary>The rules in one int, for the host to share (OnlineMatch.rules)</summary>
    public int Pack()
    {
        return (int)Mode | (int)Length << 3 | (Steals ? 1 : 0) << 5 | (GoldenOrder ? 1 : 0) << 6 | (Bots ? 1 : 0) << 7
            | (Waves & 7) << 8 | (SpeedPercent & 0xFF) << 11 | (LowGravity ? 1 : 0) << 19 | (RoundMinutes & 0xF) << 20
            | (HighGravity ? 1 : 0) << 24 | ((int)Bounce & 3) << 25 | (Tutorial ? 0 : 1) << 27
            | (HardBots ? 1 : 0) << 28;
    }

    /// <summary>The rules from Pack. Another machine could send anything, so values outside the choices become the nearest one</summary>
    public static HouseRules Unpack(int packed)
    {
        int mode = packed & 7;
        int length = packed >> 3 & 3;
        return new HouseRules(length > (int)MatchLength.Long ? MatchLength.Normal : (MatchLength)length,
            (packed >> 5 & 1) == 1, (packed >> 6 & 1) == 1, (packed >> 7 & 1) == 1,
            mode > (int)GameMode.HotPotato ? GameMode.Standard : (GameMode)mode,
            Nearest(WaveChoices, packed >> 8 & 7), Nearest(SpeedChoices, packed >> 11 & 0xFF), (packed >> 19 & 1) == 1,
            Nearest(RoundChoices, packed >> 20 & 0xF), (packed >> 24 & 1) == 1, BounceFrom(packed >> 25 & 3), (packed >> 27 & 1) == 0,
            (packed >> 28 & 1) == 1);
    }

    // Anything outside the choices (another machine could send 3) is normal
    static BounceLevel BounceFrom(int value) => value >= 0 && value <= (int)BounceLevel.High ? (BounceLevel)value : BounceLevel.Normal;

    /// <summary>An online client, as the host's match begins: plays the host's rules, physics included</summary>
    public static void FollowHost(int packed)
    {
        Playing = Unpack(packed);
        MatchPhysics.Apply(Playing);
    }

    /// <summary>The choice nearest a value (ties go to the smaller one), for clamping saved values</summary>
    public static int Nearest(int[] choices, int value)
    {
        int best = choices[0];
        foreach (int choice in choices)
        {
            if (Math.Abs(choice - value) < Math.Abs(best - value))
                best = choice;
        }
        return best;
    }

    public bool Equals(HouseRules other)
    {
        return Length == other.Length && Steals == other.Steals && GoldenOrder == other.GoldenOrder && Bots == other.Bots
            && Mode == other.Mode && Waves == other.Waves && SpeedPercent == other.SpeedPercent && LowGravity == other.LowGravity
            && RoundMinutes == other.RoundMinutes && HighGravity == other.HighGravity && Bounce == other.Bounce && Tutorial == other.Tutorial
            && HardBots == other.HardBots;
    }

    public override bool Equals(object obj) { return obj is HouseRules other && Equals(other); }
    public override int GetHashCode() { return Pack(); }
    public override string ToString() { return Summary == "" ? Loc.Get("rules.length.normal") : Summary; }
}
