using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The numbers behind the "Keep these settings?" prompt that follows a Fullscreen or Resolution change (playtest,
/// 2026-12-12: spamming the rows could break the window)
/// </summary>
public static class DisplayKeepRules
{
    /// <summary>Seconds the player has to keep the new screen settings before they go back</summary>
    public const float SECONDS = 10f;

    /// <summary>Seconds after a change (or the prompt opening) in which another press is ignored: the screen is still settling</summary>
    public const float SETTLE = 0.5f;

    /// <summary>Whether enough time has passed since a change for another press to count</summary>
    public static bool Settled(float now, float since)
    {
        return now - since >= SETTLE;
    }

    /// <summary>The countdown as shown: whole seconds left, counting down to 1</summary>
    public static int SecondsShown(float remaining)
    {
        return Mathf.Max(0, Mathf.CeilToInt(remaining));
    }
}

/// <summary>
/// "Keep these settings? 10" with KEEP and REVERT, built by code over the Options screen after a screen change is
/// applied. Left and right (or up and down) pick, A confirms, B reverts; at 0 it reverts by itself. It starts on REVERT, so
/// a press at a broken screen never keeps it. OptionsMenu opens it and does what Kept and Reverted say
/// </summary>
public class DisplayKeepPrompt : MonoBehaviour
{
    public const int KEEP = 0;
    public const int REVERT = 1;

    const float PANEL_WIDTH = 900f;
    const float PANEL_HEIGHT = 280f;
    const float TITLE_SIZE = 48f;
    const float BUTTON_SIZE = 52f;
    const float BUTTON_X = 200f;
    const float BUTTON_WIDTH = 300f;
    const float UNPICKED_ALPHA = 0.5f;

    TMP_Text title;
    TMP_Text keepText;
    TMP_Text revertText;
    float openedAt;
    int shownSeconds = -1;
    int shownChoice = -1;

    public event Action Kept;
    public event Action Reverted;

    public bool IsOpen { get; private set; }

    /// <summary>The button on show (KEEP or REVERT)</summary>
    public int Choice { get; private set; } = REVERT;

    public float Remaining { get; private set; }

    public string TitleText => title.text;

    /// <summary>The button's area, for the mouse</summary>
    public RectTransform KeepRect => keepText.rectTransform;
    public RectTransform RevertRect => revertText.rectTransform;

    /// <summary>Builds the prompt, shut, in the middle of the screen (the Options canvas)</summary>
    public static DisplayKeepPrompt Create(RectTransform screen, TMP_Text style)
    {
        GameObject holder = new GameObject("Keep Settings Prompt", typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)holder.transform;
        rect.SetParent(screen, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(PANEL_WIDTH, PANEL_HEIGHT);
        Image panel = holder.GetComponent<Image>();
        panel.color = new Color(0f, 0f, 0f, 0.92f);
        panel.raycastTarget = false;

        DisplayKeepPrompt prompt = holder.AddComponent<DisplayKeepPrompt>();
        Vector2 middle = new Vector2(0.5f, 0.5f);
        prompt.title = ResolutionRow.Text(rect, "Title", style, TITLE_SIZE, TextAlignmentOptions.Center, middle, new Vector2(0f, 55f), PANEL_WIDTH - 40f);
        prompt.keepText = ResolutionRow.Text(rect, "Keep", style, BUTTON_SIZE, TextAlignmentOptions.Center, middle, new Vector2(-BUTTON_X, -55f), BUTTON_WIDTH);
        prompt.revertText = ResolutionRow.Text(rect, "Revert", style, BUTTON_SIZE, TextAlignmentOptions.Center, middle, new Vector2(BUTTON_X, -55f), BUTTON_WIDTH);
        holder.SetActive(false);
        return prompt;
    }

    /// <summary>Shows the prompt, counting down from this many seconds, on REVERT</summary>
    public void Open(float seconds = DisplayKeepRules.SECONDS)
    {
        IsOpen = true;
        Remaining = seconds;
        Choice = REVERT;
        openedAt = Time.unscaledTime;
        shownSeconds = -1;
        shownChoice = -1;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Show();
    }

    /// <summary>The other button (left, right, up or down)</summary>
    public void Move()
    {
        if (IsOpen)
            Pick(Choice == KEEP ? REVERT : KEEP);
    }

    /// <summary>A button, by the pad or the mouse</summary>
    public void Pick(int choice)
    {
        if (!IsOpen || (choice != KEEP && choice != REVERT))
            return;
        Choice = choice;
        Show();
    }

    /// <summary>A: does what the button on show says. Ignored for a moment after the prompt opens (an A pressed twice)</summary>
    public void Confirm()
    {
        if (!IsOpen || !DisplayKeepRules.Settled(Time.unscaledTime, openedAt))
            return;
        if (Choice == KEEP)
            Finish(Kept);
        else
            Finish(Reverted);
    }

    /// <summary>B: reverts</summary>
    public void Cancel()
    {
        if (IsOpen)
            Finish(Reverted);
    }

    /// <summary>Time passing (Update's; tests drive it): at 0 the old settings come back</summary>
    internal void Tick(float seconds)
    {
        if (!IsOpen)
            return;
        Remaining -= seconds;
        if (Remaining <= 0f)
        {
            Remaining = 0f;
            Finish(Reverted);
            return;
        }
        Show();
    }

    void Update()
    {
        Tick(Time.unscaledDeltaTime);
    }

    void Finish(Action result)
    {
        IsOpen = false;
        gameObject.SetActive(false);
        result?.Invoke();
    }

    void Show()
    {
        int seconds = DisplayKeepRules.SecondsShown(Remaining);
        if (seconds == shownSeconds && Choice == shownChoice)
            return; // the same words: no need to rebuild the text every frame
        shownSeconds = seconds;
        shownChoice = Choice;
        title.text = Loc.Get("options.keep.title", seconds);
        Button(keepText, "options.keep.keep", Choice == KEEP);
        Button(revertText, "options.keep.revert", Choice == REVERT);
    }

    static void Button(TMP_Text text, string key, bool picked)
    {
        text.text = picked ? "> " + Loc.Get(key) + " <" : Loc.Get(key);
        Color colour = text.color;
        colour.a = picked ? 1f : UNPICKED_ALPHA;
        text.color = colour;
    }
}
