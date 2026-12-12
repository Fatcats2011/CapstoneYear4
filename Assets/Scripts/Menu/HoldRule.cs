using UnityEngine;

/// <summary>
/// A button that must be held for a while before it acts (Dispatch's FIND PLAYERS: playtest, 2026-12-12). Press starts
/// the hold, Release drops it, Tick runs it and says once when it is done. Progress (0 to 1) is what the ring shows. Pure
/// logic: MenuInteractions feeds it the button and the time
/// </summary>
public class HoldRule
{
    /// <summary>How long FIND PLAYERS is held before it looks for players (seconds): every hold in the game is as long as
    /// a cutscene skip's (SkipHold.HOLD)</summary>
    public const float FIND_HOLD = SkipHold.HOLD;

    /// <summary>How long A (Space) is held in Dispatch before it readies or votes to start (seconds): SkipHold.HOLD too</summary>
    public const float READY_HOLD = SkipHold.HOLD;

    readonly float duration;
    float held;

    public HoldRule(float duration)
    {
        this.duration = Mathf.Max(0.01f, duration);
    }

    /// <summary>Whether the button is held and hasn't acted yet</summary>
    public bool Holding { get; private set; }

    /// <summary>How far through the hold it is, 0 to 1; 0 when not holding</summary>
    public float Progress { get { return Holding ? Mathf.Clamp01(held / duration) : 0f; } }

    /// <summary>The button went down: the hold starts again from nothing</summary>
    public void Press()
    {
        Holding = true;
        held = 0f;
    }

    /// <summary>The button came up (or the hold no longer applies): nothing happens</summary>
    public void Release()
    {
        Holding = false;
        held = 0f;
    }

    /// <summary>Runs the hold by seconds; true once, on the tick it is held long enough (then it stops holding)</summary>
    public bool Tick(float seconds)
    {
        if (!Holding)
            return false;
        held += Mathf.Max(0f, seconds);
        if (held < duration)
            return false;
        Release();
        return true;
    }
}
