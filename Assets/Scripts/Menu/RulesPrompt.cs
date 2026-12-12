using TMPro;
using UnityEngine;

/// <summary>
/// The bottom prompt that says Start (M on a keyboard) opens MATCH RULES: in Dispatch's prompt row for the online host,
/// and along the bottom of player select offline. Its button follows the device in use (ButtonGlyph)
/// </summary>
public static class RulesPrompt
{
    /// <summary>The prompt's name in its row</summary>
    public const string NAME = "Match Rules Prompt";

    /// <summary>
    /// Builds "[Start] MATCH RULES" under parent: the button height tall, the word in font at size
    /// </summary>
    public static GameObject Build(Transform parent, TMP_FontAsset font, float height, float size)
    {
        ButtonArtSet art = ButtonArtSet.Results();
        ButtonArtSet.Glyph start = art == null ? default : new ButtonArtSet.Glyph
        {
            xbox = art.startXbox, playStation = art.startPlayStation, keyboard = art.startKeyboard,
        };
        GameObject prompt = ButtonPrompt.Build(parent, NAME, start, font, height, size);
        LocalizedText.On(prompt.GetComponentInChildren<TMP_Text>(true), "rules.title");
        return prompt;
    }
}
