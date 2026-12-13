using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Local player select on an ultrawide screen: the four quarters are laid out for a canvas 1920 wide, so on a canvas wider
/// than that (WideScreens fits it to the height) they stopped short of the screen's edges (playtest, 2026-12-12). Each
/// quarter's background and its things inside it spread out with the canvas's width; the preview pictures keep their shape
/// and sit in the middle of their quarter. Narrower or 16:9 canvases are left as authored
/// </summary>
public class LobbyWidth
{
    /// <summary>The width the lobby was laid out for</summary>
    public const float DESIGN_WIDTH = 1920f;

    readonly Dictionary<RectTransform, Vector2> authored = new Dictionary<RectTransform, Vector2>(); // each one's x and width
    float applied = 1f;

    /// <summary>How much wider than the design a canvas this wide is (never narrower)</summary>
    public static float Spread(float canvasWidth)
    {
        return canvasWidth <= DESIGN_WIDTH ? 1f : canvasWidth / DESIGN_WIDTH;
    }

    // What the spread does to a thing by its name: its x follows it (all), and its width too (backgrounds, the divider)
    static bool Moves(string name, out bool widens)
    {
        widens = false;
        if (name.StartsWith("Player ") && (name.EndsWith(" Background")))
        {
            widens = true;
            return true;
        }
        if (name == "Dividor X")
        {
            widens = true;
            return true;
        }
        return (name.StartsWith("Player ") && (name.EndsWith(" Cam") || name.EndsWith(" Icon") || name.EndsWith(" Icon Shadow")))
            || name.StartsWith("Press Any Button Text ");
    }

    /// <summary>
    /// Spreads the lobby under root to a canvas this wide. Safe to call every frame: it only touches things when the spread
    /// changes (or a thing was met for the first time)
    /// </summary>
    public void Apply(Transform root, float canvasWidth)
    {
        float spread = Spread(canvasWidth);
        if (Mathf.Approximately(spread, applied) && authored.Count > 0)
            return;
        applied = spread;

        foreach (RectTransform rect in root.GetComponentsInChildren<RectTransform>(true))
        {
            if (!Moves(rect.name, out bool widens))
                continue;
            if (!authored.TryGetValue(rect, out Vector2 own))
            {
                own = new Vector2(rect.anchoredPosition.x, rect.sizeDelta.x);
                authored[rect] = own;
            }

            Vector2 at = rect.anchoredPosition;
            at.x = widens && rect.name == "Dividor X" ? own.x : own.x * spread;
            rect.anchoredPosition = at;
            if (widens)
            {
                Vector2 size = rect.sizeDelta;
                size.x = own.y * spread;
                rect.sizeDelta = size;
            }
        }
    }
}
