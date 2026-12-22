using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A seat's ghost portrait and player colour as one picture on a loading page: the ghost in a frame of the seat's colour,
/// or a plain swatch of it when there is no ghost to photograph (a seat with no scooter yet, EditMode). The player strip's
/// cards use it, and so does the golden round's leaderboard. It owns the portrait's render texture: Free gives it back
/// </summary>
internal sealed class SeatPortrait
{
    // A seat's swatch with no ghost to take it from: four colours apart in hue, not the player's own
    static readonly Color[] SWATCHES =
    {
        new Color(0.95f, 0.45f, 0.35f), new Color(0.35f, 0.65f, 0.95f), new Color(0.95f, 0.8f, 0.3f), new Color(0.6f, 0.45f, 0.9f),
    };

    /// <summary>Portraits taken and not yet freed (tests check that none are left)</summary>
    internal static int Live { get; private set; }

    /// <summary>Takes a seat's ghost picture under a holder; null when there is no ghost (tests set it to fake one)</summary>
    internal static Func<PlayerSlot, Transform, GhostPortrait> Take = (slot, holder) =>
        GhostPortrait.Of(HighlightReel.Avatar(slot), slot.Index, holder);

    readonly GhostPortrait portrait;
    readonly Image frame;
    readonly RawImage picture;
    readonly Image swatch;

    /// <summary>The seat's colour: its ghost's own, the swatch's when it has no ghost</summary>
    internal Color Colour { get; }

    /// <summary>Whether it is a plain swatch (no ghost picture)</summary>
    internal bool IsSwatch => portrait == null || freed || portrait.Texture == null;

    /// <summary>
    /// The picture of a seat's slot, size square under parent at a place from its top left. holder is where the ghost's
    /// copy stands (not under a canvas: a canvas's scale would shrink it)
    /// </summary>
    internal static SeatPortrait Of(PlayerSlot slot, RectTransform parent, Transform holder, Vector2 at, float size)
    {
        return new SeatPortrait(slot, parent, holder, at, size);
    }

    /// <summary>A seat's colour, as its ghost wears it (the swatch's when it has none)</summary>
    internal static Color ColourOf(PlayerSlot slot)
    {
        Transform avatar = HighlightReel.Avatar(slot);
        Transform ghost = avatar != null ? avatar.Find(ScooterLook.GHOST) : null;
        Renderer body = ghost != null ? ghost.GetComponent<Renderer>() : null;
        return body != null ? SpiritTears.ColourOf(body) : SWATCHES[((slot.Index % 4) + 4) % 4];
    }

    SeatPortrait(PlayerSlot slot, RectTransform parent, Transform holder, Vector2 at, float size)
    {
        Colour = ColourOf(slot);
        portrait = Take(slot, holder);
        if (portrait != null)
            Live++;

        frame = Rect<Image>(parent, "Portrait", at, size);
        frame.color = Colour;
        frame.raycastTarget = false;

        const float EDGE = 4f;
        Vector2 inner = new Vector2(size - 2f * EDGE, size - 2f * EDGE);
        swatch = Rect<Image>(frame.rectTransform, "Swatch", new Vector2(EDGE, -EDGE), inner.x);
        swatch.color = Colour;
        swatch.raycastTarget = false;
        picture = Rect<RawImage>(frame.rectTransform, "Ghost", new Vector2(EDGE, -EDGE), inner.x);
        picture.raycastTarget = false;
        Show();
    }

    /// <summary>Each frame it is shown: the ghost's camera stops once the picture is taken</summary>
    internal void Tick()
    {
        if (portrait != null && !freed)
            portrait.Tick();
        Show();
    }

    // The ghost's picture once it has one, else the swatch
    void Show()
    {
        bool ghost = !IsSwatch;
        picture.gameObject.SetActive(ghost);
        swatch.gameObject.SetActive(!ghost);
        if (ghost)
            picture.texture = portrait.Texture;
    }

    /// <summary>Gives the render texture back; the picture stays as a swatch</summary>
    internal void Free()
    {
        if (portrait == null || freed)
            return;
        freed = true;
        picture.texture = null;
        portrait.Destroy();
        Live--;
        Show();
    }

    bool freed;

    static T Rect<T>(RectTransform parent, string name, Vector2 at, float size) where T : Graphic
    {
        T graphic = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
        RectTransform rect = graphic.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = at;
        rect.sizeDelta = new Vector2(size, size);
        return graphic;
    }
}
