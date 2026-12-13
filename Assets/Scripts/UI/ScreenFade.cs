using DG.Tweening;
using UnityEngine;

/// <summary>
/// A menu screen fades in when it opens, instead of appearing in one frame: Options, Credits, player select and the title
/// screen coming back (MainMenu). Unscaled time, so it runs the same paused. Only the look: the screen takes input at once
/// </summary>
public static class ScreenFade
{
    /// <summary>How long a screen takes to fade in, in seconds</summary>
    public const float SECONDS = 0.22f;

    /// <summary>Fades a canvas in from clear (no canvas: nothing)</summary>
    public static void In(Canvas canvas)
    {
        if (canvas == null)
            return;
        CanvasGroup group = canvas.GetComponent<CanvasGroup>();
        if (group == null)
            group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.DOKill();
        group.alpha = 0f;
        group.DOFade(1f, SECONDS).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(canvas.gameObject);
    }
}
