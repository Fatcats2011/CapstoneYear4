using UnityEngine;

/// <summary>
/// The shape of a steal's reach: an ellipse ("football") on the ground around the thief, long axis through the front
/// and back, wide across the sides. A scooter's steal trigger is a round capsule (the broad phase, SIDE_RADIUS), and two
/// of them meet when their centres are twice a radius apart, so the reach in centres is twice each half-axis. A victim
/// beside the thief is reachable further out than one dead ahead or behind, where the thief can see them coming
/// </summary>
public static class StealReach
{
    /// <summary>Half the reach (metres) to the sides: the trigger capsule's radius</summary>
    public const float SIDE_RADIUS = 2.8f;

    /// <summary>Half the reach (metres) to the front and the back</summary>
    public const float FRONT_RADIUS = 2.15f;

    /// <summary>
    /// Whether a victim is in reach of a thief. The offset is the victim's position in the thief's own space (x to the
    /// side, z ahead; the height doesn't count)
    /// </summary>
    public static bool Inside(Vector3 offsetInThiefSpace)
    {
        float x = offsetInThiefSpace.x / (2f * SIDE_RADIUS);
        float z = offsetInThiefSpace.z / (2f * FRONT_RADIUS);
        return x * x + z * z <= 1f;
    }

    /// <summary>Whether a victim at a world position is in reach of the thief's transform (its facing is the thief's)</summary>
    public static bool Inside(Transform thief, Vector3 victimPosition)
    {
        return Inside(thief.InverseTransformDirection(victimPosition - thief.position)); // direction: the scooter's scale doesn't count
    }
}
