using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;

/// <summary>
/// One rule for every localized line on the loading screens (docs/superpowers/specs/2026-12-19-loading-screens-design.md,
/// "Languages and readability"): wrap to two lines first, then shrink, never below the line's floor, with line spacing that
/// clears the marks drawn above capitals (AccentOverlay: Ő, Ř, Ş...). A line that still does not fit in a language is
/// reworded in that language, never cut: LoadingTextFitTests puts every line in every language into its box at 100% and 150%.
/// Player names are not lines: they keep their own shrink-then-"…" rule (LoadingLeaderboardRules.Fit)
/// </summary>
public static class LoadingTextFit
{
    /// <summary>The smallest sizes at 1080p (tuned by eye): a rule tile's line, a tip, a label on the controls picture or the strip, the win line, a badge, a mode's name</summary>
    public const float TILE_FLOOR = 22f, TIP_FLOOR = 20f, LABEL_FLOOR = 22f, WIN_FLOOR = 26f, BADGE_FLOOR = 18f, TITLE_FLOOR = 60f;

    /// <summary>The most lines a line may take</summary>
    public const int MAX_LINES = 2;

    /// <summary>
    /// Extra line spacing (TextMesh Pro's: hundredths of the font size) so the second line's drawn marks stay clear of the
    /// first line's letters: Bangers' marks rise 1.2 sizes above their baseline and its lines are 1.06 sizes apart, so 20
    /// leaves about 0.06. AccentedCapitals_ClearTheLineAbove measures it
    /// </summary>
    public const float LINE_SPACING = 20f;

    const float TOLERANCE = 0.5f;

    // The floor each text was set up with (the test reads it back: the scaled size range no longer says)
    static readonly ConditionalWeakTable<TMP_Text, Floor> floors = new ConditionalWeakTable<TMP_Text, Floor>();

    sealed class Floor
    {
        public float Value;
    }

    /// <summary>Sets a text up to wrap to two lines first, then shrink no lower than `floor`, with line spacing that clears marks above capitals</summary>
    public static void Apply(TMP_Text text, float size, float floor)
    {
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Overflow;
        text.enableAutoSizing = true;
        text.fontSizeMin = floor;
        text.fontSizeMax = size;
        text.fontSize = size;
        text.lineSpacing = LINE_SPACING;
        floors.GetOrCreateValue(text).Value = floor;
    }

    /// <summary>The floor a text was set up with by Apply, or 0 for a text that was not</summary>
    internal static float FloorOf(TMP_Text text)
    {
        return floors.TryGetValue(text, out Floor floor) ? floor.Value : 0f;
    }

    /// <summary>Whether the text, as laid out, shows every character in at most two lines at or above its floor, inside its box and with no word broken across lines</summary>
    public static bool Fits(TMP_Text text, float floor)
    {
        return Problem(text, floor) == null;
    }

    /// <summary>What stops the text fitting, as the test reports it, or null when it does</summary>
    internal static string Problem(TMP_Text text, float floor)
    {
        if (text == null)
            return "no text";
        if (string.IsNullOrEmpty(text.text))
            return null;
        text.ForceMeshUpdate();
        TMP_TextInfo info = text.textInfo;
        if (info.characterCount == 0 || info.lineCount == 0)
            return null;
        if (info.lineCount > MAX_LINES)
            return info.lineCount + " lines at size " + text.fontSize.ToString("0.#");
        float scaled = TextSize.Grown(floor, TextSize.Scale); // the floor at the text-size setting the page is drawn at
        if (text.fontSize < scaled - TOLERANCE)
            return "size " + text.fontSize.ToString("0.#") + " is under the floor " + scaled.ToString("0.#");

        Rect rect = text.rectTransform.rect;
        Vector4 margin = text.margin;
        float width = rect.width - margin.x - margin.z;
        float height = rect.height - margin.y - margin.w;
        float used = info.lineInfo[0].ascender - info.lineInfo[info.lineCount - 1].descender;
        if (used > height + TOLERANCE)
            return "needs " + used.ToString("0.#") + " high in a box " + height.ToString("0.#") + " high, at size " + text.fontSize.ToString("0.#");
        for (int i = 0; i < info.lineCount; i++)
            if (info.lineInfo[i].width > width + TOLERANCE)
                return "line " + (i + 1) + " is " + info.lineInfo[i].width.ToString("0.#") + " wide in a box " + width.ToString("0.#") + " wide";

        // A word too long for the box is broken across two lines by TextMesh Pro: that is cut text too
        // (after a hyphen is a place a line may end: "SĂ-L")
        for (int w = 0; w < info.wordCount; w++)
        {
            TMP_WordInfo word = info.wordInfo[w];
            if (word.characterCount == 0)
                continue;
            for (int c = word.firstCharacterIndex + 1; c <= word.lastCharacterIndex; c++)
                if (info.characterInfo[c].lineNumber != info.characterInfo[c - 1].lineNumber && info.characterInfo[c - 1].character != '-')
                    return "the word \"" + word.GetWord() + "\" is broken across lines at size " + text.fontSize.ToString("0.#");
        }

        return null;
    }
}
