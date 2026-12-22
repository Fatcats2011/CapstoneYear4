using System.Collections.Generic;

/// <summary>
/// The numbers and pure rules of the modes without deliveries (Kings Crown, Infection, Hot Potato): every number is here,
/// to tune in playtests. ModeMatch runs them on the authority. See docs/game-modes-ideas.md
/// </summary>
public static class TimedModeRules
{
    // Kings Crown
    /// <summary>Points a second for holding the crown</summary>
    public const float CROWN_POINTS_PER_SECOND = 10f;
    /// <summary>How close (m) a ball must come to the crown lying on the road to take it</summary>
    public const float CROWN_PICKUP_REACH = 5f;
    /// <summary>Seconds a new holder can't lose the crown (no instant steal-backs)</summary>
    public const float CROWN_SAFE_SECONDS = 2f;
    /// <summary>Seconds a holder who fell off the map can't take the crown back from where it dropped (their respawn takes about 7)</summary>
    public const float CROWN_DROP_REFUSE = 10f;
    /// <summary>Overtime (the clock ran out with a holder who isn't leading): the longest it lasts, in seconds</summary>
    public const float OVERTIME_LIMIT = 30f;

    // Infection
    /// <summary>Points a second for every thief still free</summary>
    public const float THIEF_POINTS_PER_SECOND = 5f;
    /// <summary>Points to a hunter for each catch</summary>
    public const int CATCH_POINTS = 50;

    // Hot Potato
    /// <summary>The fuse's length in seconds (random between the two when they differ); its seconds left count down on the package and the HUD's clock</summary>
    public const float FUSE_MIN = 40f, FUSE_MAX = 40f;
    /// <summary>Seconds a pass adds to the fuse, up to a full fuse left (playtest, 2026-11-25)</summary>
    public const float PASS_BONUS = 5f;
    /// <summary>The potato's holder drives with this much more engine, and recharges boost in this share of the usual time</summary>
    public const float POTATO_FORCE = 1.15f, POTATO_RECHARGE = 0.6f;
    /// <summary>The round plays until one player is left; this only guards against a round that never ends (four fuses are far shorter)</summary>
    public const float POTATO_ROUND_LIMIT = 600f;
    /// <summary>Seconds before the first potato appears, and before the next one after an explosion</summary>
    public const float POTATO_DELAY = 3f;
    /// <summary>Seconds after a pass the new holder can't pass it straight back</summary>
    public const float NO_TAG_BACKS = 1.5f;
    /// <summary>
    /// Hot Potato: points each player still in is paid when someone goes out. Hidden: they only rank by how long
    /// each lasted (the order out), the results show the place
    /// </summary>
    public const int OUTLASTED_POINTS = 1;

    /// <summary>
    /// Hot Potato: who takes the potato when players a and b bump (either way round, boosting or not): the one of them
    /// not holding it, when the other holds it and isn't in their no-tag-back window (holderSafe). ModeMatch.NONE: it
    /// stays where it is (playtest, 2026-12-11)
    /// </summary>
    public static int PotatoTaker(int holder, int a, int b, bool holderSafe)
    {
        if (holder < 0 || holderSafe || a == b)
            return ModeMatch.NONE;
        if (holder == a)
            return b;
        if (holder == b)
            return a;
        return ModeMatch.NONE;
    }

    /// <summary>Whether the crown's holder leads, or ties for the lead: their points against everyone else's in the match</summary>
    public static bool HolderLeads(int holderScore, IEnumerable<int> others)
    {
        foreach (int score in others)
            if (score > holderScore)
                return false;
        return true;
    }

    /// <summary>
    /// Kings Crown, as the clock runs out: whether the match plays on in overtime. Only with a holder who isn't already
    /// leading; nobody holding the crown, or a leader holding it, ends it as usual
    /// </summary>
    public static bool OvertimeStarts(GameMode mode, int crownSeat, bool holderLeads)
    {
        return mode == GameMode.KingsCrown && crownSeat != ModeMatch.NONE && !holderLeads;
    }

    /// <summary>
    /// Kings Crown, in overtime: whether it's over. The holder it began with lost the crown (to the leader or anyone, or it
    /// dropped), or now leads, or OVERTIME_LIMIT seconds passed
    /// </summary>
    public static bool OvertimeEnds(int crownSeat, int overtimeHolder, bool holderLeads, float elapsed)
    {
        return crownSeat != overtimeHolder || holderLeads || elapsed >= OVERTIME_LIMIT;
    }

    /// <summary>Whether a mode is played on the round timer, with ModeMatch's objectives instead of deliveries</summary>
    public static bool IsTimed(GameMode mode) => !ModeRules.HasDeliveries(mode);

    /// <summary>The seats in a mask (bit n = seat n)</summary>
    public static IEnumerable<int> Seats(int mask)
    {
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
            if ((mask & 1 << seat) != 0)
                yield return seat;
    }

    public static int Count(int mask)
    {
        int count = 0;
        foreach (int _ in Seats(mask))
            count++;
        return count;
    }

    /// <summary>Hot Potato: how far along the fuse is, 0 lit to 1 exploding, for the glow and the ticking</summary>
    public static float FuseProgress(float now, float lit, float explodes)
    {
        if (explodes <= lit)
            return 1f;
        float t = (now - lit) / (explodes - lit);
        return t < 0f ? 0f : t > 1f ? 1f : t;
    }

    /// <summary>Hot Potato: the fuse's whole seconds left as shown, counting down to 1 and then 0 as it goes off</summary>
    public static int FuseSeconds(float now, float explodes)
    {
        float left = explodes - now;
        return left <= 0f ? 0 : (int)System.Math.Ceiling(left);
    }

    /// <summary>Hot Potato: seconds between ticks, from 1 s when lit down to 0.15 s at the end</summary>
    public static float TickInterval(float progress)
    {
        return 1f - 0.85f * progress;
    }

    /// <summary>When the fuse ends after a pass at now: PASS_BONUS later, but never more than a full fuse from now</summary>
    public static float PassedFuse(float fuseEnd, float now)
    {
        return System.Math.Min(fuseEnd + PASS_BONUS, now + FUSE_MAX);
    }

    /// <summary>
    /// Whether a timed match is over before its timer: Infection when no thief is left, Hot Potato when at most one
    /// player is still in. players, infected and out are seat masks
    /// </summary>
    public static bool EndsEarly(GameMode mode, int players, int infected, int out_)
    {
        if (mode == GameMode.Infection)
            return Count(players) > 1 && (players & ~infected) == 0;
        if (mode == GameMode.HotPotato)
        {
            // Down to one survivor; or, alone from the start (no bots), once that player is out
            int left = Count(players & ~out_);
            return Count(players) > 1 ? left <= 1 : Count(players) == 1 && left == 0;
        }
        return false;
    }
}
