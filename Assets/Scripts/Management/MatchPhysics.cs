using UnityEngine;

/// <summary>
/// The Speed, Gravity and Bounce mutators (MATCH RULES) on this machine: BallDriving scales every scooter's force by
/// SpeedScale, gravity is the project's -13 times the rules' scale (half, or 1.6 times), and WallBounce reads Bounce. Applied as the match begins (OrderManager.InitGame; an
/// online client: OnlineGame, from the host's rules) and reset on the way to the menus, on a rematch and on quitting
/// (in the editor a changed Physics.gravity would otherwise stay in the project settings)
/// </summary>
public static class MatchPhysics
{
    /// <summary>ProjectSettings/DynamicsManager.asset's gravity</summary>
    public const float BASE_GRAVITY = -13f;

    public static float SpeedScale { get; private set; } = 1f;

    /// <summary>How hard players bounce off walls and hard objects in this match (WallBounce)</summary>
    public static BounceLevel Bounce { get; private set; } = BounceLevel.Normal;

    /// <summary>
    /// How much faster scooters turn at this Speed: turning by the same degrees a second at double the speed makes a circle
    /// twice as wide, so it scales with the speed, a little less than in step (playtest, 2026-11-25: high speeds steered badly)
    /// </summary>
    public static float TurnScale => TurnScaleFor(SpeedScale);

    internal const float TURN_EXPONENT = 0.75f;

    public static float TurnScaleFor(float speedScale)
    {
        return Mathf.Pow(Mathf.Max(speedScale, 0.01f), TURN_EXPONENT);
    }

    public static void Apply(HouseRules rules)
    {
        SpeedScale = rules.SpeedScale;
        Bounce = rules.Bounce;
        Physics.gravity = new Vector3(0f, BASE_GRAVITY * rules.GravityScale, 0f);
    }

    public static void Reset()
    {
        SpeedScale = 1f;
        Bounce = BounceLevel.Normal;
        Physics.gravity = new Vector3(0f, BASE_GRAVITY, 0f);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ResetOnQuit()
    {
        Application.quitting -= Reset;
        Application.quitting += Reset;
    }
}
