using UnityEngine;

/// <summary>When the loading screen may close: the local ready prompt's earliest moment, and the online match's minimum time on screen</summary>
public static class LoadingTiming
{
    public const float LOCAL_PROMPT_SECONDS = 2f, ONLINE_MIN_SECONDS = 8f;

    /// <summary>Local: seconds still to wait before the ready prompt may show (0: now)</summary>
    public static float PromptWait(float secondsSinceCovered)
    {
        return Mathf.Max(0f, LOCAL_PROMPT_SECONDS - secondsSinceCovered);
    }

    /// <summary>Online host: whether the match may show. The minimum is counted from the cover, never added on top of a slow load</summary>
    public static bool MayShow(bool everyoneLoaded, float secondsSinceCovered, bool rematch)
    {
        return everyoneLoaded && (rematch || secondsSinceCovered >= ONLINE_MIN_SECONDS);
    }

    /// <summary>1 -> 0 as the online minimum runs down, for the countdown bar (0 on a rematch)</summary>
    public static float BarLeft(float secondsSinceCovered, bool rematch)
    {
        if (rematch)
            return 0f;
        return Mathf.Clamp01(1f - secondsSinceCovered / ONLINE_MIN_SECONDS);
    }
}
