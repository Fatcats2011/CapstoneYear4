using System.Collections.Generic;

/// <summary>One line of a loading page: a strings key and the numbers its {0}.. slots take (never text built in code)</summary>
public readonly struct LoadingLine
{
    public readonly string Key;
    public readonly object[] Args;

    public LoadingLine(string key, params object[] args)
    {
        Key = key;
        Args = args ?? new object[0];
    }

    public bool IsEmpty => string.IsNullOrEmpty(Key);

    public string Text => IsEmpty ? "" : Loc.Get(Key, Args);
}

/// <summary>What a loading screen says: LoadingContent builds it, LoadingScreenView only draws it</summary>
public sealed class LoadingPage
{
    /// <summary>The title key: the mode's name (GameModes.Key) or the golden order's</summary>
    public string TitleKey;
    /// <summary>How to win: empty Key on the golden page</summary>
    public LoadingLine Win;
    /// <summary>The three rule tiles, or none on a leaderboard-only page</summary>
    public LoadingLine[] Tiles = new LoadingLine[0];
    /// <summary>What differs from normal, already localized (HouseRules.Modifiers, as the lobby card shows it)</summary>
    public List<string> Badges = new List<string>();
    /// <summary>The tip line's list: at least MIN_TIPS</summary>
    public LoadingLine[] Tips = new LoadingLine[0];
    /// <summary>A golden load with no golden round to show: only the leaderboard</summary>
    public bool LeaderboardOnly;
}

/// <summary>
/// What the loading screens say before a match and before the golden round (docs/superpowers/specs/2026-12-19-loading-screens-design.md).
/// Pure: the page for some rules, with no scene. Every line is a strings key; numbers are slots filled from the game's own constants.
///
/// Truth check (each line against the code that makes it true; the spec's drafts were corrected where marked):
/// Win lines
///  - Standard, Gold Rush "earn the most money": both score in money (deliveries; StealValueRules prices), rules.desc.standard "RICHEST WINS".
///  - Kings Crown "hold the crown the longest": TimedModeRules.CROWN_POINTS_PER_SECOND, rules.desc.kingscrown "LONGEST REIGN WINS".
///  - Infection "earn the most points": free players earn THIEF_POINTS_PER_SECOND, hunters CATCH_POINTS (TimedModeRules).
///  - Hot Potato "be the last player left": TimedModeRules.EndsEarly (at most one player still in), rules.desc.hotpotato "OUTLAST EVERYONE".
/// Tiles
///  - Standard 1-3: pick up, deliver, boost into a rival = steal (rules.desc.standard). Steals off: HARDER ORDERS PAY MORE
///    (StealValueRules.EASY 55 / MEDIUM 65 / HARD 80).
///  - Gold Rush 1: MotherLode, LODE_WORTH; 2: nuggets, NUGGET_SPACING / NUGGET_WORTH; 3: GoldRushRules.RUSH_HOUR_SECONDS
///    (IsRushHour: "each steal counts twice"). Reworded to "STEALS ARE DOUBLE IN THE LAST {0} SECONDS" for the eight-word limit.
///  - Kings Crown 1-3: crown, CROWN_POINTS_PER_SECOND, boost into the holder takes it (mode.start.kingscrown).
///  - Infection 1-3: one starts infected, boost spreads it (mode.start.infection), free players earn THIEF_POINTS_PER_SECOND.
///  - Hot Potato 1: DROPPED "hidden timer": the fuse is not hidden (TimedModeRules.FuseSeconds counts down on the package and
///    the HUD clock), now "WITH A COUNTDOWN" as rules.desc.hotpotato says; 2: any bump passes it (PotatoPass in TimedModeRules);
///    3: the holder is out when ModeMatch's fuse ends (now >= FuseEnd).
/// Tips
///  - Standard: StealValueRules.Worth doubles per steal; Pay gives STEAL_PAY the first time a seat takes an order (so "the first
///    time", not "at once" every time); Swell grows a stolen package (up to 4 steals); harder orders pay more (Price).
///    Drift speed: BallDriving driftBoost1.. ; the ring: BoostRing glows when full.
///  - Gold Rush: LODE_CARRY_FORCE slows the carrier (BallDriving); nuggets; RUSH_HOUR_SECONDS.
///  - Kings Crown: points only while held; ModeVisuals "its holder's boost recharges slower"; TimedModeRules.CROWN_SAFE_SECONDS.
///  - Infection: ModeVisuals INFECTED_BODY (everyone infected is the same white); CATCH_POINTS; THIEF_POINTS_PER_SECOND.
///  - Hot Potato: any bump passes; PASS_BONUS; POTATO_FORCE (1.15 engine).
///  - Golden: StealValueRules.Worth never doubles the golden order (it keeps its value when stolen, "grows with the time it
///    is held"); BallDriving handsFullBoostRechargeTime (carrying any package).
///  - DROPPED draft tips: "you can boost through buildings" (Kings Crown, Infection: PhaseType.OnlyInBuilding makes it depend on
///    the player's phase state, not a plain rule); "falling in water does not stop the timer" and "the package glows brighter
///    when the timer is nearly over" (Hot Potato: the water case is not in the code I could check; the glow is the pillar's
///    pink, and the ticking is what speeds up: TimedModeRules.TickInterval 1 s down to 0.15 s).
/// </summary>
public static class LoadingContent
{
    /// <summary>No tip list is shorter than this</summary>
    public const int MIN_TIPS = 3;

    /// <summary>True tips for any mode: they top up a short list</summary>
    public static readonly string[] GeneralTips =
    {
        "loading.tip.general.1",
        "loading.tip.general.2",
        "loading.tip.general.3",
    };

    /// <summary>The page before a match: the mode, how to win, three tiles, the badges, the tips</summary>
    public static LoadingPage PreMatch(HouseRules rules)
    {
        string mode = rules.Mode.ToString().ToLowerInvariant();
        LoadingPage page = new LoadingPage
        {
            TitleKey = GameModes.Key(rules.Mode),
            Win = new LoadingLine("loading.win." + mode),
            Badges = rules.Modifiers,
        };

        List<LoadingLine> tips = new List<LoadingLine>();
        switch (rules.Mode)
        {
            case GameMode.GoldRush:
                page.Tiles = Tiles(mode, 1, 2, null, new LoadingLine("loading.tile.goldrush.3", (int)GoldRushRules.RUSH_HOUR_SECONDS));
                tips.Add(new LoadingLine("loading.tip.goldrush.1"));
                tips.Add(new LoadingLine("loading.tip.goldrush.2"));
                tips.Add(new LoadingLine("loading.tip.goldrush.3", (int)GoldRushRules.RUSH_HOUR_SECONDS));
                break;
            case GameMode.KingsCrown:
                page.Tiles = Tiles(mode, 1, 2, 3);
                tips.Add(new LoadingLine("loading.tip.kingscrown.1"));
                tips.Add(new LoadingLine("loading.tip.kingscrown.2"));
                tips.Add(new LoadingLine("loading.tip.kingscrown.3", (int)TimedModeRules.CROWN_SAFE_SECONDS));
                break;
            case GameMode.Infection:
                page.Tiles = Tiles(mode, 1, 2, 3);
                tips.Add(new LoadingLine("loading.tip.infection.1"));
                tips.Add(new LoadingLine("loading.tip.infection.2", TimedModeRules.CATCH_POINTS));
                tips.Add(new LoadingLine("loading.tip.infection.3", (int)TimedModeRules.THIEF_POINTS_PER_SECOND));
                break;
            case GameMode.HotPotato:
                page.Tiles = Tiles(mode, 1, 2, 3);
                tips.Add(new LoadingLine("loading.tip.hotpotato.1"));
                tips.Add(new LoadingLine("loading.tip.hotpotato.2", (int)TimedModeRules.PASS_BONUS));
                tips.Add(new LoadingLine("loading.tip.hotpotato.3"));
                break;
            default:
                page.Tiles = Tiles(mode, 1, 2, null, new LoadingLine(rules.StealsOn ? "loading.tile.standard.3" : "loading.tile.standard.nosteals"));
                if (rules.StealsOn)
                {
                    tips.Add(new LoadingLine("loading.tip.standard.1"));
                    tips.Add(new LoadingLine("loading.tip.standard.2"));
                    tips.Add(new LoadingLine("loading.tip.standard.3"));
                }
                tips.Add(new LoadingLine("loading.tip.standard.4"));
                tips.Add(new LoadingLine(GeneralTips[0]));
                tips.Add(new LoadingLine(GeneralTips[1]));
                break;
        }

        page.Tips = TopUp(tips);
        return page;
    }

    /// <summary>
    /// The page before the golden round: three tiles and the golden tips; with no golden round (it is off, or a timed mode
    /// passes through on its way to the results) only the leaderboard
    /// </summary>
    public static LoadingPage Golden(HouseRules rules)
    {
        // With no golden round it is not "GOLDEN ORDER": the standings on the way to the results
        LoadingPage page = new LoadingPage { TitleKey = rules.GoldenOn ? "rules.golden" : "word.results", Win = new LoadingLine("") };
        List<LoadingLine> tips = new List<LoadingLine>();
        if (!rules.GoldenOn)
        {
            page.LeaderboardOnly = true;
        }
        else
        {
            // With steals off a bump takes nothing: no steal tile, no steal tip
            page.Tiles = new[]
            {
                new LoadingLine("loading.golden.tile.1"),
                new LoadingLine("loading.golden.tile.2"),
                new LoadingLine(rules.StealsOn ? "loading.golden.tile.3" : "loading.golden.tile.nosteals"),
            };
            if (rules.StealsOn)
                tips.Add(new LoadingLine("loading.tip.golden.1"));
            tips.Add(new LoadingLine("loading.tip.golden.2"));
            tips.Add(new LoadingLine("loading.tip.golden.3"));
        }

        page.Tips = TopUp(tips);
        return page;
    }

    static LoadingLine[] Tiles(string mode, int a, int b, int? c, LoadingLine? third = null)
    {
        return new[]
        {
            new LoadingLine("loading.tile." + mode + "." + a),
            new LoadingLine("loading.tile." + mode + "." + b),
            third ?? new LoadingLine("loading.tile." + mode + "." + c),
        };
    }

    // A list under MIN_TIPS takes true general tips it doesn't have yet
    static LoadingLine[] TopUp(List<LoadingLine> tips)
    {
        foreach (string key in GeneralTips)
        {
            if (tips.Count >= MIN_TIPS)
                break;
            if (!tips.Exists(t => t.Key == key))
                tips.Add(new LoadingLine(key));
        }

        return tips.ToArray();
    }
}
