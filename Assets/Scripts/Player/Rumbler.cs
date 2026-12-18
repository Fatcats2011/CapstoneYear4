using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A player's pad shaking: the moments of their match (HapticKind) and the drift's held rumble, played on their pad by
/// Haptics. Only a player on this machine with a pad feels anything: never a CPU driver, another machine's player, a
/// keyboard player or a seat with no pad (HapticRules.Feels); and only in a match, not paused (HapticRules.MatchLive).
/// Options → Accessibility → Rumble sets how hard (Comfort.Level). BallDriving gives it the pad
/// </summary>
public class Rumbler : MonoBehaviour
{
    Gamepad pad;

    /// <summary>This player's pad (null: keyboard, a CPU driver, nobody's here)</summary>
    // A drift's held rumble ends on the pad being left (a hand-over to the keyboard or another pad mid-drift): nothing
    // else ended it there, and it buzzed on until a pause
    public Gamepad Pad
    {
        get { return pad; }
        set
        {
            if (pad != null && pad != value)
                Haptics.EndHold(pad);
            pad = value;
        }
    }

    /// <summary>Whether this player's pad shakes on this machine</summary>
    internal bool Feels
    {
        get { return HapticRules.Feels(pad != null && pad.added, GetComponent<BotDriver>() != null, RemoteAvatar.IsRemote(this)); }
    }

    // In a match, not paused
    static bool Live
    {
        get
        {
            GameManager game = GameManager.Instance;
            return game != null && HapticRules.MatchLive(game.MainState, PlayerInstantiate.Instance != null && PlayerInstantiate.Instance.IsPaused);
        }
    }

    /// <summary>Plays a moment on this player's pad, scaled (0 to 1). False when it doesn't</summary>
    public bool Play(HapticKind kind, float scale = 1f)
    {
        if (!Live || !Feels)
            return false;
        return Haptics.Play(pad, kind, scale);
    }

    /// <summary>Holds a low rumble under this player's pulses (a drift: HapticRules.DriftHold) until EndHold</summary>
    public void Hold(float low, float high)
    {
        if (!Live || !Feels)
            return;
        Haptics.Hold(pad, low, high);
    }

    /// <summary>Lets the held rumble go</summary>
    public void EndHold()
    {
        Haptics.EndHold(pad);
    }
}
