using UnityEngine;

/// <summary>
/// Where the two ghosts on the Options screen's car lift are at a moment (2026-12-13): the yellow one cranks a wrench
/// under the scooter (four turns, then a breather), the green one floats behind the right front leg, sways, ducks behind
/// it now and then and blinks. Art pixels of the 1920 x 1080 picture (Assets/Sprites/Options02.png), y down, degrees
/// counter-clockwise. OptionsLiftShow moves the layers (Assets/Sprites/OptionsLift) by it
/// </summary>
public static class OptionsLiftRules
{
    public const float ART_WIDTH = 1920f;
    public const float ART_HEIGHT = 1080f;

    /// <summary>The yellow ghost's hand on the wrench: the wrench turns about it</summary>
    public static readonly Vector2 WRENCH_PIVOT = new Vector2(786f, 445f);

    /// <summary>The green ghost's hand on the leg: it sways about it</summary>
    public static readonly Vector2 GREEN_PIVOT = new Vector2(1232f, 597f);

    /// <summary>The middle of the green ghost's eyes: a blink squashes them to it</summary>
    public static readonly Vector2 EYES_PIVOT = new Vector2(1300f, 668f);

    /// <summary>One wrench turn (seconds), how many before a breather, and the breather</summary>
    public const float CRANK_SECONDS = 0.62f;
    public const int CRANKS = 4;
    public const float PAUSE_SECONDS = 1.3f;

    /// <summary>How far the wrench turns (clockwise) and how far the yellow ghost heaves up with it (art pixels)</summary>
    public const float WRENCH_DEGREES = 8f;
    public const float HEAVE_PX = 3f;

    /// <summary>How far the yellow ghost rises while it rests between turns</summary>
    public const float BREATHE_PX = 1f;

    /// <summary>The green ghost's float (art pixels, seconds a bob) and sway (degrees its bottom tips left, seconds a sway)</summary>
    public const float GREEN_BOB_PX = 3f;
    public const float GREEN_BOB_SECONDS = 2.4f;
    public const float GREEN_LEAN_DEGREES = 2f;
    public const float GREEN_LEAN_SECONDS = 3.3f;

    /// <summary>The duck: every PEEK_SECONDS, from PEEK_AT, it slides PEEK_PX left behind the leg, waits, and peeks back out</summary>
    public const float PEEK_SECONDS = 5.2f;
    public const float PEEK_AT = 3f;
    public const float PEEK_IN = 0.35f;
    public const float PEEK_HOLD = 0.6f;
    public const float PEEK_OUT = 0.5f;
    public const float PEEK_PX = 14f;

    /// <summary>Blinks: when in each BLINK_SECONDS, how long one takes, how far the eyes close (0 open, 1 shut)</summary>
    public const float BLINK_SECONDS = 6f;
    public static readonly float[] BLINKS = { 1.2f, 4.4f, 4.65f };
    public const float BLINK_LENGTH = 0.14f;
    public const float BLINK_CLOSE = 0.9f;

    /// <summary>
    /// How far the green ghost's body is painted on behind the leg (art pixels, Green_Body.png): a sway or the peek's
    /// overshoot must never pull it out further than this, or a gap shows; past a pixel or two the painted-on part shows. The yellow ghost's body only ever rises
    /// (nothing is painted under the crossbars above its head)
    /// </summary>
    public const float GREEN_HIDDEN_PX = 24f;

    /// <summary>The lowest point of the green ghost that touches the leg, below its hand (art pixels): the sway moves it most</summary>
    public const float GREEN_LEG_REACH_PX = 265f;

    /// <summary>One moment of the show</summary>
    public struct Pose
    {
        public float wrenchDegrees;
        public float yellowUp;
        public float greenX;
        public float greenUp;
        public float greenDegrees;
        public float eyesOpen;
    }

    /// <summary>Everyone still, eyes open: reduce motion holds this</summary>
    public static Pose Rest
    {
        get { return new Pose { eyesOpen = 1f }; }
    }

    public static Pose At(float seconds)
    {
        Pose pose = Rest;
        float loop = CRANK_SECONDS * CRANKS + PAUSE_SECONDS;
        float u = Mod(seconds, loop);
        if (u < CRANK_SECONDS * CRANKS)
        {
            float p = Mod(u, CRANK_SECONDS) / CRANK_SECONDS;
            float f = p < 0.6f ? Smooth(p / 0.6f) : 1f - Smooth((p - 0.6f) / 0.4f);
            pose.wrenchDegrees = -WRENCH_DEGREES * f;
            pose.yellowUp = HEAVE_PX * f;
        }
        else
        {
            float q = (u - CRANK_SECONDS * CRANKS) / PAUSE_SECONDS;
            pose.yellowUp = BREATHE_PX * (0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * q));
        }

        pose.greenUp = GREEN_BOB_PX * Mathf.Sin(2f * Mathf.PI * seconds / GREEN_BOB_SECONDS);
        // only ever tips its bottom left, in behind the leg: tipping right would pull the hidden side out
        pose.greenDegrees = -GREEN_LEAN_DEGREES * (0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * seconds / GREEN_LEAN_SECONDS));
        pose.greenX = PeekX(Mod(seconds, PEEK_SECONDS) - PEEK_AT);
        pose.eyesOpen = EyesOpen(Mod(seconds, BLINK_SECONDS));
        return pose;
    }

    /// <summary>How far right of its place the green ghost's body behind the leg can get (art pixels): the sway plus the peek's overshoot</summary>
    public static float MostRightPx(Pose pose)
    {
        return pose.greenX + GREEN_LEG_REACH_PX * Mathf.Sin(Mathf.Max(0f, pose.greenDegrees) * Mathf.Deg2Rad);
    }

    /// <summary>An art point as a pivot (0..1, y up)</summary>
    public static Vector2 Pivot(Vector2 artPx)
    {
        return new Vector2(artPx.x / ART_WIDTH, 1f - artPx.y / ART_HEIGHT);
    }

    static float PeekX(float s)
    {
        if (s < 0f)
            return 0f;
        if (s < PEEK_IN)
            return -PEEK_PX * Smooth(s / PEEK_IN);
        s -= PEEK_IN;
        if (s < PEEK_HOLD)
            return -PEEK_PX;
        s -= PEEK_HOLD;
        if (s < PEEK_OUT)
            return -PEEK_PX * (1f - OutBack(s / PEEK_OUT));
        return 0f;
    }

    static float EyesOpen(float b)
    {
        for (int i = 0; i < BLINKS.Length; i++)
        {
            float k = (b - BLINKS[i]) / BLINK_LENGTH;
            if (k >= 0f && k < 1f)
                return 1f - BLINK_CLOSE * (1f - Mathf.Abs(2f * k - 1f));
        }
        return 1f;
    }

    static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    static float OutBack(float x)
    {
        const float s = 1f;   // overshoots ~5%: under a pixel of the hidden side shows
        x = Mathf.Clamp01(x) - 1f;
        return 1f + (s + 1f) * x * x * x + s * x * x;
    }

    static float Mod(float a, float b)
    {
        float m = a % b;
        return m < 0f ? m + b : m;
    }
}
