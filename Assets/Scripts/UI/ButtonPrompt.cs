using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Button prompts built by code: a button's art, following the device in use (ButtonGlyph), and its word after it.
/// MATCH RULES (RulesPrompt) and Dispatch's FIND PLAYERS are built this way
/// </summary>
public static class ButtonPrompt
{
    /// <summary>The left shoulder's Xbox art (LB; L1 on PlayStation, F on a keyboard): Find</summary>
    public const string LEFT_SHOULDER = "MenUI_Buttons_5";

    /// <summary>One of the drawn prompts' buttons (ButtonArtSet.glyphs) by its Xbox sprite's name; none when missing</summary>
    public static ButtonArtSet.Glyph Art(string xbox)
    {
        ButtonArtSet set = ButtonArtSet.Results();
        if (set != null && set.glyphs != null)
        {
            foreach (ButtonArtSet.Glyph glyph in set.glyphs)
            {
                if (glyph.xbox != null && glyph.xbox.name == xbox)
                    return glyph;
            }
        }
        return default;
    }

    /// <summary>The button alone, size square under parent; null when the art is missing</summary>
    public static Image Button(Transform parent, ButtonArtSet.Glyph art, float size)
    {
        if (art.xbox == null)
            return null;

        Image button = new GameObject("Button", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        button.gameObject.layer = parent.gameObject.layer;
        button.transform.SetParent(parent, false);
        ((RectTransform)button.transform).sizeDelta = new Vector2(size, size);
        button.sprite = art.XboxArt;
        button.preserveAspect = true;
        button.raycastTarget = false;
        LayoutElement layout = button.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = size;
        layout.preferredWidth = size;
        ButtonGlyph glyph = button.gameObject.AddComponent<ButtonGlyph>();
        glyph.xbox = art.XboxArt;
        glyph.playStation = art.playStation;
        glyph.keyboard = art.keyboard;
        glyph.Show(LastDevice.Current);
        return button;
    }

    /// <summary>
    /// "[button] word" under parent, called name: the button height tall, the word (its "Label", empty for now) in font
    /// at size. Sized by its content, so a row lays it out
    /// </summary>
    public static GameObject Build(Transform parent, string name, ButtonArtSet.Glyph art, TMP_FontAsset font, float height, float size)
    {
        GameObject prompt = new GameObject(name, typeof(RectTransform));
        prompt.layer = parent.gameObject.layer;
        prompt.transform.SetParent(parent, false);
        ((RectTransform)prompt.transform).sizeDelta = new Vector2(0, height);
        HorizontalLayoutGroup line = prompt.AddComponent<HorizontalLayoutGroup>();
        line.spacing = 12;
        line.childAlignment = TextAnchor.MiddleCenter;
        line.childControlWidth = line.childControlHeight = true;
        line.childForceExpandWidth = line.childForceExpandHeight = false;
        ContentSizeFitter fit = prompt.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

        Button(prompt.transform, art, height);

        TextMeshProUGUI label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        label.gameObject.layer = prompt.layer;
        label.transform.SetParent(prompt.transform, false);
        if (font != null)
            label.font = font;
        label.fontSize = size;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Left;
        label.enableWordWrapping = false;
        label.raycastTarget = false;
        return prompt;
    }
}
