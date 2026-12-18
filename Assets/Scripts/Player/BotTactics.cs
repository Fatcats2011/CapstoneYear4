using System.Collections.Generic;
using UnityEngine;

/// <summary>What a CPU driver can go for: a free order, or a rival carrying one (a steal)</summary>
public enum BotOptionKind
{
    Order,
    Steal
}

/// <summary>One thing a CPU driver could go for, as BotTactics sees it</summary>
public struct BotOption
{
    public BotOptionKind Kind;
    /// <summary>The order's Worth (a steal: the victim's best order's)</summary>
    public int Worth;
    /// <summary>The golden order or Gold Rush's Mother Lode: worth a long drive whatever else it's worth</summary>
    public bool Golden;
    /// <summary>How far away it is, in metres</summary>
    public float Distance;
    /// <summary>How far it is from there to where the order goes, in metres</summary>
    public float Haul;
    /// <summary>How far it is from there to where the order the bot holds already goes, in metres</summary>
    public float ToMyDrop;
    /// <summary>A steal: what the order pays once stolen (its worth doubles)</summary>
    public int StolenWorth;
    /// <summary>A steal: how fast the bot can close on the victim, in m/s (BotTactics.Closing)</summary>
    public float Closing;
    /// <summary>An order: another player will clearly reach it first</summary>
    public bool Beaten;
    /// <summary>A steal: whether the victim leads the scoreboard</summary>
    public bool VictimLeads;
    /// <summary>A steal: whether the victim is boosting (a hit would be a clash, not a steal)</summary>
    public bool VictimBoosting;
    /// <summary>A steal: the victim is a human (not a bot)</summary>
    public bool VictimHuman;
    /// <summary>A steal: another bot already hounds this human</summary>
    public bool Hounded;
    /// <summary>An order: a human is heading for it, the contest is open and this bot may join the race</summary>
    public bool Contested;
    /// <summary>An order: a human is heading for it (going for it takes one of its two racing places)</summary>
    public bool HumanHeading;
    /// <summary>An order: a human is heading for it and two other bots already race for it, so this bot can't go for it</summary>
    public bool Full;
}

/// <summary>A CPU driver's own state, as BotTactics sees it</summary>
public struct BotSituation
{
    public BotProfile Profile;
    public int MyScore;
    /// <summary>The highest score of everyone seated, the bot's own included</summary>
    public int LeaderScore;
    /// <summary>How many orders it holds (0-2)</summary>
    public int Held;
    /// <summary>The match's Steals rule</summary>
    public bool StealsOn;

    /// <summary>It protects what it carries and minds the clock (the four below)</summary>
    public bool Guards;
    /// <summary>What it holds is worth, and how far it is from where that goes, in metres</summary>
    public int HeldWorth;
    public float DropDistance;
    /// <summary>It stole what it holds a moment ago: it banks that before anything else</summary>
    public bool Banking;
    /// <summary>Seconds left in the round (infinity: no clock)</summary>
    public float TimeLeft;

    /// <summary>It weighs its options by the points they bring a second (BotTactics.Rate)</summary>
    public bool ByRate;
    /// <summary>Seconds until its horn is ready</summary>
    public float HornIn;
    /// <summary>No package is free to take</summary>
    public bool NothingFree;
}

/// <summary>
/// A CPU driver's tactics (docs/superpowers/specs/2026-10-28-bot-personalities-design.md): it scores each free order and
/// each steal by its personality's weights, shifted by the scoreboard. Behind the leader it gets desperate (values more,
/// minds distance less, steals more); leading it plays safe. Steals prefer the leader. BotDriver feeds it the scene
/// </summary>
public static class BotTactics
{
    /// <summary>This far behind the leader, in points, a bot is fully desperate</summary>
    public const int FULL_GAP = 200;
    /// <summary>A bot carrying an order detours only for something this close, in metres</summary>
    public const float DETOUR = 40f;
    /// <summary>What it's going for already scores this much more (so it doesn't flick between near equals)</summary>
    public const float STICKY = 1.25f;
    /// <summary>A steal from the leader scores this much more</summary>
    public const float LEADER_BONUS = 1.5f;
    /// <summary>A steal from a boosting victim scores this much (a clash, not a steal)</summary>
    public const float BOOSTING_VICTIM = 0.2f;
    /// <summary>A rival further away than this (metres) is too far to catch at the same speed, unless they carry something golden</summary>
    public const float FURTHEST_STEAL = 60f;
    /// <summary>A steal from a human scores this much more (the player should feel the bots)</summary>
    public const float HUMAN_BONUS = 1.5f;

    /// <summary>How desperate a bot is: 0 level or leading, 1 at FULL_GAP behind the leader or more</summary>
    public static float Desperation(int myScore, int leaderScore)
    {
        return Mathf.Clamp01((leaderScore - myScore) / (float)FULL_GAP);
    }

    /// <summary>Whether a bot leads (a tie for the top counts)</summary>
    public static bool Leads(int myScore, int leaderScore)
    {
        return myScore >= leaderScore;
    }

    /// <summary>What an option is worth to the bot; negative infinity when it can't go for it</summary>
    public static float Score(BotSituation s, BotOption o)
    {
        // (The Mother Lode is worth going for with one package in hand: 250 points lay there for half a minute)
        bool lode = s.ByRate && o.Golden && o.Kind == BotOptionKind.Order && o.Distance <= LODE_DETOUR;
        if (s.Held >= 2 || (s.Held == 1 && o.Distance > DETOUR && !lode))
            return float.NegativeInfinity;
        // At most two bots race a human for one package
        if (o.Kind == BotOptionKind.Order && o.Full)
            return float.NegativeInfinity;

        bool late = s.Guards && s.TimeLeft <= LATE_SECONDS;
        if (s.Guards && !Allowed(s, o, late))
            return float.NegativeInfinity;
        if (s.ByRate)
            return Rate(s, o, late);

        BotProfile p = s.Profile;
        float d = Desperation(s.MyScore, s.LeaderScore);
        float value = o.Worth * p.ValuePerPoint * (1f + d) + (o.Golden ? p.GoldenBonus : 0f);
        float distance = o.Distance * p.DistancePerMetre * (1f - 0.5f * d) * (Leads(s.MyScore, s.LeaderScore) ? 1.5f : 1f);
        if (o.Kind == BotOptionKind.Order)
            return (o.Contested ? value * p.ContestBonus : value) - distance - Risk(s, o);

        float appetite = p.StealAppetite + p.DesperateSteal * d;
        // A human carrying something big draws a hunter even when it is level
        if (o.VictimHuman && (o.Golden || o.Worth >= StealValueRules.HARD))
            appetite = Mathf.Max(appetite, p.HumanBigAppetite);
        // Too late to deliver much: any of them takes a package off a rival instead
        if (late && s.Held == 0)
            appetite = Mathf.Max(appetite, LATE_APPETITE);
        // One bot at a time hounds a human, unless this one is desperate
        if (o.Hounded && d < BotClaims.HOUND_DESPERATE)
            return float.NegativeInfinity;
        // A golden order is big whatever its Worth (50, below an easy one's)
        if (!s.StealsOn || appetite <= 0f || (o.Worth < p.MinStealWorth && !o.Golden && !late) || (o.Distance > FURTHEST_STEAL && !o.Golden))
            return float.NegativeInfinity;
        return value * appetite * (o.VictimLeads ? LEADER_BONUS : 1f) * (o.VictimBoosting ? BOOSTING_VICTIM : 1f) * (o.VictimHuman ? HUMAN_BONUS : 1f) - distance - Risk(s, o);
    }

    /// <summary>A bot with one package in hand goes this far for the Mother Lode, in metres</summary>
    public const float LODE_DETOUR = 200f;
    /// <summary>An order someone else will clearly reach first is worth this share: it may still turn up free, but not likely</summary>
    public const float BEATEN = 0.25f;
    /// <summary>Seconds lost at a pickup or a drop-off</summary>
    public const float STOP_SECONDS = 2f;
    /// <summary>What an order must bring (ten times the points a second) to be worth turning aside for with one in hand</summary>
    public const float ASIDE = 35f;
    /// <summary>The chance a chase ends in a steal: one over in NEAR_CHASE seconds, and one that takes FAR_CHASE or more</summary>
    public const float NEAR_CHANCE = 0.6f, FAR_CHANCE = 0.2f, NEAR_CHASE = 1f, FAR_CHASE = 6f;
    /// <summary>How much of what the victim loses counts as a gain</summary>
    public const float DENIES = 0.5f;
    /// <summary>The closing speed a chase is judged at, at least and at most, in m/s</summary>
    public const float LEAST_CLOSING = 5f, MOST_CLOSING = 45f;

    /// <summary>
    /// What an option brings by the second, ten times over: the points it pays at its drop-off, by the time to get it and
    /// take it there. A steal pays the doubled worth, by the chance of it coming off. Each personality bends that its own way
    /// (BotProfile): the hunter's taste for big packages, the courier's for near ones, the thief's for anyone else's
    /// </summary>
    static float Rate(BotSituation s, BotOption o, bool late)
    {
        BotProfile p = s.Profile;
        float d = Desperation(s.MyScore, s.LeaderScore);
        // With one in hand, only the metres it adds count: out to this one, then back to the first drop-off
        float haul = o.Haul / PACE;
        float there = o.Distance / PACE;
        if (s.Held == 1)
            there = Mathf.Max(0f, o.Distance + o.ToMyDrop - s.DropDistance) / PACE;

        if (o.Kind == BotOptionKind.Order)
        {
            float seconds = there * p.NearTaste * (1f - 0.5f * d) + haul + STOP_SECONDS;
            float worth = o.Worth * Mathf.Pow(o.Worth / (float)StealValueRules.MEDIUM, p.BigTaste) + (o.Golden ? p.GoldenBonus : 0f);
            float rate = 10f * worth / seconds * (o.Contested ? p.ContestBonus : o.Beaten ? BEATEN : 1f);
            return s.Held == 1 ? rate - ASIDE - Risk(s, o) : rate;
        }

        float appetite = p.StealAppetite + p.DesperateSteal * d;
        if (o.VictimHuman && (o.Golden || o.Worth >= StealValueRules.HARD))
            appetite = Mathf.Max(appetite, p.HumanBigAppetite);
        bool idle = s.Held == 0 && (s.NothingFree || late);
        if (idle)
            appetite = Mathf.Max(appetite, late ? LATE_APPETITE : p.IdleAppetite);
        if (o.Hounded && d < BotClaims.HOUND_DESPERATE)
            return float.NegativeInfinity;
        if (!s.StealsOn || appetite <= 0f || (o.Worth < p.MinStealWorth && !o.Golden && !idle) || (o.Distance > FURTHEST_STEAL && !o.Golden))
            return float.NegativeInfinity;

        float chase = o.Distance / Mathf.Clamp(o.Closing, LEAST_CLOSING, MOST_CLOSING);
        // Delivered before it gets there
        if (chase > o.Haul / PACE + STOP_SECONDS && !late && !o.Golden)
            return float.NegativeInfinity;
        // Only a boost steals: it takes at least until the horn is ready
        chase = Mathf.Max(chase, s.HornIn);
        float chance = Mathf.Lerp(NEAR_CHANCE, FAR_CHANCE, Mathf.InverseLerp(NEAR_CHASE, FAR_CHASE, chase));
        float steal = 10f * (o.StolenWorth + DENIES * o.Worth) * chance * appetite / (Mathf.Max(chase, there) + haul + STOP_SECONDS)
            * (o.VictimLeads ? LEADER_BONUS : 1f) * (o.VictimBoosting ? BOOSTING_VICTIM : 1f) * (o.VictimHuman ? HUMAN_BONUS : 1f);
        return s.Held == 1 ? steal - ASIDE - Risk(s, o) : steal;
    }

    /// <summary>How fast a bot can close on a victim, in m/s: its own pace less what the victim runs away at (to: the way to them)</summary>
    public static float Closing(Vector3 to, Vector3 victimVelocity, float pace)
    {
        to.y = 0f;
        return to.sqrMagnitude < 1e-4f ? pace : pace - Vector3.Dot(to.normalized, victimVelocity);
    }

    /// <summary>
    /// Which of two held packages to drop first: the one that leaves the least worth riding around for the least time.
    /// True for a, when a then b is at least as good as b then a (distances in metres: from here to each drop-off, between them)
    /// </summary>
    public static bool DropFirst(int worthA, float toA, int worthB, float toB, float between)
    {
        return worthA * toA + worthB * (toA + between) <= worthB * toB + worthA * (toB + between);
    }

    /// <summary>
    /// A rival who could take what the bot holds: pointed at it within THREAT_ANGLE degrees, closing at THREAT_CLOSING m/s
    /// or more, and THREAT_SECONDS or less from hitting it (further off when boosting already). Of 138 robberies on the
    /// bench half were seen this way 0.6 s before, and three in four 0.4 s before (2026-12-17); by distance, one in six
    /// </summary>
    public const float THREAT_ANGLE = 35f, THREAT_CLOSING = 5f, THREAT_SECONDS = 0.8f, THREAT_SECONDS_BOOSTING = 1.2f;
    /// <summary>Two scooters this far apart (metres) touch, and a rival further off than THREAT_FAR is nobody's worry yet</summary>
    public const float TOUCH = 4f, THREAT_FAR = 45f;

    /// <summary>Whether a rival is about to hit the bot, from what anyone could see: where both are, how they move, and the boost</summary>
    public static bool Threatens(Vector3 me, Vector3 myVelocity, Vector3 rival, Vector3 rivalVelocity, bool rivalBoosting)
    {
        Vector3 to = me - rival;
        to.y = 0f;
        float distance = to.magnitude;
        if (distance > THREAT_FAR || distance < 1e-3f)
            return false;
        rivalVelocity.y = myVelocity.y = 0f;
        float closing = Vector3.Dot(rivalVelocity - myVelocity, to / distance);
        return closing >= THREAT_CLOSING && Vector3.Angle(rivalVelocity, to) <= THREAT_ANGLE
            && distance - TOUCH <= closing * (rivalBoosting ? THREAT_SECONDS_BOOSTING : THREAT_SECONDS);
    }

    /// <summary>The round's last seconds, when a package that can't be delivered any more is worth nothing</summary>
    public const float LATE_SECONDS = 20f;
    /// <summary>Every bot's steal appetite, at least, in the last seconds with nothing in hand</summary>
    public const float LATE_APPETITE = 1f;
    /// <summary>The pace trips are judged at against the clock, and between choices, in m/s of straight line</summary>
    public const float LATE_PACE = 22f, PACE = 18f;
    /// <summary>The share of what it holds a bot reckons to lose for every second it takes it out of its way</summary>
    public const float RISK_PER_SECOND = 0.03f;

    // What a bot that guards its loot goes for at all: what it just stole is banked first, and nothing is begun that the
    // clock won't let it finish. (A late steal is fine: it still costs the victim the points)
    static bool Allowed(BotSituation s, BotOption o, bool late)
    {
        if (s.Held >= 1 && s.Banking)
            return false;
        if (s.Held == 1 && (o.Distance + o.ToMyDrop) / LATE_PACE > s.TimeLeft && s.DropDistance / LATE_PACE <= s.TimeLeft)
            return false;
        return o.Kind == BotOptionKind.Steal && late || (o.Distance + o.Haul) / LATE_PACE <= s.TimeLeft;
    }

    // The cost of taking what it holds out of its way
    static float Risk(BotSituation s, BotOption o)
    {
        if (!s.Guards || s.Held == 0)
            return 0f;
        return s.HeldWorth * RISK_PER_SECOND * Mathf.Max(0f, o.Distance + o.ToMyDrop - s.DropDistance) / PACE;
    }

    /// <summary>
    /// The option to go for (current: the one it went for last, or -1), or -1: deliver what it holds, or idle holding
    /// nothing with nothing to go for. Holding something, it only turns aside for a close option that scores above 0
    /// </summary>
    public static int Choose(BotSituation s, IReadOnlyList<BotOption> options, int current)
    {
        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < options.Count; i++)
        {
            float score = Score(s, options[i]);
            if (float.IsNegativeInfinity(score))
                continue;
            if (i == current && score > 0f)
                score *= STICKY;
            if (best < 0 || score > bestScore)
            {
                best = i;
                bestScore = score;
            }
        }
        if (s.Held >= 1 && bestScore <= 0f)
            return -1;
        return best;
    }

    /// <summary>Boost-to-hit: within this many degrees of the victim...</summary>
    public const float HIT_ANGLE = 20f;
    /// <summary>...and this close, in metres, the boost carries it into them</summary>
    public const float HIT_DISTANCE = 12f;
    /// <summary>The courier swerves from boosting rivals this close, in metres</summary>
    public const float DANGER_RADIUS = 15f;

    /// <summary>
    /// Whether a chasing bot boosts into its victim now: lined up (bearing in degrees), close (metres) and not boosting
    /// already (a press mid-boost does nothing, and would count as another steal try)
    /// </summary>
    public static bool BoostToHit(float bearing, float distance, bool boosting)
    {
        return !boosting && Mathf.Abs(bearing) <= HIT_ANGLE && distance <= HIT_DISTANCE;
    }

    /// <summary>
    /// The courier's swerve: its aim pushed away from each threat (a boosting rival) within DANGER_RADIUS on the ground,
    /// more the closer the threat (DANGER_RADIUS metres at contact). Height ignored
    /// </summary>
    public static Vector3 Dodge(Vector3 position, Vector3 aim, IReadOnlyList<Vector3> threats)
    {
        Vector3 push = Vector3.zero;
        for (int i = 0; i < threats.Count; i++)
        {
            Vector3 away = position - threats[i];
            away.y = 0f;
            float distance = away.magnitude;
            if (distance >= DANGER_RADIUS || distance < 1e-4f)
                continue;
            push += away / distance * (DANGER_RADIUS - distance);
        }
        return aim + push;
    }

    /// <summary>How long it chases one victim, in seconds: longer desperate, half as long leading</summary>
    public static float ChaseSeconds(BotSituation s)
    {
        float seconds = s.Profile.ChaseSeconds + s.Profile.DesperateChase * Desperation(s.MyScore, s.LeaderScore);
        return Leads(s.MyScore, s.LeaderScore) ? seconds * 0.5f : seconds;
    }
}
