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

    /// <summary>Whether the bot could race for the package: it has a place already or one is free (joins nothing)</summary>
    public static bool HasRoom(int orderKey, int botSeat)
    {
        return !contenders.TryGetValue(orderKey, out List<int> seats) || seats.Contains(botSeat) || seats.Count < MAX_CONTENDERS;
    }

    /// <summary>Gives up the bot's place in any race</summary>
    public static void Leave(int botSeat)
    {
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
        hounds.Clear();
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

    /// <summary>Whether a bot at myDistance can race a human at humanDistance: first, or nearly</summary>
    public static bool CanContest(float myDistance, float humanDistance)
    {
        return myDistance <= humanDistance * 1.3f + 10f;
    }
}
