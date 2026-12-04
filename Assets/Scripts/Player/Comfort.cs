/// <summary>
/// Options → Accessibility → Reduce motion: with it on, boosting never widens the view (OrbitalCamera), a steal
/// never kicks the camera, and the speed lines never show (BallDriving). Rumble: how hard pads shake, OFF to STRONG (Haptics). Saved in settings.cfg
/// </summary>
public static class Comfort
{
    /// <summary>The speed lines' material value that shows none (lower shows more)</summary>
    public const float NO_SPEED_LINES = 1f;

    public static bool ReduceMotion;

    /// <summary>How hard pads shake: OFF, LOW, NORMAL or STRONG (HapticRules.Factor). Haptics writes every motor at it</summary>
    public static RumbleLevel Level = RumbleLevel.Normal;

    /// <summary>Whether pads shake at all. Setting it on picks NORMAL</summary>
    public static bool Rumble
    {
        get { return Level != RumbleLevel.Off; }
        set { Level = value ? RumbleLevel.Normal : RumbleLevel.Off; }
    }

    /// <summary>A pad's motor speed to set at the Rumble strength: none with it off, never over 1</summary>
    public static float Motor(float wanted)
    {
        return HapticRules.Motor(wanted, Level);
    }

    /// <summary>The field of view a camera heads for: the boost's wide one only while boosting, and only with motion on</summary>
    public static float TargetFov(bool boostWide, float boostFov, float normalFov)
    {
        return boostWide && !ReduceMotion ? boostFov : normalFov;
    }

    /// <summary>How far a camera kicks (a steal: OrbitalCamera.Kick): not at all with reduced motion</summary>
    public static float Kick(float wanted)
    {
        return ReduceMotion ? 0f : wanted;
    }

    /// <summary>The speed lines' value to show: none with reduced motion</summary>
    public static float SpeedLines(float wanted)
    {
        return ReduceMotion ? NO_SPEED_LINES : wanted;
    }
}
