using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Local player select on a screen that isn't 16:9: the four quarters are laid out for a 1920 x 1080 canvas, so on a wider
/// one (an ultrawide) or a taller one (a 16:10 laptop, 4:3) they stopped short of the screen's edges and the title screen
/// showed round them (playtests, 2026-12-12 and 2026-12-19). Each quarter's background and its things inside it spread out
/// with the canvas; the preview pictures keep their shape and sit in the middle of their quarter. 16:9 is left as authored
/// </summary>
public class LobbyWidth
{
    /// <summary>The size the lobby was laid out for</summary>
    public const float DESIGN_WIDTH = 1920f, DESIGN_HEIGHT = 1080f;

    readonly Dictionary<RectTransform, Rect> authored = new Dictionary<RectTransform, Rect>(); // each one's place and size
    Vector2 applied = Vector2.one;

    /// <summary>How much bigger than the design a canvas this size is, each way (never smaller)</summary>
    public static Vector2 Spread(Vector2 canvas)
    {
        return new Vector2(Mathf.Max(1f, canvas.x / DESIGN_WIDTH), Mathf.Max(1f, canvas.y / DESIGN_HEIGHT));
    }

    // What the spread does to a thing by its name: its place follows it (all), and its size too, each way it stretches
    // (backgrounds both, each divider along itself)
    static bool Moves(string name, out bool widens, out bool heightens)
    {
        bool background = name.StartsWith("Player ") && name.EndsWith(" Background");
        widens = background || name == "Dividor X";
        heightens = background || name == "Dividor Y";
        return widens || heightens
            || (name.StartsWith("Player ") && (name.EndsWith(" Cam") || name.EndsWith(" Icon") || name.EndsWith(" Icon Shadow")))
            || name.StartsWith("Press Any Button Text ");
    }

    /// <summary>
    /// Spreads the lobby under root to a canvas this size. Safe to call every frame: it only touches things when the spread
    /// changes (or a thing was met for the first time)
    /// </summary>
    public void Apply(Transform root, Vector2 canvas)
    {
        Vector2 spread = Spread(canvas);
        if (spread == applied && authored.Count > 0)
            return;
        applied = spread;

        foreach (RectTransform rect in root.GetComponentsInChildren<RectTransform>(true))
        {
            if (!Moves(rect.name, out bool widens, out bool heightens))
                continue;
            if (!authored.TryGetValue(rect, out Rect own))
            {
                own = new Rect(rect.anchoredPosition, rect.sizeDelta);
                authored[rect] = own;
            }

            bool divider = rect.name.StartsWith("Dividor"); // the middle's, both stay where they are
            rect.anchoredPosition = divider ? own.position : Vector2.Scale(own.position, spread);
            rect.sizeDelta = new Vector2(own.width * (widens ? spread.x : 1f), own.height * (heightens ? spread.y : 1f));
        }
    }
}
