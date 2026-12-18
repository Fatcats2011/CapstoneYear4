using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the CPU drivers on this machine share so a human feels them without being swarmed (docs/superpowers/specs/
/// 2026-12-01-bot-driving-and-presence-design.md): each package is contested or not, rolled once; at most two bots race
/// for one package; one bot hounds a human who carries. Bots on one host share this static state
/// </summary>
public static class BotClaims
{
    /// <summary>The chance a package a human is heading for gets contested at all, rolled once per package</summary>
    public const float CONTEST_CHANCE = 0.55f;
    /// <summary>The most bots racing for one package</summary>
    public const int MAX_CONTENDERS = 2;
    /// <summary>A bot this desperate (0 to 1) hounds a human even when another bot already does</summary>
    public const float HOUND_DESPERATE = 0.75f;

    static readonly Dictionary<int, bool> rolled = new Dictionary<int, bool>();
    // Order key -> the bot seats racing for it
    static readonly Dictionary<int, List<int>> contenders = new Dictionary<int, List<int>>();
    // Bot seat -> the human seat it hounds
    static readonly Dictionary<int, int> hounds = new Dictionary<int, int>();

    /// <summary>Whether this package is contested; rolled the first time asked and remembered</summary>
    public static bool ContestOpen(int orderKey, Func<float> roll)
    {
        if (!rolled.TryGetValue(orderKey, out bool open))
        {
            open = roll() < CONTEST_CHANCE;
            rolled[orderKey] = open;
        }
        return open;
    }

    /// <summary>The package is taken, delivered or back in the pool: its roll and its racers go, so the next one rolls afresh</summary>
    public static void Forget(int orderKey)
    {
        rolled.Remove(orderKey);
        contenders.Remove(orderKey);
    }

    /// <summary>Forgets every roll and race of a package that is not free to take now (freeKeys: the ones that are)</summary>
    public static void Sweep(ICollection<int> freeKeys)
    {
        List<int> gone = new List<int>();
        foreach (int key in rolled.Keys)
        {
            if (!freeKeys.Contains(key))
                gone.Add(key);
        }
        foreach (int key in contenders.Keys)
        {
            if (!freeKeys.Contains(key) && !gone.Contains(key))
                gone.Add(key);
        }
        foreach (int key in gone)
            Forget(key);
    }

    /// <summary>How often a human velocity is re-estimated, in seconds</summary>
    public const float SAMPLE_EVERY = 0.2f;

    struct Sample
    {
        public Vector3 Position;
        public float Time;
        public Vector3 Velocity;
    }

    static readonly Dictionary<int, Sample> seen = new Dictionary<int, Sample>();

    /// <summary>
    /// A human velocity, estimated from how far their scooter moved since the last sample (online humans are moved by
    /// transform, so a Rigidbody says nothing). Shared by every bot: re-sampled at most every SAMPLE_EVERY seconds, the
    /// last estimate between. Zero on the first sight
    /// </summary>
    public static Vector3 VelocityOf(int seat, Vector3 position, float time)
    {
        if (!seen.TryGetValue(seat, out Sample before))
        {
            seen[seat] = new Sample { Position = position, Time = time };
            return Vector3.zero;
        }
        if (time - before.Time < SAMPLE_EVERY)
            return before.Velocity;
        Vector3 velocity = BotContest.Velocity(before.Position, position, time - before.Time);
        seen[seat] = new Sample { Position = position, Time = time, Velocity = velocity };
        return velocity;
    }

    /// <summary>Takes a place racing for the package: true when it has one already or one is free</summary>
    public static bool Join(int orderKey, int botSeat)
    {
        if (!contenders.TryGetValue(orderKey, out List<int> seats))
        {
            seats = new List<int>();
            contenders[orderKey] = seats;
        }
        if (seats.Contains(botSeat))
            return true;
        if (seats.Count >= MAX_CONTENDERS)
            return false;
        seats.Add(botSeat);
        return true;
    }

    /// <summary>
    /// A package a human is heading for, as this bot sees it: always HumanHeading; Full when other bots hold both its places
    /// (no bot may then go for it at all); else Contested when the contest is open and the bot can race the human (pushed
    /// to race). The roll decides only the push: any bot that goes for it still takes a place (ClaimsPlace)
    /// </summary>
    public static BotOption MarkHeading(BotOption option, int orderKey, int botSeat, bool contestOpen, bool canContest)
    {
        option.HumanHeading = true;
        if (!HasRoom(orderKey, botSeat))
        {
            option.Full = true;
            option.Contested = false;
            return option;
        }
        if (contestOpen && canContest)
            option.Contested = true;
        return option;
    }

    /// <summary>Whether going for this option takes a place racing for its package: an order a human is heading for, contested or not</summary>
    public static bool ClaimsPlace(BotOption picked)
    {
        return picked.Kind == BotOptionKind.Order && (picked.HumanHeading || picked.Contested);
    }

    /// <summary>Whether the bot could race for the package: it has a place already or one is free (joins nothing)</summary>
    public static bool HasRoom(int orderKey, int botSeat)
    {
        return !contenders.TryGetValue(orderKey, out List<int> seats) || seats.Contains(botSeat) || seats.Count < MAX_CONTENDERS;
    }

    // Bot seat -> the package it is on its way to and when it reckons to be there
    static readonly Dictionary<int, KeyValuePair<int, float>> going = new Dictionary<int, KeyValuePair<int, float>>();

    /// <summary>This much sooner (seconds) is clearly first</summary>
    public const float CLEARLY_FIRST = 1.5f;

    /// <summary>The bot says which package it is going for and when it reckons to be there</summary>
    public static void GoFor(int botSeat, int orderKey, float arrives)
    {
        going[botSeat] = new KeyValuePair<int, float>(orderKey, arrives);
    }

    /// <summary>Whether another bot on its way to this package clearly gets there before this one would</summary>
    public static bool BeatenTo(int orderKey, int botSeat, float arrives)
    {
        foreach (KeyValuePair<int, KeyValuePair<int, float>> pair in going)
        {
            if (pair.Key != botSeat && pair.Value.Key == orderKey && pair.Value.Value + CLEARLY_FIRST < arrives)
                return true;
        }
        return false;
    }

    /// <summary>Gives up the bot's place in any race</summary>
    public static void Leave(int botSeat)
    {
        going.Remove(botSeat);
        foreach (List<int> seats in contenders.Values)
            seats.Remove(botSeat);
    }

    /// <summary>Whether a bot other than this one hounds that human</summary>
    public static bool HoundedByOther(int humanSeat, int botSeat)
    {
        foreach (KeyValuePair<int, int> pair in hounds)
        {
            if (pair.Value == humanSeat && pair.Key != botSeat)
                return true;
        }
        return false;
    }

    public static void Hound(int botSeat, int humanSeat)
    {
        hounds[botSeat] = humanSeat;
    }

    public static void Unhound(int botSeat)
    {
        hounds.Remove(botSeat);
    }

    /// <summary>A seat emptied: whatever it held as a bot or as the hounded human goes</summary>
    public static void ReleaseSeat(int seat)
    {
        Leave(seat);
        seen.Remove(seat);
        hounds.Remove(seat);
        List<int> hunters = null;
        foreach (KeyValuePair<int, int> pair in hounds)
        {
            if (pair.Value == seat)
            {
                if (hunters == null)
                    hunters = new List<int>();
                hunters.Add(pair.Key);
            }
        }
        if (hunters != null)
        {
            foreach (int bot in hunters)
                hounds.Remove(bot);
        }
    }

    /// <summary>A new round: forget the rolls, the races and the hounds</summary>
    public static void Clear()
    {
        rolled.Clear();
        contenders.Clear();
        going.Clear();
        hounds.Clear();
        seen.Clear();
    }
}

/// <summary>How a bot reads a human's drive: which package they are making for, and whether it can race them to it</summary>
public static class BotContest
{
    /// <summary>The furthest package a human counts as heading for, in metres</summary>
    public const float REACH = 120f;
    /// <summary>The widest angle between a human's heading and a package for it to count, in degrees</summary>
    public const float MAX_ANGLE = 35f;
    /// <summary>The slowest a human can be going and still count as heading anywhere, in m/s</summary>
    public const float MIN_SPEED = 5f;

    /// <summary>
    /// The package the human is heading for (its index in orders): within REACH, the smallest angle to their velocity on the
    /// ground, at most MAX_ANGLE, and they are going at least MIN_SPEED. -1 when none
    /// </summary>
    public static int HeadingFor(Vector3 humanPos, Vector3 humanVelocity, IReadOnlyList<Vector3> orders)
    {
        Vector3 heading = new Vector3(humanVelocity.x, 0f, humanVelocity.z);
        if (heading.magnitude < MIN_SPEED)
            return -1;
        int best = -1;
        float bestAngle = MAX_ANGLE;
        for (int i = 0; i < orders.Count; i++)
        {
            Vector3 to = orders[i] - humanPos;
            to.y = 0f;
            if (to.magnitude > REACH || to.sqrMagnitude < 1e-4f)
                continue;
            float angle = Vector3.Angle(heading, to);
            if (angle <= bestAngle)
            {
                best = i;
                bestAngle = angle;
            }
        }
        return best;
    }

    /// <summary>The fastest a scooter really goes, in m/s; a move faster than this was a respawn or a teleport</summary>
    public const float MAX_SPEED = 60f;

    /// <summary>Velocity from a move between two samples dt seconds apart; zero when dt is not positive or the move was a jump</summary>
    public static Vector3 Velocity(Vector3 before, Vector3 now, float dt)
    {
        if (dt <= 0f)
            return Vector3.zero;
        Vector3 velocity = (now - before) / dt;
        return velocity.magnitude > MAX_SPEED ? Vector3.zero : velocity;
    }

    /// <summary>Whether a bot at myDistance can race a human at humanDistance: first, or nearly</summary>
    public static bool CanContest(float myDistance, float humanDistance)
    {
        return myDistance <= humanDistance * 1.3f + 10f;
    }
}
