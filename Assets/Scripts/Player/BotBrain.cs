using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A CPU driver's choices (bots, phase G1 of docs/superpowers/specs/2026-10-23-modern-features-handoff.md, section 2):
/// where to go, how to steer, when to boost. It steers at the next corner of its path to the target (BotDriver asks the
/// Scooter NavMesh for it), boosting lined up on a far corner. BotDriver feeds it the scene
/// </summary>
public static class BotBrain
{
    /// <summary>Full lock this far off the target's bearing, in degrees</summary>
    public const float FULL_LOCK = 45f;
    /// <summary>Boosts only within this many degrees of the target...</summary>
    public const float BOOST_ANGLE = 15f;
    /// <summary>...and further than this, in metres (closer, it would overshoot: a boost carries it about 40 m, and one
    /// ending at a wall was braked against, bench 2026-12-01)</summary>
    public const float BOOST_DISTANCE = 40f;
    /// <summary>The least throttle in the sharpest turn</summary>
    public const float TURN_THROTTLE = 0.4f;
    /// <summary>A path corner this close on the ground (metres) counts as reached</summary>
    public const float CORNER_REACHED = 4f;

    /// <summary>A corner turning less than this (degrees) needs no slowing</summary>
    public const float GENTLE_TURN = 25f;
    /// <summary>The speed (m/s) it can take a right-angle corner at, and how hard it can slow for one (m/s²)</summary>
    public const float CORNER_SPEED = 15f, SLOWING = 22f;

    /// <summary>
    /// The fastest it should be going (m/s) to make a corner this far ahead (metres) that turns this much (degrees):
    /// no limit for a gentle one, tighter the sharper it is, relaxing with the room left to slow down
    /// </summary>
    public static float SpeedFor(float distance, float turn)
    {
        return SpeedFor(distance, turn, CORNER_SPEED);
    }

    /// <summary>SpeedFor with the speed (m/s) a right-angle corner can be taken at given, for a driver of another skill</summary>
    public static float SpeedFor(float distance, float turn, float cornerSpeed)
    {
        float off = Mathf.Abs(turn);
        if (off <= GENTLE_TURN)
            return float.PositiveInfinity;
        float atCorner = cornerSpeed * Mathf.Lerp(2f, 0.7f, Mathf.InverseLerp(GENTLE_TURN, 135f, off));
        return Mathf.Sqrt(atCorner * atCorner + 2f * SLOWING * Mathf.Max(distance, 0f));
    }

    /// <summary>SpeedFor with the speed it can be going at the corner (m/s) taken from a function of the turn (degrees), such as BotBends.SpeedAt</summary>
    public static float SpeedFor(float distance, float turn, System.Func<float, float> speedAtBend)
    {
        float off = Mathf.Abs(turn);
        if (off <= GENTLE_TURN)
            return float.PositiveInfinity;
        float atCorner = speedAtBend(off);
        return Mathf.Sqrt(atCorner * atCorner + 2f * SLOWING * Mathf.Max(distance, 0f));
    }

    /// <summary>
    /// Pedals to hold a speed limit: full ahead (or as the bearing says) under it; lifting within SPEED_MARGIN of it; on
    /// the brake over it
    /// </summary>
    public static void Pedals(float speed, float limit, float bearing, out float accelerate, out float brake)
    {
        accelerate = Throttle(bearing);
        brake = 0f;
        if (speed > limit + SPEED_MARGIN)
        {
            accelerate = 0f;
            brake = 1f;
        }
        else if (speed > limit)
        {
            accelerate = 0f;
        }
    }

    const float SPEED_MARGIN = 3f;

    /// <summary>The spot nearest on the ground (height ignored), or -1 with none</summary>
    public static int Nearest(Vector3 from, IReadOnlyList<Vector3> spots)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < spots.Count; i++)
        {
            float distance = Flat(spots[i] - from).sqrMagnitude;
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <summary>
    /// Which path corner to steer at, going on from the one it steered at last (1 for a new path: the first corner is
    /// where the path starts): the first from there not reached yet, else the last. -1 with no corners
    /// </summary>
    public static int NextCorner(Vector3 from, IReadOnlyList<Vector3> corners, int current)
    {
        if (corners.Count == 0)
            return -1;
        int i = Mathf.Clamp(current, 0, corners.Count - 1);
        while (i < corners.Count - 1 && Flat(corners[i] - from).magnitude <= CORNER_REACHED)
            i++;
        return i;
    }

    /// <summary>The bearing to a target from the way the scooter faces, in degrees: negative left, positive right</summary>
    public static float Bearing(Vector3 forward, Vector3 toTarget)
    {
        Vector3 flatForward = Flat(forward), flatTarget = Flat(toTarget);
        if (flatForward == Vector3.zero || flatTarget == Vector3.zero)
            return 0f;
        return Vector3.SignedAngle(flatForward, flatTarget, Vector3.up);
    }

    /// <summary>Steering, -1 to 1, towards a target</summary>
    public static float Steer(Vector3 forward, Vector3 toTarget)
    {
        return Mathf.Clamp(Bearing(forward, toTarget) / FULL_LOCK, -1f, 1f);
    }

    /// <summary>Throttle for how far off the bearing it is (degrees): full ahead, easing in a sharp turn</summary>
    public static float Throttle(float bearing)
    {
        float off = Mathf.Abs(bearing);
        if (off <= FULL_LOCK)
            return 1f;
        return Mathf.Lerp(1f, TURN_THROTTLE, (off - FULL_LOCK) / (180f - FULL_LOCK));
    }

    /// <summary>Whether to boost: lined up (bearing in degrees) on a target far enough away (metres)</summary>
    public static bool Boosts(float bearing, float distance)
    {
        return Mathf.Abs(bearing) <= BOOST_ANGLE && distance > BOOST_DISTANCE;
    }

    /// <summary>It drifts only this fast (m/s)... (14 left most sharp bends undrifted: bots reach them slower than the user, bench 2026-12-01)</summary>
    public const float DRIFT_SPEED = 11f;
    /// <summary>...into a bend turning at least this much (degrees)...</summary>
    public const float DRIFT_BEND = 50f;
    /// <summary>...this near (metres)</summary>
    public const float DRIFT_NEAR = 12f;
    /// <summary>A held drift lasts while it's still this far off its aim (degrees): lined up again, it lets go for the drift boost</summary>
    public const float DRIFT_KEEP = 15f;

    /// <summary>
    /// Whether to hold the drift button this frame: it starts at DRIFT_SPEED or faster with a bend of DRIFT_BEND degrees
    /// or more (bendAhead, signed) within DRIFT_NEAR metres, and keeps holding while it's DRIFT_KEEP degrees or more off its
    /// aim (bearing) or still entering the bend. Never while boosting, reversing or in the air (the game wouldn't drift)
    /// </summary>
    public static bool DriftHold(bool holding, float speed, float bendAhead, float distanceToBend, float bearing, bool boosting, bool reversing, bool grounded)
    {
        return DriftHold(holding, speed, bendAhead, distanceToBend, bearing, boosting, reversing, grounded, 0f, false);
    }

    /// <summary>A held drift lets go below this speed (m/s)...</summary>
    public const float DRIFT_LEAST_SPEED = DRIFT_SPEED - 4f;
    /// <summary>...or once held this long (seconds)</summary>
    public const float DRIFT_LONGEST = 2f;

    /// <summary>
    /// DriftHold, with how long it has held the drift (seconds) and whether it must let go now (an edge or a jump ahead,
    /// off its line): a held drift also ends below DRIFT_LEAST_SPEED or after DRIFT_LONGEST
    /// </summary>
    public static bool DriftHold(bool holding, float speed, float bendAhead, float distanceToBend, float bearing, bool boosting, bool reversing, bool grounded, float heldFor, bool mustLetGo)
    {
        if (mustLetGo || boosting || reversing || !grounded)
            return false;
        if (holding && (speed < DRIFT_LEAST_SPEED || heldFor >= DRIFT_LONGEST))
            return false;
        bool into = speed >= DRIFT_SPEED && Mathf.Abs(bendAhead) >= DRIFT_BEND && distanceToBend <= DRIFT_NEAR;
        if (!holding)
            return into;
        return into || Mathf.Abs(bearing) >= DRIFT_KEEP;
    }

    /// <summary>Slower than this (m/s) with its aim at least BACK_TURN_START degrees behind, it backs round...</summary>
    public const float BACK_TURN_SPEED = 4f;
    /// <summary>...the aim this far off (degrees) or more...</summary>
    public const float BACK_TURN_START = 110f;
    /// <summary>...until it's within this many degrees of it...</summary>
    public const float BACK_TURN_DONE = 60f;
    /// <summary>...or it has backed this long (seconds), or it's backing faster than this (m/s): it can't stop in the room it looked at</summary>
    public const float BACK_TURN_LONGEST = 3f, BACK_TURN_MOST_SPEED = 6f;

    /// <summary>
    /// Whether to back round towards an aim behind it (bearing in degrees) rather than U-turn forward, whose circle is
    /// wider than a bridge: from nearly a standstill (under BACK_TURN_SPEED) with the aim BACK_TURN_START or more off, and
    /// on while it's still BACK_TURN_DONE or more off, for BACK_TURN_LONGEST at most. Never without room behind (water)
    /// </summary>
    public static bool BacksRound(bool backing, float speed, float bearing, float backedFor, bool roomBehind)
    {
        if (!roomBehind || backedFor >= BACK_TURN_LONGEST)
            return false;
        if (backing)
            return Mathf.Abs(bearing) > BACK_TURN_DONE && speed < BACK_TURN_MOST_SPEED;
        return speed < BACK_TURN_SPEED && Mathf.Abs(bearing) >= BACK_TURN_START;
    }

    /// <summary>The road must let it go this much faster (m/s) than now for a boost to be worth it</summary>
    public const float BOOST_SPARE = 10f;

    /// <summary>
    /// Whether the road ahead is clear for a boost: straight on for BOOST_DISTANCE metres or more, and no bend ahead that
    /// needs a speed (bendSpeed, m/s) under BOOST_SPARE more than it's going now
    /// </summary>
    public static bool BoostClear(float straightAhead, float bendSpeed, float speed)
    {
        return straightAhead >= BOOST_DISTANCE && bendSpeed >= speed + BOOST_SPARE;
    }

    static Vector3 Flat(Vector3 v)
    {
        return new Vector3(v.x, 0f, v.z);
    }
}

/// <summary>
/// Whether a CPU driver is stuck: under a metre of progress in 1.2 seconds (a wall, a kerb, a corner) backs it out, then it
/// drives again. Stuck again soon after, it backs further, and Repeats says so (the driver gives up on what it went for)
/// </summary>
public class BotStuck
{
    public const float STUCK_AFTER = 1.2f;
    public const float PROGRESS = 1f;
    public const float REVERSE_FOR = 1f;
    public const float REVERSE_MOST = 2.5f;
    public const float AGAIN_WITHIN = 5f; // getting stuck this soon after driving off counts as the same spot

    Vector3 since;
    float watched;
    float reversing;
    float sinceFreed = float.PositiveInfinity;
    bool started;

    public bool Reversing => reversing > 0f;

    /// <summary>How many times running it's been stuck at the same spot, 0 when it's driving free</summary>
    public int Repeats { get; private set; }

    /// <summary>A frame went by at this position: whether it's backing out now</summary>
    public bool Tick(Vector3 position, float deltaTime)
    {
        if (!started)
        {
            started = true;
            since = position;
            return false;
        }

        if (reversing > 0f)
        {
            reversing -= deltaTime;
            if (reversing <= 0f)
            {
                since = position;
                watched = 0f;
                sinceFreed = 0f;
            }
            return Reversing;
        }

        sinceFreed += deltaTime;
        if (sinceFreed > AGAIN_WITHIN)
            Repeats = 0;
        watched += deltaTime;
        if ((position - since).magnitude >= PROGRESS)
        {
            since = position;
            watched = 0f;
        }
        else if (watched >= STUCK_AFTER)
        {
            Repeats++;
            reversing = Mathf.Min(REVERSE_FOR * Repeats, REVERSE_MOST);
            watched = 0f;
        }
        return Reversing;
    }
}
