using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The loading screen's modifier badges (top right): an icon and the words of each thing that differs from normal
/// (HouseRules.Modifiers, already in words), right-aligned in rows that wrap. Badges are pooled: a new page reuses them
/// </summary>
public sealed class LoadingBadges
{
    const int A_ROW = 3;
    const float TEXT_SIZE = 32f, ICON_SIZE = 34f;
    // A badge's words wrap inside this width (three badges make a row of the badges' area) and take a second line's height only when they need it
    const float TEXT_WIDTH = 170f, ONE_LINE = 40f, TWO_LINES = 64f;

    // A badge's icon by the key its words come from
    static readonly (string key, string icon)[] ICONS =
    {
        ("rules.length.short", "clock"), ("rules.length.long", "clock"), ("rules.nosteals", "nosteals"),
        ("rules.nogolden", "nogolden"), ("rules.nobots", "bots"), ("rules.summary.hardbots", "bots"),
        ("rules.summary.speed", "speed"), ("rules.lowgravity", "gravity"), ("rules.highgravity", "gravity"),
        ("rules.summary.lowbounce", "bounce"), ("rules.summary.highbounce", "bounce"), ("rules.summary.waves", "waves"),
        ("rules.summary.round", "clock"),
    };

    readonly RectTransform area;
    readonly Color back;
    readonly Func<string, Sprite> icon;
    readonly List<GameObject> rows = new List<GameObject>();
    readonly List<TMP_Text> texts = new List<TMP_Text>();
    readonly List<Image> icons = new List<Image>();

    /// <summary>The badges' area under a parent, its top right corner at a place from the parent's</summary>
    public LoadingBadges(RectTransform parent, Vector2 topRight, Vector2 size, Color back, Func<string, Sprite> icon)
    {
        this.back = back;
        this.icon = icon;
        area = new GameObject("Badges", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(parent, false);
        area.anchorMin = area.anchorMax = area.pivot = Vector2.one;
        area.anchoredPosition = topRight;
        area.sizeDelta = size;
        Group(area.gameObject.AddComponent<VerticalLayoutGroup>(), 8f, TextAnchor.UpperRight);
    }

    /// <summary>Every badge's words, shown or not</summary>
    public IReadOnlyList<TMP_Text> Texts => texts;

    /// <summary>The boxes of the badges showing, as they sit on the page</summary>
    internal IEnumerable<RectTransform> Boxes
    {
        get
        {
            foreach (TMP_Text text in texts)
                if (text.transform.parent.gameObject.activeSelf)
                    yield return (RectTransform)text.transform.parent;
        }
    }

    public void Show(List<string> words)
    {
        int count = words != null ? words.Count : 0;
        for (int i = texts.Count; i < count; i++)
            NewBadge();
        for (int i = 0; i < texts.Count; i++)
        {
            bool showing = i < count;
            texts[i].transform.parent.gameObject.SetActive(showing);
            if (!showing)
                continue;
            texts[i].text = words[i];
            SizeText(texts[i], words[i]);
            icons[i].sprite = icon(IconOf(words[i]));
            icons[i].gameObject.SetActive(icons[i].sprite != null);
        }
        for (int row = 0; row < rows.Count; row++)
            rows[row].SetActive(row * A_ROW < count);
    }

    void NewBadge()
    {
        if (texts.Count % A_ROW == 0)
        {
            GameObject row = new GameObject("Row", typeof(RectTransform));
            row.transform.SetParent(area, false);
            HorizontalLayoutGroup line = row.AddComponent<HorizontalLayoutGroup>();
            Group(line, 10f, TextAnchor.MiddleRight);
            line.childForceExpandHeight = true; // a row's badges stand as tall as its tallest (one with two lines of words)
            row.AddComponent<LayoutElement>().flexibleHeight = 0f; // and the row itself no taller than that
            rows.Add(row);
        }

        Image badge = new GameObject("Badge", typeof(RectTransform)).AddComponent<Image>();
        badge.rectTransform.SetParent(rows[rows.Count - 1].transform, false);
        badge.sprite = GameCard.Rounded();
        badge.type = Image.Type.Sliced;
        badge.pixelsPerUnitMultiplier = 2f;
        badge.color = back;
        badge.raycastTarget = false;
        HorizontalLayoutGroup pad = badge.gameObject.AddComponent<HorizontalLayoutGroup>();
        pad.padding = new RectOffset(12, 16, 4, 4);
        Group(pad, 8f, TextAnchor.MiddleLeft);

        Image picture = new GameObject("Icon", typeof(RectTransform)).AddComponent<Image>();
        picture.rectTransform.SetParent(badge.rectTransform, false);
        picture.color = GameCard.GOLD;
        picture.preserveAspect = true;
        picture.raycastTarget = false;
        LayoutElement size = picture.gameObject.AddComponent<LayoutElement>();
        size.preferredWidth = size.preferredHeight = ICON_SIZE;
        icons.Add(picture);
        TMP_Text text = GameCard.Words(badge.rectTransform, "Words", TEXT_SIZE, GameCard.GOLD);
        LoadingTextFit.Apply(text, TEXT_SIZE, LoadingTextFit.BADGE_FLOOR);
        text.gameObject.AddComponent<LayoutElement>();
        texts.Add(text);
    }

    // The badge's words take their own width up to TEXT_WIDTH (measured at the size the text-size setting draws them), then wrap
    static void SizeText(TMP_Text text, string words)
    {
        float drawn = TextSize.Grown(TEXT_SIZE, TextSize.Scale);
        float natural = text.GetPreferredValues(words, float.PositiveInfinity, float.PositiveInfinity).x * drawn / Mathf.Max(1f, text.fontSizeMax);
        bool wraps = natural > TEXT_WIDTH;
        LayoutElement element = text.GetComponent<LayoutElement>();
        element.preferredWidth = wraps ? TEXT_WIDTH : Mathf.Ceil(natural) + 2f;
        element.preferredHeight = element.minHeight = wraps ? TWO_LINES : ONE_LINE; // a crowded page runs past the area rather than squeeze a badge's words
    }

    static void Group(HorizontalOrVerticalLayoutGroup group, float spacing, TextAnchor align)
    {
        group.spacing = spacing;
        group.childAlignment = align;
        group.childControlWidth = group.childControlHeight = true;
        group.childForceExpandWidth = group.childForceExpandHeight = false;
    }

    /// <summary>Which icon a badge's words take: the key they come from; a key with a number matches on the words around it</summary>
    internal static string IconOf(string words)
    {
        const string NUMBER = "\u0001";
        foreach ((string key, string icon) entry in ICONS)
        {
            string pattern = Loc.Get(entry.key, NUMBER);
            int at = pattern.IndexOf(NUMBER, StringComparison.Ordinal);
            if (at < 0 ? words == pattern
                : words.Length >= pattern.Length - 1 && words.StartsWith(pattern.Substring(0, at), StringComparison.Ordinal)
                  && words.EndsWith(pattern.Substring(at + 1), StringComparison.Ordinal))
                return entry.icon;
        }
        return null;
    }
}
