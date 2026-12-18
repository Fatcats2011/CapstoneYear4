using System.Collections.Generic;

/// <summary>A CPU driver's personality (docs/superpowers/specs/2026-10-28-bot-personalities-design.md)</summary>
public enum BotKind
{
    /// <summary>Goes after players to steal, the leader most of all</summary>
    Thief,
    /// <summary>Drives far for big packages (Hard, Golden); steals big ones only when behind</summary>
    Hunter,
    /// <summary>Near, quick orders, boosts a lot, and swerves away from boosting rivals while it carries</summary>
    Courier
}

/// <summary>
/// How a personality weighs its options (BotTactics). Desperation (how far behind the leader it is) adds the Desperate
/// weights on top
/// </summary>
public readonly struct BotProfile
{
    /// <summary>How much a steal is worth to it over an order of the same value; 0 never steals (until desperate)</summary>
    public readonly float StealAppetite;
    /// <summary>Steal appetite added when fully desperate</summary>
    public readonly float DesperateSteal;
    /// <summary>Score per point an order is worth</summary>
    public readonly float ValuePerPoint;
    /// <summary>Score added for a golden order (its Worth is below an easy one's)</summary>
    public readonly float GoldenBonus;
    /// <summary>Score lost per metre away</summary>
    public readonly float DistancePerMetre;
    /// <summary>How long it chases one victim, in seconds, before giving up</summary>
    public readonly float ChaseSeconds;
    /// <summary>Chase seconds added when fully desperate</summary>
    public readonly float DesperateChase;
    /// <summary>The least time between ordinary boosts, in seconds</summary>
    public readonly float BoostEvery;
    /// <summary>It only steals orders worth at least this</summary>
    public readonly int MinStealWorth;
    /// <summary>Whether it swerves away from boosting rivals while it carries something</summary>
    public readonly bool Dodges;
    /// <summary>How much more a package a human is racing it for is worth to it (1 is no more)</summary>
    public readonly float ContestBonus;
    /// <summary>Its steal appetite, at least, for a human carrying something big (golden, or worth a hard steal); 0 leaves it to the other weights</summary>
    public readonly float HumanBigAppetite;

    /// <summary>How much more than its worth a big package means to it (0: no more; BotTactics.Rate)</summary>
    public readonly float BigTaste;
    /// <summary>How much the way to a package weighs against the way to its drop-off (1: the same)</summary>
    public readonly float NearTaste;
    /// <summary>Its steal appetite, at least, when no package is free</summary>
    public readonly float IdleAppetite;
    /// <summary>How fast it answers a rival about to hit it, in seconds (the quickest and the slowest), and the chance it misses them</summary>
    public readonly float ReactLeast, ReactMost, MissChance;

    public BotProfile(float stealAppetite, float desperateSteal, float valuePerPoint, float goldenBonus, float distancePerMetre,
        float chaseSeconds, float desperateChase, float boostEvery, int minStealWorth, bool dodges,
        float contestBonus, float humanBigAppetite, float bigTaste, float nearTaste, float idleAppetite,
        float reactLeast, float reactMost, float missChance)
    {
        StealAppetite = stealAppetite;
        DesperateSteal = desperateSteal;
        ValuePerPoint = valuePerPoint;
        GoldenBonus = goldenBonus;
        DistancePerMetre = distancePerMetre;
        ChaseSeconds = chaseSeconds;
        DesperateChase = desperateChase;
        BoostEvery = boostEvery;
        MinStealWorth = minStealWorth;
        Dodges = dodges;
        ContestBonus = contestBonus;
        HumanBigAppetite = humanBigAppetite;
        BigTaste = bigTaste;
        NearTaste = nearTaste;
        IdleAppetite = idleAppetite;
        ReactLeast = reactLeast;
        ReactMost = reactMost;
        MissChance = missChance;
    }
}

/// <summary>
/// Which personality each bot gets, and their weights. The weights are deliberately far apart, so players can tell the
/// bots apart by how they drive; tune them here
/// </summary>
public static class BotPersonality
{
    static readonly BotProfile thief = new BotProfile(1.3f, 1.5f, 1f, 0f, 0.6f, 4f, 5f, 1.5f, 0, false, 1.3f, 0f,
        0f, 1f, 1.6f, 0.2f, 0.4f, 0.4f);
    static readonly BotProfile hunter = new BotProfile(0f, 1.5f, 3f, 120f, 0.2f, 5f, 5f, 1.5f, StealValueRules.HARD, false, 1.3f, 1f,
        1.5f, 0.6f, 0.8f, 0.25f, 0.5f, 0.45f);
    static readonly BotProfile courier = new BotProfile(0f, 0f, 1f, 0f, 0.9f, 0f, 0f, 1.2f, int.MaxValue, true, 1.8f, 0f,
        0f, 1.6f, 0.5f, 0.15f, 0.3f, 0.25f);

    /// <summary>The three personalities in an order of their own for one match, so the first bot isn't always the thief. The host deals</summary>
    public static BotKind[] Deal(System.Random random)
    {
        BotKind[] dealt = { BotKind.Thief, BotKind.Hunter, BotKind.Courier };
        for (int i = dealt.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            BotKind kept = dealt[i];
            dealt[i] = dealt[j];
            dealt[j] = kept;
        }
        return dealt;
    }

    /// <summary>A match's deal, or null (by seat, the thief first) with new and old bots side by side (BotLab)</summary>
    public static BotKind[] NewDeal()
    {
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
            if (!BotLab.On(BotTrial.Choice, seat))
                return null;
        return Deal(new System.Random());
    }

    /// <summary>The personality of the bot seated rank-th as dealt; past the deal, more couriers (never a second thief)</summary>
    public static BotKind ForRank(int rank, BotKind[] dealt)
    {
        return dealt == null ? ForRank(rank) : rank >= 0 && rank < dealt.Length ? dealt[rank] : BotKind.Courier;
    }

    /// <summary>The personality of the bot seated rank-th (0 first): one thief, then a hunter, then couriers</summary>
    public static BotKind ForRank(int rank)
    {
        switch (rank)
        {
            case 0: return BotKind.Thief;
            case 1: return BotKind.Hunter;
            default: return BotKind.Courier;
        }
    }

    /// <summary>
    /// A bot's rank among the bots: how many other bot seats are lower than its own (bots take seats in the order they're
    /// added). An unknown seat (-1) ranks as a courier, never a thief
    /// </summary>
    public static int RankOf(int seat, IEnumerable<int> botSeats)
    {
        if (seat < 0)
            return 2;
        HashSet<int> lower = new HashSet<int>();
        foreach (int other in botSeats)
        {
            if (other >= 0 && other < seat)
                lower.Add(other);
        }
        return lower.Count;
    }

    /// <summary>A personality's weights</summary>
    public static BotProfile For(BotKind kind)
    {
        switch (kind)
        {
            case BotKind.Thief: return thief;
            case BotKind.Hunter: return hunter;
            default: return courier;
        }
    }
}
