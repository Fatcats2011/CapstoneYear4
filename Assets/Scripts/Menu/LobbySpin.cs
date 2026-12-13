using UnityEngine;

/// <summary>
/// Turning your scooter on its podium in player select, and in the Customize pop-up, to see it from every side (playtest,
/// 2026-12-12). The rules: how far a stick or key turns it. MenuInteractions reads the devices
/// </summary>
public static class LobbySpin
{
    /// <summary>How fast a fully held stick or key turns the scooter (degrees a second)</summary>
    public const float DEGREES_PER_SECOND = 140f;

    /// <summary>How far a stick has to lean before it turns the scooter</summary>
    public const float DEAD_ZONE = 0.25f;

    /// <summary>The horizontal input (-1 to 1, as the devices sum) as a turn this long (degrees, about the vertical)</summary>
    public static float Degrees(float horizontal, float seconds)
    {
        horizontal = Mathf.Clamp(horizontal, -1f, 1f);
        if (Mathf.Abs(horizontal) < DEAD_ZONE)
            return 0f;
        return horizontal * DEGREES_PER_SECOND * seconds;
    }

    /// <summary>
    /// Whether left and right (A / D, the left stick, the d-pad) are free to turn the scooter: they aren't while they scroll
    /// the customization sliders, which they always do offline, and online while X has the sliders open. The right stick and
    /// Q / E turn it either way
    /// </summary>
    public static bool LeftRightFree(bool online, bool switching, bool slidersOpen)
    {
        return online && !switching && !slidersOpen;
    }
}
