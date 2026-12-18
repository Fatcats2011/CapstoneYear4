using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Where a bot goes in a timed mode: chasing a seat (and boosting into it), or a place (the crown, or away)</summary>
public readonly struct ModeGoal
{
    public static readonly ModeGoal None = new ModeGoal(ModeMatch.NONE, null);

    /// <summary>The seat to chase and boost into, or NONE</summary>
    public readonly int Chase;
    /// <summary>Where to drive when not chasing (the crown on the road, or away from a threat), or null. Chasing: where to cut the seat off, or null to go straight for it</summary>
    public readonly Vector3? Place;
    /// <summary>Running away: from the seats in this mask (BotModeTactics.ChooseAsPack), else 0</summary>
    public readonly int RunsFrom;

    public ModeGoal(int chase, Vector3? place, int runsFrom = 0)
    {
        Chase = chase;
        Place = place;
        RunsFrom = runsFrom;
    }
}

/// <summary>
/// The bots' plan in Kings Crown, Infection and Hot Potato (BotDriver uses it instead of orders): take the crown from its
/// holder or run with it; hunt the nearest thief or run from the nearest hunter; pass the potato to the nearest player or
/// run from its holder. Running means a point FLEE metres straight away from the threat. Pure rules
/// </summary>
public static class BotModeTactics
{
    public const float FLEE = 35f;

    public static ModeGoal Choose(ModeMatch match, int me, Vector3 at, Func<int, Vector3?> ballOf)
    {
        if (match == null || me < 0 || match.IsOut(me))
            return ModeGoal.None;

        switch (match.Mode)
        {
            case GameMode.KingsCrown:
                if (match.CrownSeat == ModeMatch.NONE)
                    return new ModeGoal(ModeMatch.NONE, match.CrownSpot);
                if (match.CrownSeat == me)
                    return Flee(at, Nearest(match, me, at, ballOf, seat => true), ballOf);
                return new ModeGoal(match.CrownSeat, null);

            case GameMode.Infection:
                if (match.IsInfected(me))
                    return new ModeGoal(Nearest(match, me, at, ballOf, seat => !match.IsInfected(seat)), null);
                return Flee(at, Nearest(match, me, at, ballOf, seat => match.IsInfected(seat)), ballOf);

            case GameMode.HotPotato:
                if (match.PotatoSeat == me)
                    return new ModeGoal(Nearest(match, me, at, ballOf, seat => true), null);
                int threat = match.PotatoSeat != ModeMatch.NONE ? match.PotatoSeat : Nearest(match, me, at, ballOf, seat => true);
                return Flee(at, threat, ballOf);
        }
        return ModeGoal.None;
    }

    /// <summary>
    /// Choose for bots that play together: hunters share out who goes after whom, the nearest straight for them and the
    /// rest to cut them off; the potato goes to whoever can be reached soonest; runners run from everyone who could catch
    /// them (RunsFrom; the driver picks the road, Lead). velocityOf: how a seat moves; isBot: whether a bot drives it
    /// (people chase as they like, so only bots count each other in)
    /// </summary>
    public static ModeGoal ChooseAsPack(ModeMatch match, int me, Vector3 at, Func<int, Vector3?> ballOf, Func<int, Vector3> velocityOf, Func<int, bool> isBot)
    {
        if (match == null || me < 0 || match.IsOut(me))
            return ModeGoal.None;

        int others = match.Players & ~match.Out & ~(1 << me);
        switch (match.Mode)
        {
            case GameMode.KingsCrown:
                if (match.CrownSeat == ModeMatch.NONE)
                    return new ModeGoal(ModeMatch.NONE, match.CrownSpot);
                if (match.CrownSeat == me)
                    return Run(at, others, me, ballOf);
                return Hunt(match.CrownSeat, RankAmong(match.CrownSeat, me, at, others, ballOf, isBot), at, ballOf, velocityOf);

            case GameMode.Infection:
                if (!match.IsInfected(me))
                    return Run(at, others & match.Infected, me, ballOf);
                int rank;
                int prey = Share(match, me, at, ballOf, isBot, out rank);
                return Hunt(prey, rank, at, ballOf, velocityOf);

            case GameMode.HotPotato:
                if (match.PotatoSeat == me)
                    return new ModeGoal(Soonest(others, at, ballOf, velocityOf), null);
                return Run(at, match.PotatoSeat != ModeMatch.NONE ? 1 << match.PotatoSeat : others, me, ballOf);
        }
        return ModeGoal.None;
    }

    /// <summary>Within this of their prey (metres) every hunter goes straight for it</summary>
    public const float POUNCE = 28f;
    /// <summary>A prey slower than this (m/s) is gone straight for: there is nothing to cut off</summary>
    public const float CUT_OFF_SPEED = 8f;
    /// <summary>How far ahead of the prey a cut-off point is, in seconds of its driving: the soonest one the hunter can reach first</summary>
    static readonly float[] cutOffs = { 2f, 3f, 4f };
    /// <summary>The third hunter's side: its cut-off points are turned this far from the prey's way (degrees)</summary>
    public const float FLANK = 50f;
    /// <summary>How fast a hunter reckons to drive, in m/s</summary>
    public const float HUNT_PACE = 22f;

    static ModeGoal Hunt(int prey, int rank, Vector3 at, Func<int, Vector3?> ballOf, Func<int, Vector3> velocityOf)
    {
        Vector3? ball = prey != ModeMatch.NONE ? ballOf(prey) : null;
        if (ball == null)
            return ModeGoal.None;
        return new ModeGoal(prey, CutOff(rank, at, ball.Value, velocityOf(prey)));
    }

    /// <summary>
    /// Where the rank-th nearest hunter (0 first) drives to cut its prey off, or null to go straight for it: the first
    /// always does, and anyone close, or with no point ahead of the prey it would reach first
    /// </summary>
    public static Vector3? CutOff(int rank, Vector3 at, Vector3 prey, Vector3 velocity)
    {
        velocity.y = 0f;
        if (rank <= 0 || velocity.magnitude < CUT_OFF_SPEED || Flat(prey - at) < POUNCE)
            return null;
        Vector3 way = velocity;
        if (rank >= 2)
        {
            // The side it is on already
            float side = Vector3.Cross(velocity, at - prey).y >= 0f ? 1f : -1f;
            way = Quaternion.Euler(0f, side * FLANK, 0f) * velocity;
        }
        foreach (float seconds in cutOffs)
        {
            Vector3 spot = prey + way * seconds;
            if (Flat(spot - at) <= HUNT_PACE * seconds)
                return spot;
        }
        return null;
    }

    // How many of the other bots are nearer to the prey than this one (a tie: the lower seat)
    static int RankAmong(int prey, int me, Vector3 at, int others, Func<int, Vector3?> ballOf, Func<int, bool> isBot)
    {
        Vector3? ball = ballOf(prey);
        if (ball == null)
            return 0;
        float mine = Flat(ball.Value - at);
        int rank = 0;
        foreach (int seat in TimedModeRules.Seats(others & ~(1 << prey)))
        {
            Vector3? other = isBot(seat) ? ballOf(seat) : null;
            if (other == null)
                continue;
            float theirs = Flat(ball.Value - other.Value);
            if (theirs < mine || theirs == mine && seat < me)
                rank++;
        }
        return rank;
    }

    /// <summary>Infection: another hunter already on a thief puts them this much further off, in metres, so hunters spread out</summary>
    public const float SHARED = 60f;

    // Infection: which thief this hunter goes after. Every bot works out the same shares: the nearest pair first, then the
    // next, a thief already hunted counting as further off
    static int Share(ModeMatch match, int me, Vector3 at, Func<int, Vector3?> ballOf, Func<int, bool> isBot, out int rank)
    {
        rank = 0;
        int hunters = 0;
        foreach (int seat in TimedModeRules.Seats(match.Players & match.Infected))
            if (seat == me || isBot(seat))
                hunters |= 1 << seat;
        int thieves = match.Players & ~match.Infected;
        int[] on = new int[Constants.MAX_PLAYERS];
        while (hunters != 0)
        {
            int bestHunter = ModeMatch.NONE, bestThief = ModeMatch.NONE;
            float best = float.MaxValue;
            foreach (int hunter in TimedModeRules.Seats(hunters))
            {
                Vector3? from = hunter == me ? at : ballOf(hunter);
                if (from == null)
                    continue;
                foreach (int thief in TimedModeRules.Seats(thieves))
                {
                    Vector3? ball = ballOf(thief);
                    if (ball == null)
                        continue;
                    float cost = Flat(ball.Value - from.Value) + SHARED * on[thief];
                    if (cost < best)
                    {
                        best = cost;
                        bestHunter = hunter;
                        bestThief = thief;
                    }
                }
            }
            if (bestHunter == ModeMatch.NONE)
                break;
            if (bestHunter == me)
            {
                rank = on[bestThief];
                return bestThief;
            }
            on[bestThief]++;
            hunters &= ~(1 << bestHunter);
        }
        return ModeMatch.NONE;
    }

    // The potato: the seat it can reach soonest, one coming its way sooner than one driving off
    static int Soonest(int others, Vector3 at, Func<int, Vector3?> ballOf, Func<int, Vector3> velocityOf)
    {
        int best = ModeMatch.NONE;
        float soonest = float.MaxValue;
        foreach (int seat in TimedModeRules.Seats(others))
        {
            Vector3? ball = ballOf(seat);
            if (ball == null)
                continue;
            Vector3 to = ball.Value - at;
            float seconds = Flat(to) / Mathf.Clamp(BotTactics.Closing(to, velocityOf(seat), HUNT_PACE), BotTactics.LEAST_CLOSING, BotTactics.MOST_CLOSING);
            if (seconds < soonest)
            {
                soonest = seconds;
                best = seat;
            }
        }
        return best;
    }

    // Running: from everyone in the mask, and (until the driver has a road) straight away from the nearest
    static ModeGoal Run(Vector3 at, int from, int me, Func<int, Vector3?> ballOf)
    {
        int nearest = ModeMatch.NONE;
        float closest = float.MaxValue;
        foreach (int seat in TimedModeRules.Seats(from & ~(1 << me)))
        {
            Vector3? ball = ballOf(seat);
            float distance = ball != null ? Flat(ball.Value - at) : float.MaxValue;
            if (distance < closest)
            {
                closest = distance;
                nearest = seat;
            }
        }
        ModeGoal away = Flee(at, nearest, ballOf);
        return new ModeGoal(away.Chase, away.Place, away.Place != null ? from & ~(1 << me) : 0);
    }

    /// <summary>How far ahead along its road a runner looks, in metres, and how often along it</summary>
    public const float RUN_LOOK = 140f, RUN_STEP = 10f;
    /// <summary>A lead of this many seconds is as good as any more</summary>
    public const float LEAD_ENOUGH = 4f;
    /// <summary>The pace a chaser is reckoned at, in m/s: a little over the runner's, for their boost</summary>
    public const float CHASER_PACE = 25f;

    /// <summary>
    /// How good a road is to run along (seconds): the least lead over any chaser on the way along it (theirs to get to each
    /// spot, where they are heading taken in, less the runner's), and the lead at its end for a little. Turning round to
    /// take it costs time, and so does every sharp bend. A road that ends early counts as caught there. facing: the way
    /// the runner moves; path: corners, the runner's own spot first
    /// </summary>
    public static float Lead(IReadOnlyList<Vector3> path, Vector3 facing, IReadOnlyList<Vector3> chasers, IReadOnlyList<Vector3> velocities)
    {
        if (path.Count < 2)
            return float.NegativeInfinity;
        float bends = Mathf.Max(0f, Turn(facing, path[1] - path[0]) - 45f) / 90f;
        float least = float.MaxValue, lead = 0f, driven = 0f, next = RUN_STEP;
        for (int i = 1; i < path.Count && driven < RUN_LOOK; i++)
        {
            if (i > 1)
                bends += Mathf.Max(0f, Turn(path[i - 1] - path[i - 2], path[i] - path[i - 1]) - 30f) / 180f;
            float length = Flat(path[i] - path[i - 1]);
            while (next <= driven + length && next <= RUN_LOOK)
            {
                Vector3 spot = Vector3.Lerp(path[i - 1], path[i], (next - driven) / length);
                lead = LEAD_ENOUGH;
                for (int c = 0; c < chasers.Count; c++)
                {
                    // Half a second of the way they're going: a chaser passing by has to turn round first
                    float theirs = Flat(spot - chasers[c] - velocities[c] * 0.5f) / CHASER_PACE + 0.5f;
                    lead = Mathf.Min(lead, theirs - next / HUNT_PACE - bends);
                }
                least = Mathf.Min(least, lead);
                next += RUN_STEP;
            }
            driven += length;
        }
        if (least == float.MaxValue)
            return float.NegativeInfinity;
        float shortOf = Mathf.Max(0f, RUN_LOOK - driven) / HUNT_PACE;
        return least + 0.5f * lead - 0.3f * shortOf - 0.5f * bends;
    }

    static float Turn(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return a.sqrMagnitude < 1e-4f || b.sqrMagnitude < 1e-4f ? 0f : Vector3.Angle(a, b);
    }

    static float Flat(Vector3 v)
    {
        return new Vector2(v.x, v.z).magnitude;
    }

    // The nearest other player still in who passes the test, or NONE
    static int Nearest(ModeMatch match, int me, Vector3 at, Func<int, Vector3?> ballOf, Func<int, bool> wanted)
    {
        int best = ModeMatch.NONE;
        float bestDistance = float.MaxValue;
        foreach (int seat in TimedModeRules.Seats(match.Players & ~match.Out))
        {
            if (seat == me || !wanted(seat))
                continue;
            Vector3? ball = ballOf(seat);
            if (ball == null)
                continue;
            float distance = (ball.Value - at).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = seat;
            }
        }
        return best;
    }

    static ModeGoal Flee(Vector3 at, int threat, Func<int, Vector3?> ballOf)
    {
        Vector3? from = threat != ModeMatch.NONE ? ballOf(threat) : null;
        if (from == null)
            return ModeGoal.None;
        Vector3 away = at - from.Value;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
            away = Vector3.forward;
        return new ModeGoal(ModeMatch.NONE, at + away.normalized * FLEE);
    }
}
