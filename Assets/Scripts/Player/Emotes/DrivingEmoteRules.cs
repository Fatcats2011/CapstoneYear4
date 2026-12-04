using UnityEngine;

/// <summary>
/// When a ghost plays its driving moves: the short ones that come by themselves while it just drives (PlayerEmotes), so
/// a ghost doing nothing special still shows some life. Every number is here, to tune in playtests. These only ask for a
/// move: GhostEmoteRules still decides whether it plays (priorities and cooldowns).
/// - Landing, NearMiss: reactions (a jump landed while driving, a rival shaving past). They play whenever the chance says so.
/// - TurnLean, LookBack, SideGlance, ParcelCheck, Cruise: ambient. Each waits for a quiet spell with nothing playing
///   (QUIET_SECONDS, or only a calmer driving move playing: Free), on the ground and moving (Driving); all but TurnLean
///   also wait for no boost and no hard turn (Steady), so they never fight the steering or a boost's own move.
/// - Each one comes at a moment (Due: a condition held long enough, then every so often while it holds) and then only
///   by chance (Roll), so they surprise instead of repeating.
/// Pure: plain values in, a decision out
/// </summary>
public static class DrivingEmoteRules
{
    /// <summary>Slower than this (m/s, flat) the ghost isn't really driving: no ambient move (standing still is Bored's)</summary>
    public const float MOVING_SPEED = 6f;

    /// <summary>Seconds with nothing playing before an ambient move may start, so they never come back to back</summary>
    public const float QUIET_SECONDS = 2.5f;

    /// <summary>
    /// Degrees a second the heading turns: from TURN_RATE it is a hard turn (TurnLean; the looks wait), under
    /// STRAIGHT_RATE it goes straight (Cruise). A drift counts as a hard turn its own way
    /// </summary>
    public const float TURN_RATE = 70f, STRAIGHT_RATE = 15f;

    /// <summary>Seconds a hard turn the same way lasts before the lean comes, and the chance it does</summary>
    public const float TURN_SECONDS = 0.35f, LEAN_CHANCE = 0.6f;

    /// <summary>
    /// Cruise: going straight at CRUISE_SPEED (m/s) or more for CRUISE_FIRST seconds, then every CRUISE_EVERY while it
    /// still does; each time at CRUISE_CHANCE
    /// </summary>
    public const float CRUISE_SPEED = 18f, CRUISE_FIRST = 2.5f, CRUISE_EVERY = 6f, CRUISE_CHANCE = 0.4f;

    /// <summary>
    /// LookBack: holding nothing (a carrier has SideEye and JumpScare), a rival behind within LOOK_BACK_METRES for
    /// LOOK_BACK_FIRST seconds, then every LOOK_BACK_EVERY while one is; each time at LOOK_BACK_CHANCE
    /// </summary>
    public const float LOOK_BACK_METRES = 12f, LOOK_BACK_FIRST = 0.8f, LOOK_BACK_EVERY = 5f, LOOK_BACK_CHANCE = 0.5f;

    /// <summary>
    /// SideGlance: a rival alongside (BESIDE: within about 60 degrees of straight across) within ALONGSIDE_METRES, going
    /// the same way, for ALONGSIDE_FIRST seconds, then every ALONGSIDE_EVERY; each time at GLANCE_CHANCE
    /// </summary>
    public const float ALONGSIDE_METRES = 7f, ALONGSIDE_FIRST = 0.5f, ALONGSIDE_EVERY = 4f, GLANCE_CHANCE = 0.6f;

    /// <summary>|cos| of the angle between the heading and the way to a rival under which the rival is beside, not ahead or behind</summary>
    public const float BESIDE = 0.5f;

    /// <summary>
    /// ParcelCheck: carrying (not the golden order: that has TreasureHold), with no rival within
    /// PlayerEmoteRules.SIDE_EYE_METRES (those are SideEye's), for
    /// PARCEL_FIRST seconds, then every PARCEL_EVERY; each time at PARCEL_CHANCE
    /// </summary>
    public const float PARCEL_FIRST = 4f, PARCEL_EVERY = 8f, PARCEL_CHANCE = 0.45f;

    /// <summary>Landing: at least this long in the air (seconds) before it touches down; at LAND_CHANCE</summary>
    public const float LAND_AIR = 0.45f, LAND_CHANCE = 0.8f;

    /// <summary>
    /// NearMiss: a rival that was closing in passes its nearest within NEAR_MISS_METRES at NEAR_MISS_SPEED (m/s, the
    /// two scooters' speed against each other) or more; at NEAR_MISS_CHANCE
    /// </summary>
    public const float NEAR_MISS_METRES = 2.5f, NEAR_MISS_SPEED = 8f, NEAR_MISS_CHANCE = 0.8f;

    /// <summary>Below this length a flattened vector has no direction</summary>
    const float MIN_FLAT = 0.001f;

    /// <summary>The driving moves that wait for a quiet spell (the ambient ones)</summary>
    public static bool Ambient(GhostAction action)
    {
        switch (action)
        {
            case GhostAction.TurnLean:
            case GhostAction.LookBack:
            case GhostAction.SideGlance:
            case GhostAction.Cruise:
            case GhostAction.ParcelCheck:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Whether an ambient move may start: QUIET_SECONDS with nothing playing, or only a calmer ambient move playing
    /// (a lean into a turn cuts into a cruise)
    /// </summary>
    /// <param name="quietFor">Seconds with nothing playing</param>
    /// <param name="playing">The action playing now, if any</param>
    public static bool Free(GhostAction action, float quietFor, GhostAction? playing)
    {
        if (!playing.HasValue)
            return quietFor >= QUIET_SECONDS;
        return Ambient(playing.Value) && GhostEmoteRules.Priority(action) > GhostEmoteRules.Priority(playing.Value);
    }

    /// <summary>On the ground and moving: an ambient move can play</summary>
    public static bool Driving(float speed, bool grounded)
    {
        return grounded && speed >= MOVING_SPEED;
    }

    /// <summary>No boost and no hard turn: a look round or a cruise doesn't fight the steering or the boost's own move</summary>
    public static bool Steady(float yawRate, bool boosting)
    {
        return !boosting && Mathf.Abs(yawRate) < TURN_RATE;
    }

    /// <summary>How fast the heading turns, in degrees a second: + to its right (seen from above), flat. 0 for no time or no heading</summary>
    public static float YawRate(Vector3 before, Vector3 now, float dt)
    {
        before.y = 0f;
        now.y = 0f;
        if (dt <= 0f || before.magnitude < MIN_FLAT || now.magnitude < MIN_FLAT)
            return 0f;
        return Vector3.SignedAngle(before, now, Vector3.up) / dt;
    }

    /// <summary>
    /// Which way it turns hard: +1 its right, -1 its left, 0 not hard (or too slow to count). A drift is a hard turn its
    /// own way (driftRight), however the heading swings
    /// </summary>
    public static int TurnSide(float yawRate, float speed, bool drifting, bool driftRight)
    {
        if (speed < MOVING_SPEED)
            return 0;
        if (drifting)
            return driftRight ? 1 : -1;
        if (yawRate >= TURN_RATE)
            return 1;
        if (yawRate <= -TURN_RATE)
            return -1;
        return 0;
    }

    /// <summary>Going straight and fast: a cruise</summary>
    public static bool Straight(float yawRate, float speed)
    {
        return speed >= CRUISE_SPEED && Mathf.Abs(yawRate) < STRAIGHT_RATE;
    }

    /// <summary>Seconds a condition has held, after dt more: back to 0 once it doesn't</summary>
    public static float For(float heldFor, bool holds, float dt)
    {
        return holds ? heldFor + dt : 0f;
    }

    /// <summary>
    /// Whether a moment comes as a condition's time held goes from before to now: at first, then every "every" seconds
    /// after it (never again when every is 0 or less)
    /// </summary>
    public static bool Due(float before, float now, float first, float every)
    {
        return Moments(now, first, every) > Moments(before, first, every);
    }

    static int Moments(float time, float first, float every)
    {
        if (time < first)
            return 0;
        if (every <= 0f)
            return 1;
        return Mathf.FloorToInt((time - first) / every) + 1;
    }

    /// <summary>Whether a roll (0 to 1) comes up under the chance</summary>
    public static bool Roll(double roll, float chance)
    {
        return roll < chance;
    }

    /// <summary>A landing: on the ground now, after at least LAND_AIR seconds in the air</summary>
    public static bool Landed(float airBefore, bool grounded)
    {
        return grounded && airBefore >= LAND_AIR;
    }

    /// <summary>Which side the other is on: +1 its right, -1 its left (flat). 0 straight ahead, behind, or no direction</summary>
    /// <param name="forward">Where this one faces</param>
    /// <param name="toOther">From this one to the other</param>
    public static int SideOf(Vector3 forward, Vector3 toOther)
    {
        forward.y = 0f;
        toOther.y = 0f;
        if (forward.magnitude < MIN_FLAT || toOther.magnitude < MIN_FLAT)
            return 0;
        float across = Vector3.Dot(Vector3.Cross(Vector3.up, forward.normalized), toOther);
        return across > MIN_FLAT ? 1 : across < -MIN_FLAT ? -1 : 0;
    }

    /// <summary>Whether the other is beside it (not ahead, not behind), flat: within about 60 degrees of straight across</summary>
    public static bool Beside(Vector3 forward, Vector3 toOther)
    {
        forward.y = 0f;
        toOther.y = 0f;
        if (forward.magnitude < MIN_FLAT || toOther.magnitude < MIN_FLAT)
            return false;
        return Mathf.Abs(Vector3.Dot(forward.normalized, toOther.normalized)) <= BESIDE;
    }

    /// <summary>Whether two flat velocities go the same way (both moving, less than a right angle apart)</summary>
    public static bool SameWay(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return a.magnitude >= MOVING_SPEED && b.magnitude >= MOVING_SPEED && Vector3.Dot(a, b) > 0f;
    }

    /// <summary>
    /// A near miss: the rival was closing in and now isn't (it has passed its nearest), within NEAR_MISS_METRES, the two
    /// going at NEAR_MISS_SPEED or more against each other
    /// </summary>
    public static bool NearMiss(bool wasClosing, bool closing, float gap, float relativeSpeed)
    {
        return wasClosing && !closing && gap <= NEAR_MISS_METRES && relativeSpeed >= NEAR_MISS_SPEED;
    }
}
