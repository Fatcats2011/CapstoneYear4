using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A ring around a button prompt that fills while the button is held (Dispatch's FIND PLAYERS, CLOCK IN and VOTE START;
/// the cutscene and highlight reel skip). The button
/// swells and trembles more as it fills; let go early and the ring drains back; held to the end, the ring flashes out and
/// the button pops (Pop). Built on the button by Attach, drawn from a ring texture made in code
/// </summary>
public class HoldRing : MonoBehaviour
{
    /// <summary>
    /// The ring's size next to its button's: on the button's rim, so that with SWELL it stays inside the prompt rows' gap.
    /// Round the outside (1.35) it covered the words beside it (playtest, 2026-12-16)
    /// </summary>
    public const float RING_SIZE = 1.1f;

    /// <summary>How much bigger the button is when the ring is full</summary>
    public const float SWELL = 0.08f;

    /// <summary>How far the button trembles either way when the ring is full (degrees)</summary>
    public const float SHAKE = 5f;

    /// <summary>How fast a let-go ring drains (fills a second)</summary>
    public const float DRAIN = 4f;

    static readonly Color Empty = Color.white, Full = new Color(1f, 0.82f, 0.2f);
    static Sprite ringSprite;

    Image track, fill;
    float shown; // the fill as drawn: follows a rise at once, drains a fall

    /// <summary>The fill as drawn, 0 to 1</summary>
    internal float Shown { get { return shown; } }

    /// <summary>The ring on button (made the first time)</summary>
    public static HoldRing Attach(RectTransform button)
    {
        if (button == null)
            return null;
        HoldRing ring = button.GetComponent<HoldRing>();
        if (ring == null)
            ring = button.gameObject.AddComponent<HoldRing>();
        ring.Build();
        return ring;
    }

    void Build()
    {
        if (fill != null)
            return;
        track = Layer("Hold Track", new Color(0.1f, 0.02f, 0.18f, 0.55f), false);
        fill = Layer("Hold Ring", Empty, true);
        Show(0f);
    }

    Image Layer(string name, Color colour, bool filled)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement)).GetComponent<Image>();
        image.gameObject.layer = gameObject.layer;
        image.transform.SetParent(transform, false);
        image.GetComponent<LayoutElement>().ignoreLayout = true;
        RectTransform rect = image.rectTransform;
        // It stretches with its button: round on a round button, wide on a wide one (SPACE, LB), whose letters a circle crossed
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        float high = Mathf.Max(((RectTransform)transform).rect.height, ((RectTransform)transform).sizeDelta.y, 1f);
        rect.sizeDelta = Vector2.one * (high * (RING_SIZE - 1f));
        image.sprite = Ring();
        image.color = colour;
        image.raycastTarget = false;
        if (filled)
        {
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Top;
            image.fillClockwise = true;
        }
        image.enabled = false;
        return image;
    }

    /// <summary>
    /// Draws the hold at progress (0 to 1), this frame: the ring fills (white to gold), the button swells and trembles.
    /// A fall drains at DRAIN a second rather than vanishing
    /// </summary>
    public void Show(float progress, float seconds = 0f)
    {
        progress = Mathf.Clamp01(progress);
        shown = progress >= shown ? progress : Mathf.Max(progress, shown - DRAIN * seconds);
        if (fill == null || (DOTween.IsTweening(fill) && shown <= 0.001f))
            return; // Pop's flash plays out
        if (DOTween.IsTweening(fill))
        {
            // Held again during the flash: the flash stops
            fill.DOKill();
            fill.rectTransform.DOKill();
            fill.rectTransform.localScale = Vector3.one;
        }

        bool on = shown > 0.001f;
        track.enabled = fill.enabled = on;
        fill.fillAmount = shown;
        Color colour = Color.Lerp(Empty, Full, shown);
        colour.a = 1f;
        fill.color = colour;
        if (!DOTween.IsTweening(transform))
        {
            transform.localScale = Vector3.one * (1f + SWELL * shown);
            float shake = on && progress > 0f ? Mathf.Sin(Time.unscaledTime * 45f) * SHAKE * shown : 0f;
            transform.localRotation = Quaternion.Euler(0f, 0f, shake);
        }
    }

    /// <summary>The hold was done: the ring flashes out and the button pops</summary>
    public void Pop()
    {
        shown = 0f;
        if (fill == null)
            return;
        track.enabled = false;
        transform.DOKill(true);
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;
        transform.DOPunchScale(Vector3.one * 0.15f, 0.3f, 6, 0.6f).SetUpdate(true);

        Image flash = fill;
        flash.enabled = true;
        flash.fillAmount = 1f;
        flash.color = Full;
        flash.rectTransform.DOKill(true);
        flash.DOKill(true);
        flash.rectTransform.localScale = Vector3.one;
        flash.rectTransform.DOScale(1.15f, 0.3f).SetUpdate(true);
        flash.DOFade(0f, 0.3f).SetUpdate(true).OnComplete(() =>
        {
            if (flash == null)
                return;
            flash.rectTransform.localScale = Vector3.one;
            flash.enabled = shown > 0.001f;
        });
    }

    void OnDisable()
    {
        transform.DOKill(true);
        shown = 0f;
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
        if (fill != null)
        {
            fill.DOKill(true);
            fill.rectTransform.DOKill(true);
            fill.rectTransform.localScale = Vector3.one;
            track.enabled = fill.enabled = false;
        }
    }

    /// <summary>A white ring, soft-edged, made once</summary>
    internal static Sprite Ring()
    {
        if (ringSprite != null)
            return ringSprite;
        const int SIZE = 128;
        const float OUTER = 62f, INNER = 52f;
        Texture2D texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Hold Ring" };
        Color32[] pixels = new Color32[SIZE * SIZE];
        Vector2 middle = new Vector2((SIZE - 1) * 0.5f, (SIZE - 1) * 0.5f);
        for (int y = 0; y < SIZE; y++)
        {
            for (int x = 0; x < SIZE; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), middle);
                float a = Mathf.Clamp01(OUTER - d) * Mathf.Clamp01(d - INNER);
                pixels[y * SIZE + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        ringSprite = Sprite.Create(texture, new Rect(0, 0, SIZE, SIZE), new Vector2(0.5f, 0.5f), 100f);
        ringSprite.name = "Hold Ring";
        return ringSprite;
    }
}
