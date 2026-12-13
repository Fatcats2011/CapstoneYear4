using System.Collections.Generic;
using UnityEngine;

/// <summary>Something a player can feel in their pad. Each kind has one pattern (HapticRules.Pattern)</summary>
public enum HapticKind : byte
{
    None,
    // Settings
    Sample,
    // The match's clock
    Countdown, Go, Heartbeat, FuseTick,
    // Driving
    Scrape, WallHit, Bump, BumpVictim, Clash, HopTick, Land, DriftRelease, Boost, PadBoost, Warn,
    // The river
    Splash, Respawn,
    // Orders
    Pickup, Deliver, Steal, Robbed, GoldenPickup, GoldenDeliver,
    // Timed modes and Gold Rush
    CrownTaken, CrownLost, Infected, Caught, LastFree, PotatoYours, PotatoPassed, LodeGrab, LodeDeliver, Nugget,
    // Driving, added later: knocking a loose thing over (a bin, a can, a sign)
    Kick,
    // The lobby: readying up (Player Select, Dispatch). Played straight on the pad (Haptics.Play): it's no match moment
    Ready
}

/// <summary>Options → Accessibility → Rumble: how hard pads shake (HapticRules.Factor)</summary>
public enum RumbleLevel : byte { Off, Low, Normal, Strong }

/// <summary>One step of a pattern: the pad's two motors (0 to 1; low is the heavy one, high the buzzy one) for a time</summary>
public readonly struct HapticStep
{
    public readonly float Low, High, Seconds;

    public HapticStep(float low, float high, float seconds)
    {
        Low = low;
        High = high;
        Seconds = seconds;
    }
}

/// <summary>
/// A pattern: its steps in order, how much it matters (a higher priority cuts in over a lower one, never the other way)
/// and the fewest seconds between two starts of it (so constant scraping or a cluster of nuggets doesn't buzz nonstop)
/// </summary>
public sealed class HapticPattern
{
    public readonly HapticStep[] Steps;
    public readonly int Priority;
    public readonly float MinGap;

    public HapticPattern(int priority, float minGap, params HapticStep[] steps)
    {
        Priority = priority;
        MinGap = minGap;
        Steps = steps;
    }

    /// <summary>All its steps' seconds</summary>
    public float Duration
    {
        get
        {
            float total = 0f;
            foreach (HapticStep step in Steps)
                total += step.Seconds;
            return total;
        }
    }
}

/// <summary>
/// How every moment feels in a pad. Every number is here, to tune in playtests:
/// - Pattern: each kind's steps, priority and gap. A pulse plays over the held rumble (a drift's: DriftHold), the
///   stronger motor of the two winning, and the held rumble comes back after it.
/// - CutsIn, Throttled: whether a new pulse starts over the one playing, or too soon after its last start.
/// - ImpactScale, WallKind, LandingKind, LandingScale, BumpVictim: how hard a hit, a bump or a landing feels.
/// - Factor, Motor: the Rumble setting's strength (OFF / LOW / NORMAL / STRONG), and the saved setting's two lines.
/// - Feels, MatchLive: whose pad shakes (a player on this machine with a pad: never a CPU driver, another machine's player
///   or the keyboard) and when (in a match, not paused, not the results or the menus).
/// - CountdownBeat, HeartbeatCrossed, FuseCrossed: the 3, 2, 1, GO, the last ten seconds and the potato's fuse.
/// Haptics plays them; Rumbler is each player's.
/// </summary>
public static class HapticRules
{
    // Priorities, low to high: the clock's ticks under everything, a hit over a tick, what happened to the player's
    // orders and mode role over driving, the golden order over all
    public const int PRIORITY_TICK = 0, PRIORITY_LIGHT = 2, PRIORITY_DRIVING = 3, PRIORITY_ACTION = 4, PRIORITY_HIT = 5,
        PRIORITY_EVENT = 6, PRIORITY_BIG = 7, PRIORITY_GOLDEN = 8, PRIORITY_TOP = 9;

    static readonly Dictionary<HapticKind, HapticPattern> patterns = new Dictionary<HapticKind, HapticPattern>
    {
        // A short pulse on the pad that changed the setting, at its new strength
        { HapticKind.Sample, new HapticPattern(PRIORITY_TOP, 0f, S(0.5f, 0.8f, 0.25f)) },

        // 3, 2, 1: light ticks; GO: a firm pulse
        { HapticKind.Countdown, new HapticPattern(PRIORITY_LIGHT, 0.5f, S(0.15f, 0.3f, 0.08f)) },
        { HapticKind.Go, new HapticPattern(PRIORITY_ACTION, 0f, S(0.5f, 0.85f, 0.25f)) },
        // The last ten seconds: a soft heartbeat (lub-dub) on the heavy motor, under everything else
        { HapticKind.Heartbeat, new HapticPattern(PRIORITY_TICK, 0.5f, S(0.25f, 0f, 0.07f), S(0f, 0f, 0.1f), S(0.15f, 0f, 0.07f)) },
        // Hot Potato: the holder's fuse in its last seconds
        { HapticKind.FuseTick, new HapticPattern(PRIORITY_LIGHT, 0.5f, S(0.2f, 0.5f, 0.06f)) },

        // A scrape along a wall: a light buzz. A solid hit: a thud and its echo (both scaled by the impact speed)
        { HapticKind.Scrape, new HapticPattern(PRIORITY_DRIVING - 2, 0.4f, S(0.05f, 0.3f, 0.08f)) },
        { HapticKind.WallHit, new HapticPattern(PRIORITY_DRIVING, 0.3f, S(0.8f, 0.6f, 0.12f), S(0.3f, 0.15f, 0.12f)) },
        // Running into another scooter (scaled); the one who was hit feels more. Both boosting: a clash, hard
        { HapticKind.Bump, new HapticPattern(PRIORITY_DRIVING, 0.35f, S(0.4f, 0.5f, 0.1f), S(0.1f, 0.15f, 0.08f)) },
        { HapticKind.BumpVictim, new HapticPattern(PRIORITY_HIT, 0.35f, S(0.7f, 0.8f, 0.15f), S(0.25f, 0.3f, 0.15f)) },
        { HapticKind.Clash, new HapticPattern(PRIORITY_HIT, 0.3f, S(0.8f, 1f, 0.2f), S(0.3f, 0.4f, 0.15f)) },
        // Knocking a loose thing over: very faint, never a buzz however many (playtest, 2026-12-11)
        { HapticKind.Kick, new HapticPattern(PRIORITY_TICK, 0.25f, S(0.03f, 0.12f, 0.05f)) },
        // Landing: a tick for a short hop, a scaled thump after real airtime
        { HapticKind.HopTick, new HapticPattern(PRIORITY_DRIVING - 2, 0.3f, S(0.1f, 0.2f, 0.05f)) },
        { HapticKind.Land, new HapticPattern(PRIORITY_DRIVING, 0.3f, S(0.6f, 0.4f, 0.1f), S(0.2f, 0.1f, 0.12f)) },
        // A drift's boost as it's let go (as it always was)
        { HapticKind.DriftRelease, new HapticPattern(PRIORITY_ACTION, 0f, S(0.3f, 0.65f, 0.3f)) },
        // The horn boost: punchy, with a short tail (it was a full second at 0.45 / 0.9)
        { HapticKind.Boost, new HapticPattern(PRIORITY_ACTION, 0f, S(0.45f, 0.9f, 0.2f), S(0.2f, 0.45f, 0.15f)) },
        // A boost pad, and a rival boosting at this player (RivalWarning): short and light (as they always were)
        { HapticKind.PadBoost, new HapticPattern(PRIORITY_LIGHT, 0.5f, S(0.2f, 0.4f, 0.15f)) },
        { HapticKind.Warn, new HapticPattern(PRIORITY_DRIVING, 0.5f, S(0.3f, 0.5f, 0.15f)) },

        // In the river: a heavy splash, fading out. Back on the road: a light tick
        { HapticKind.Splash, new HapticPattern(PRIORITY_BIG, 0f, S(1f, 0.8f, 0.18f), S(0.6f, 0.3f, 0.2f), S(0.3f, 0.1f, 0.25f), S(0.1f, 0f, 0.25f)) },
        { HapticKind.Respawn, new HapticPattern(PRIORITY_LIGHT, 0f, S(0.1f, 0.35f, 0.08f)) },

        // A package: a short crisp tick up, a satisfying two-beat delivered
        // Readying up in the lobby: a firm double tap (playtest, 2026-12-11)
        { HapticKind.Ready, new HapticPattern(PRIORITY_ACTION, 0.3f, S(0.3f, 0.65f, 0.08f), S(0f, 0f, 0.06f), S(0.45f, 0.85f, 0.12f)) },
        { HapticKind.Pickup, new HapticPattern(PRIORITY_LIGHT, 0.15f, S(0.1f, 0.5f, 0.07f)) },
        { HapticKind.Deliver, new HapticPattern(PRIORITY_ACTION, 0f, S(0.25f, 0.6f, 0.08f), S(0f, 0f, 0.07f), S(0.4f, 0.85f, 0.12f)) },
        // A steal (as it always was): the thief a short spike, the one robbed longer and harder
        { HapticKind.Steal, new HapticPattern(PRIORITY_EVENT, 0f, S(0.7f, 1f, 0.2f)) },
        { HapticKind.Robbed, new HapticPattern(PRIORITY_BIG, 0f, S(0.8f, 1f, 0.4f)) },
        // The golden order: big
        { HapticKind.GoldenPickup, new HapticPattern(PRIORITY_GOLDEN, 0f, S(0.6f, 1f, 0.25f), S(0f, 0f, 0.08f), S(0.5f, 0.9f, 0.2f), S(0.2f, 0.3f, 0.3f)) },
        { HapticKind.GoldenDeliver, new HapticPattern(PRIORITY_TOP, 0f, S(0.4f, 0.8f, 0.1f), S(0f, 0f, 0.06f), S(0.6f, 1f, 0.15f), S(0f, 0f, 0.06f), S(1f, 1f, 0.35f), S(0.3f, 0.3f, 0.3f)) },

        // Kings Crown: the crown is yours (a rising double), or taken from you (a heavy drop)
        { HapticKind.CrownTaken, new HapticPattern(PRIORITY_EVENT, 0f, S(0.35f, 0.8f, 0.1f), S(0f, 0f, 0.06f), S(0.5f, 1f, 0.18f)) },
        { HapticKind.CrownLost, new HapticPattern(PRIORITY_BIG, 0f, S(0.8f, 0.6f, 0.3f), S(0.3f, 0.2f, 0.2f)) },
        // Infection: infected (a heavy double knock), caught someone (a sharp pulse), the last one free (two light taps)
        { HapticKind.Infected, new HapticPattern(PRIORITY_BIG, 0f, S(0.9f, 0.5f, 0.15f), S(0.2f, 0.1f, 0.08f), S(0.6f, 0.3f, 0.25f)) },
        { HapticKind.Caught, new HapticPattern(PRIORITY_EVENT, 0f, S(0.4f, 0.9f, 0.15f)) },
        { HapticKind.LastFree, new HapticPattern(PRIORITY_ACTION, 0f, S(0.2f, 0.5f, 0.1f), S(0f, 0f, 0.08f), S(0.2f, 0.5f, 0.1f)) },
        // Hot Potato: the potato lands on you (heavy), or you passed it on (light)
        { HapticKind.PotatoYours, new HapticPattern(PRIORITY_BIG, 0f, S(0.7f, 0.9f, 0.2f), S(0.2f, 0.3f, 0.2f)) },
        { HapticKind.PotatoPassed, new HapticPattern(PRIORITY_DRIVING, 0f, S(0.15f, 0.45f, 0.1f)) },
        // Gold Rush: the Mother Lode grabbed and delivered (big), a nugget taken (a tiny tick, never nonstop)
        { HapticKind.LodeGrab, new HapticPattern(PRIORITY_BIG, 0f, S(0.6f, 1f, 0.2f), S(0.2f, 0.4f, 0.25f)) },
        { HapticKind.LodeDeliver, new HapticPattern(PRIORITY_GOLDEN, 0f, S(0.4f, 0.8f, 0.1f), S(0f, 0f, 0.06f), S(0.8f, 1f, 0.3f), S(0.25f, 0.3f, 0.25f)) },
        { HapticKind.Nugget, new HapticPattern(PRIORITY_LIGHT, 0.25f, S(0.05f, 0.4f, 0.05f)) },
    };

    static HapticStep S(float low, float high, float seconds)
    {
        return new HapticStep(low, high, seconds);
    }

    /// <summary>A kind's pattern, or null for None</summary>
    public static HapticPattern Pattern(HapticKind kind)
    {
        return patterns.TryGetValue(kind, out HapticPattern pattern) ? pattern : null;
    }

    // ---- Playing: cut-in, throttle, the motors at a moment ----

    /// <summary>Whether a new pulse starts over the one playing: at least as strong (the same priority: the newer)</summary>
    public static bool CutsIn(int newPriority, bool playing, int playingPriority)
    {
        return !playing || newPriority >= playingPriority;
    }

    /// <summary>Whether a pulse is too soon after its kind's last start (negative: never started) to start again</summary>
    public static bool Throttled(float lastStart, float now, float minGap)
    {
        return lastStart >= 0f && now - lastStart < minGap;
    }

    /// <summary>
    /// The motors a pattern asks for at a time since it started, scaled (0 to 1). False once it is over (motors 0)
    /// </summary>
    public static bool Sample(HapticPattern pattern, float elapsed, float scale, out float low, out float high)
    {
        low = high = 0f;
        if (pattern == null || elapsed < 0f)
            return false;

        float stepEnd = 0f;
        foreach (HapticStep step in pattern.Steps)
        {
            stepEnd += step.Seconds;
            if (elapsed < stepEnd)
            {
                low = Mathf.Clamp01(step.Low * scale);
                high = Mathf.Clamp01(step.High * scale);
                return true;
            }
        }
        return false;
    }

    /// <summary>A pulse over a held rumble: each motor the stronger of the two, so a tick never drops the hold to nothing</summary>
    public static float Mix(float pulse, float held)
    {
        return Mathf.Max(pulse, held);
    }

    // ---- The drift ----

    /// <summary>The low held rumble while drifting, a step up for each drift tier (0 before the first). Ends at the release pulse</summary>
    public static void DriftHold(int tier, out float low, out float high)
    {
        switch (tier)
        {
            case 1: low = 0f; high = 0.1f; return;
            case 2: low = 0.03f; high = 0.14f; return;
            case 3: low = 0.06f; high = 0.2f; return;
            default: low = 0f; high = 0.06f; return;
        }
    }

    /// <summary>The drift release pulse's scale by the tier it reached: the third tier at full</summary>
    public static float DriftReleaseScale(int tier)
    {
        return tier >= 3 ? 1f : tier == 2 ? 0.9f : 0.8f;
    }

    // ---- Hits and landings ----

    /// <summary>Impact speeds in metres a second (into the wall, along the contact's normal): under SCRAPE_SPEED nothing,
    /// under THUD_SPEED a scrape, THUD_SPEED up a hit that is full strength at FULL_SPEED</summary>
    public const float SCRAPE_SPEED = 4f, THUD_SPEED = 10f, FULL_SPEED = 30f;

    /// <summary>A contact whose normal points up more than this is the ground (a landing, not a wall)</summary>
    public const float GROUND_NORMAL_Y = 0.6f;

    /// <summary>The weakest a scaled hit plays at, so the lightest one that counts is still felt</summary>
    public const float MIN_SCALE = 0.35f;

    /// <summary>Bumps: under BUMP_SPEED closing speed nothing; full strength at FULL_SPEED</summary>
    public const float BUMP_SPEED = 3f;

    /// <summary>The other scooter came in this many times faster than this one: this one was hit (BumpVictim)</summary>
    public const float VICTIM_RATIO = 1.2f;

    /// <summary>A hit's scale from its speed: MIN_SCALE at the least that counts, 1 at full</summary>
    public static float ImpactScale(float speed, float least, float full)
    {
        if (speed < least)
            return 0f;
        return Mathf.Lerp(MIN_SCALE, 1f, Mathf.InverseLerp(least, full, speed));
    }

    /// <summary>What hitting scenery at a speed is: nothing, a scrape or a hit. A contact facing up is the ground: nothing</summary>
    public static HapticKind WallKind(float speed, float normalY)
    {
        if (normalY > GROUND_NORMAL_Y || speed < SCRAPE_SPEED)
            return HapticKind.None;
        return speed < THUD_SPEED ? HapticKind.Scrape : HapticKind.WallHit;
    }

    /// <summary>A wall contact's scale: a scrape from light up, a hit from THUD_SPEED to FULL_SPEED</summary>
    public static float WallScale(HapticKind kind, float speed)
    {
        return kind == HapticKind.Scrape ? ImpactScale(speed, SCRAPE_SPEED, THUD_SPEED) : ImpactScale(speed, THUD_SPEED, FULL_SPEED);
    }

    /// <summary>
    /// Whether this scooter was the one hit in a bump: of the closing speed, the other's share is VICTIM_RATIO times
    /// this one's or more (this one's own speed into the other, never below 0)
    /// </summary>
    public static bool BumpVictim(float ownApproach, float closing)
    {
        float own = Mathf.Max(0f, ownApproach);
        float theirs = Mathf.Max(0f, closing - own);
        return theirs > own * VICTIM_RATIO;
    }

    /// <summary>Seconds in the air: under HOP_AIR nothing, under LAND_AIR a tick, LAND_AIR up a landing</summary>
    public const float HOP_AIR = 0.3f, LAND_AIR = 0.6f;

    /// <summary>A landing is full strength at FULL_AIR seconds in the air or FULL_FALL metres a second down</summary>
    public const float FULL_AIR = 2f, SOFT_FALL = 5f, FULL_FALL = 20f;

    /// <summary>What landing after a time in the air is: nothing for a bump in the road, a tick for a hop, a landing</summary>
    public static HapticKind LandingKind(float airTime)
    {
        if (airTime < HOP_AIR)
            return HapticKind.None;
        return airTime < LAND_AIR ? HapticKind.HopTick : HapticKind.Land;
    }

    /// <summary>A landing's scale: the more of its air time or its fall speed (downwards, metres a second)</summary>
    public static float LandingScale(float airTime, float fallSpeed)
    {
        float byAir = Mathf.InverseLerp(LAND_AIR, FULL_AIR, airTime);
        float byFall = Mathf.InverseLerp(SOFT_FALL, FULL_FALL, fallSpeed);
        return Mathf.Lerp(MIN_SCALE, 1f, Mathf.Max(byAir, byFall));
    }

    /// <summary>An online push from another machine's bump (BallDriving.PushFrom): its scale, as a share of a clash's force</summary>
    public static float PushScale(float force, float clashForce)
    {
        if (clashForce <= 0f || force <= 0f)
            return 0f;
        return Mathf.Lerp(MIN_SCALE, 1f, Mathf.Clamp01(force / clashForce));
    }

    // ---- The setting ----

    /// <summary>The motors' scale at each strength: OFF none, LOW half, NORMAL as made, STRONG more (clamped to full)</summary>
    public static float Factor(RumbleLevel level)
    {
        switch (level)
        {
            case RumbleLevel.Off: return 0f;
            case RumbleLevel.Low: return 0.5f;
            case RumbleLevel.Strong: return 1.4f;
            default: return 1f;
        }
    }

    /// <summary>A motor's speed at a strength: never over 1</summary>
    public static float Motor(float wanted, RumbleLevel level)
    {
        return Mathf.Clamp01(wanted * Factor(level));
    }

    /// <summary>
    /// The strength from the saved lines: rumble (1 shakes, 0 never: what older builds saved, which they still read) and
    /// rumblestrength (LOW, NORMAL or STRONG; anything else NORMAL). An old file has no strength line: ON reads as NORMAL
    /// </summary>
    public static RumbleLevel LevelFromSaved(int rumble, int strength)
    {
        if (rumble == 0)
            return RumbleLevel.Off;
        return strength >= (int)RumbleLevel.Low && strength <= (int)RumbleLevel.Strong ? (RumbleLevel)strength : RumbleLevel.Normal;
    }

    /// <summary>The rumble line saved for a strength: 0 for OFF, else 1</summary>
    public static int SavedRumble(RumbleLevel level)
    {
        return level == RumbleLevel.Off ? 0 : 1;
    }

    /// <summary>The strength line saved for a strength: OFF keeps the one before, so turning it back on finds it</summary>
    public static int SavedStrength(RumbleLevel level, int before)
    {
        return level == RumbleLevel.Off ? before : (int)level;
    }

    /// <summary>The setting's strings.csv key for each strength</summary>
    public static string LevelKey(RumbleLevel level)
    {
        switch (level)
        {
            case RumbleLevel.Off: return "word.off";
            case RumbleLevel.Low: return "options.rumble.low";
            case RumbleLevel.Strong: return "options.rumble.strong";
            default: return "options.rumble.normal";
        }
    }

    // ---- Whose pad, and when ----

    /// <summary>Whether a player's pad shakes: a pad on this machine, never a CPU driver's seat or another machine's player</summary>
    public static bool Feels(bool hasPad, bool isBot, bool isRemote)
    {
        return hasPad && !isBot && !isRemote;
    }

    /// <summary>Whether match moments shake pads now: from the opening cutscene to the golden round, not paused</summary>
    public static bool MatchLive(GameState state, bool paused)
    {
        if (paused)
            return false;
        switch (state)
        {
            case GameState.StartingCutscene:
            case GameState.Tutorial:
            case GameState.Begin:
            case GameState.MainLoop:
            case GameState.GoldenCutscene:
            case GameState.FinalPackage:
                return true;
            default:
                return false;
        }
    }

    // ---- The clock ----

    /// <summary>How long GO lasts as a beat after the controls are handed over, in seconds</summary>
    public const float GO_WINDOW = 0.5f;

    /// <summary>
    /// The 3, 2, 1 before the players drive (PlayerInstantiate.DrivingFrom, DRIVE_COUNTDOWN long): 3, 2 or 1 in its
    /// seconds, 0 for GO just after, -1 otherwise
    /// </summary>
    public static int CountdownBeat(float drivingFrom, float countdown, float now)
    {
        float left = drivingFrom - now;
        if (left > countdown || left <= -GO_WINDOW)
            return -1;
        if (left <= 0f)
            return 0;
        return Mathf.Clamp(Mathf.CeilToInt(left), 1, Mathf.CeilToInt(countdown));
    }

    /// <summary>The last seconds of the round's clock that beat</summary>
    public const float HEARTBEAT_SECONDS = 10f;

    /// <summary>
    /// Whether the round's clock crossed a whole second inside its last HEARTBEAT_SECONDS between two looks (the big
    /// on-screen countdown's digits: 9 to 0). A first look (NaN) is never a crossing
    /// </summary>
    public static bool HeartbeatCrossed(float before, float now)
    {
        if (float.IsNaN(before) || now >= before || now <= 0f || now >= HEARTBEAT_SECONDS)
            return false;
        return Mathf.FloorToInt(now) != Mathf.FloorToInt(before);
    }

    /// <summary>Hot Potato: the fuse's last seconds that tick in the holder's pad</summary>
    public const int FUSE_SECONDS = 5;

    /// <summary>Whether the fuse's whole seconds left (TimedModeRules.FuseSeconds) changed into its last FUSE_SECONDS</summary>
    public static bool FuseCrossed(int before, int now)
    {
        return now != before && now >= 1 && now <= FUSE_SECONDS;
    }
}
