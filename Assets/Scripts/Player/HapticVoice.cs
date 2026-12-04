using System.Collections.Generic;

/// <summary>
/// One pad's shaking, without the pad: the pulse playing (a pattern, from a time, scaled), the held rumble under it, and
/// when each kind last started. A stronger pulse cuts in over a weaker one; a weaker one never cuts a stronger one short
/// and is dropped; a kind started again too soon is dropped (HapticRules). Haptics keeps one per pad and asks it for the
/// motors each frame; tests drive it with their own times
/// </summary>
public class HapticVoice
{
    HapticPattern playing;
    HapticKind playingKind;
    float startedAt;
    float scale = 1f;
    float holdLow, holdHigh;
    readonly Dictionary<HapticKind, float> lastStart = new Dictionary<HapticKind, float>();

    /// <summary>The kind playing (None when no pulse is): read after Motors for what is still playing</summary>
    public HapticKind Playing { get { return playing != null ? playingKind : HapticKind.None; } }

    /// <summary>Whether a rumble is held (a drift)</summary>
    public bool Holding { get { return holdLow > 0f || holdHigh > 0f; } }

    /// <summary>Whether nothing plays or is held</summary>
    public bool Idle { get { return playing == null && !Holding; } }

    /// <summary>Starts a kind's pattern at a time, scaled (0 to 1). False when it doesn't start: none, a stronger one playing, or too soon</summary>
    public bool Play(HapticKind kind, float now, float patternScale = 1f)
    {
        HapticPattern pattern = HapticRules.Pattern(kind);
        if (pattern == null || patternScale <= 0f)
            return false;

        Expire(now);
        if (!HapticRules.CutsIn(pattern.Priority, playing != null, playing != null ? playing.Priority : 0))
            return false;
        if (HapticRules.Throttled(lastStart.TryGetValue(kind, out float last) ? last : -1f, now, pattern.MinGap))
            return false;

        playing = pattern;
        playingKind = kind;
        startedAt = now;
        scale = patternScale;
        lastStart[kind] = now;
        return true;
    }

    /// <summary>Holds a rumble under any pulse until EndHold (a drift: HapticRules.DriftHold)</summary>
    public void Hold(float low, float high)
    {
        holdLow = low;
        holdHigh = high;
    }

    /// <summary>Lets the held rumble go</summary>
    public void EndHold()
    {
        holdLow = holdHigh = 0f;
    }

    /// <summary>Stops everything: the pulse and the held rumble. Throttle times are kept</summary>
    public void Stop()
    {
        playing = null;
        playingKind = HapticKind.None;
        EndHold();
    }

    /// <summary>The motors now (before the Rumble setting's strength): the pulse over the held rumble</summary>
    public void Motors(float now, out float low, out float high)
    {
        float pulseLow = 0f, pulseHigh = 0f;
        if (playing != null && !HapticRules.Sample(playing, now - startedAt, scale, out pulseLow, out pulseHigh))
            playing = null;

        low = HapticRules.Mix(pulseLow, holdLow);
        high = HapticRules.Mix(pulseHigh, holdHigh);
    }

    // A pulse that has run its course no longer blocks a weaker one
    void Expire(float now)
    {
        if (playing != null && now - startedAt >= playing.Duration)
            playing = null;
    }
}
