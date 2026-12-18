using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Catching a moving rival: where on the road ahead of it a CPU driver can meet it, and whether a horn boost pressed now
/// runs into it. The way the rival is expected to go is a list of points (its path to its drop-off, or straight on), at
/// the speed it has now. Pure: BotDriver feeds it the scene
/// </summary>
public static class BotIntercept
{
    /// <summary>The furthest ahead (seconds) it aims at a rival</summary>
    public const float LONGEST = 4f;
    /// <summary>It reckons on driving at least this fast (m/s) to the meeting point: a slow moment passes</summary>
    public const float LEAST_SPEED = 22f;
    /// <summary>A meeting counts from this close (metres): about a steal's reach</summary>
    public const float REACH = 4f;
    /// <summary>A rival turned further than this (degrees) from the way to its drop-off is going somewhere else</summary>
    public const float OFF_ROUTE = 75f;
    /// <summary>Slower than this (m/s) a rival counts as standing: which way it is moving says nothing</summary>
    public const float STANDING = 4f;

    /// <summary>The longest boost it presses for a hit (seconds before the hit), and a check's step</summary>
    public const float STRIKE_LONGEST = 1.3f, STRIKE_STEP = 0.05f;
    /// <summary>How much of a steal's reach it counts on (1: all of it)</summary>
    public const float STRIKE_REACH = 0.75f;
    /// <summary>No strike is looked for further away than this (metres)</summary>
    public const float STRIKE_DISTANCE = 45f;
    /// <summary>This near its victim (metres) it keeps the horn for the hit</summary>
    public const float SAVE_HORN = 45f;

    /// <summary>The point this far (metres) along a route; its last point past the end</summary>
    public static Vector3 Along(IReadOnlyList<Vector3> route, float distance, out int segment)
    {
        segment = 0;
        if (route.Count == 0)
            return Vector3.zero;
        for (int i = 1; i < route.Count; i++)
        {
            segment = i - 1;
            float length = Flat(route[i] - route[i - 1]);
            if (distance <= length)
                return length > 1e-4f ? Vector3.Lerp(route[i - 1], route[i], Mathf.Max(0f, distance) / length) : route[i];
            distance -= length;
        }
        return route[route.Count - 1];
    }

    /// <summary>
    /// When (seconds from now) a driver at mySpeed first gets to where the rival then is, going along its route at
    /// rivalSpeed, no later than longest. When it never does (the rival is running away from it) only as far ahead as the
    /// rival is now, so it follows it rather than taking another road. It drives roads, not straight lines, so the way there is
    /// taken as detour times the distance
    /// </summary>
    public static float MeetTime(Vector3 me, float mySpeed, IReadOnlyList<Vector3> route, float rivalSpeed, float longest, float detour = 1.08f)
    {
        const float STEP = 0.2f;
        float speed = Mathf.Max(mySpeed, LEAST_SPEED);
        for (float t = 0f; t < longest; t += STEP)
            if (Flat(Along(route, rivalSpeed * t, out int _) - me) * detour <= speed * t + REACH)
                return t;
        return Mathf.Min(longest, Flat(Along(route, 0f, out int _) - me) / speed);
    }

    /// <summary>How far (metres) to the right of a line a rival is, at the point of the line nearest it ahead of this one; 0 when it's beyond its ends</summary>
    public static float SideOf(IReadOnlyList<Vector3> line, int from, Vector3 rival)
    {
        int near = BotLine.Nearest(line, rival, from);
        if (near < 1 || near >= line.Count - 1)
            return 0f;
        Vector3 along = line[near + 1] - line[near - 1], off = rival - line[near];
        along.y = off.y = 0f;
        return along.sqrMagnitude > 1e-4f ? Vector3.Dot(off, Vector3.Cross(Vector3.up, along.normalized)) : 0f;
    }

    /// <summary>Whether the rival's velocity is away from this way (the start of its route): it is going somewhere else</summary>
    public static bool OffRoute(Vector3 velocity, Vector3 way)
    {
        velocity.y = way.y = 0f;
        return velocity.magnitude > STANDING && way.sqrMagnitude > 1e-4f && Vector3.Angle(velocity, way) > OFF_ROUTE;
    }

    /// <summary>
    /// Whether a horn boost pressed now runs into the rival: the scooter rolled through the model holding its heading
    /// (aimError degrees off: a person misjudges it too) against the rival along its route, until it is inside part of a
    /// steal's reach (StealReach). hitIn: how soon (seconds)
    /// </summary>
    public static bool Strikes(ScooterState me, in ScooterTuning tuning, IReadOnlyList<Vector3> route, float rivalSpeed, float aimError, out float hitIn)
    {
        me.Heading += aimError;
        Quaternion error = Quaternion.Euler(0f, aimError, 0f);
        Vector3 velocity = error * new Vector3(me.Velocity.x, 0f, me.Velocity.y);
        me.Velocity = new Vector2(velocity.x, velocity.z);
        ScooterInput input = new ScooterInput { Accelerate = 1f, Boost = true };
        for (hitIn = 0f; hitIn <= STRIKE_LONGEST; hitIn += STRIKE_STEP)
        {
            Vector3 rival = Along(route, rivalSpeed * hitIn, out int _);
            Vector3 off = Quaternion.Euler(0f, -me.Heading, 0f) * new Vector3(rival.x - me.Position.x, 0f, rival.z - me.Position.y);
            if (StealReach.Inside(off / STRIKE_REACH))
                return true;
            ScooterModel.Step(ref me, input, tuning, ScooterFit.Default, STRIKE_STEP);
            input.Boost = false;
        }
        return false;
    }

    /// <summary>How long a personality takes to see a hit is on (seconds), and how far its aim is out at most (degrees)</summary>
    public static float Reaction(BotKind kind) => kind == BotKind.Thief ? 0.12f : kind == BotKind.Hunter ? 0.18f : 0.28f;
    public static float AimError(BotKind kind) => kind == BotKind.Thief ? 3f : kind == BotKind.Hunter ? 4f : 6f;

    static float Flat(Vector3 v)
    {
        return new Vector2(v.x, v.z).magnitude;
    }
}
