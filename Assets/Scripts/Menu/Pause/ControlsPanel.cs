using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;
using DG.Tweening;

/// <summary>
/// The Controls panel, built by code: "CONTROLS — KEYBOARD" or "— CONTROLLER" (the set of the device the player is using
/// when it opens), a row per control of that set with its key or button, and RESET TO DEFAULTS. It opens from Options'
/// CONTROLS page and from a player's own pause menu, and looks like the Options pages in both:
/// - Rows as Options' (big white comic-lettered name on the left, its key or button in the value column, the white arrow
///   cursor on the picked row). Over Options the rows sit where the page's did, on the purple screen, under its page
///   header and with its B RETURN prompt; in a pause menu a dimmed screen has them centred, with its own title and B RETURN.
/// - A button that has drawn art (A, B, X, Y, LB, RB; a few keys) shows it, in the player's own pad's style; any other
///   shows its name. The panel fades in as Options does.
/// - A on a row waits for the next press on that player's own device ("PRESS A KEY..."), from the next frame (the A that
///   chose the row doesn't count). A press that can't be bound (RebindRules) keeps it waiting; Back (B / circle,
///   Backspace) cancels. One in use swaps.
/// - A on Reset resets the set. Back closes the panel, and closing saves the seat's controls (bindings.cfg).
/// - While waiting, and the frame a press lands, the menu buttons do nothing (Space is the menus' A too).
/// See docs/superpowers/specs/2026-10-23-control-rebinding-design.md
/// </summary>
public class ControlsPanel : MonoBehaviour
{
    /// <summary>The last row's text (in the language spoken)</summary>
    public static string RESET => Loc.Get("controls.reset");
    const string BANGERS = "Fonts & Materials/Bangers SDF"; // in TextMesh Pro's Examples & Extras Resources

    // The Options rows' look (OptionRow): the label's left edge from the row's centre, the value's centre, the text sizes
    const float LABEL_LEFT = -160f;
    const float OPTIONS_VALUE_X = 665f;
    const float LABEL_SIZE = 64f;
    const float VALUE_SCALE = 40f / 64f;
    const float CURSOR_OFFSET = -118f; // the arrow's centre, from the label's left edge
    const float CURSOR_WIDTH = 60f;
    const float CURSOR_HEIGHT = 52f;
    const float DIMMED_TITLE = 0.6f;

    // In a pause menu: centred on a dimmed screen
    const float PAUSE_ROW_X = -380f;
    const float PAUSE_VALUE_X = 600f;
    const float PAUSE_TOP = 330f;
    const float PAUSE_SPAN = 660f;
    const float PAUSE_MAX_SPACING = 80f;
    const float PAUSE_TITLE_SIZE = 64f;
    const float PROMPT_HEIGHT = 64f;
    const float PROMPT_SIZE = 54f;

    static readonly Color WAITING = new Color(1f, 0.82f, 0.25f);
    static readonly Color BACKDROP = new Color(0.05f, 0.01f, 0.1f, 0.82f);

    // The drawn prompts' buttons (ButtonArtSet.glyphs, by their Xbox sprite) a pad's button or a key is shown as
    static readonly Dictionary<string, string> GLYPHS = new Dictionary<string, string>
    {
        { "<Gamepad>/buttonSouth", "MenUI_Buttons_7" }, { "<Gamepad>/buttonEast", "MenUI_Buttons_4" },
        { "<Gamepad>/buttonWest", "MenUI_Buttons_2" }, { "<Gamepad>/buttonNorth", "MenUI_Buttons_3" },
        { "<Gamepad>/leftShoulder", "MenUI_Buttons_5" }, { "<Gamepad>/rightShoulder", "MenUI_Buttons_6" },
        { "<Keyboard>/space", "MenUI_Buttons_7" }, { "<Keyboard>/q", "MenUI_Buttons_2" }, { "<Keyboard>/tab", "MenUI_Buttons_3" },
        { "<Keyboard>/f", "MenUI_Buttons_5" }, { "<Keyboard>/r", "MenUI_Buttons_6" },
    };

    // The game's hooks; tests swap them
    readonly RebindListener listener = new RebindListener(); // this panel's own: another player can wait at once
    internal Action<Func<InputDevice, bool>, Action<string>> Listen;
    internal Action StopListening;
    internal Action<int, InputActionMap> Saved = SaveSeat;
    internal Func<int> Frame = CurrentFrame;

    InputActionMap map;
    BindingSet set;
    int seat;
    Func<InputDevice, bool> mine;
    GlyphStyle style;
    List<RebindSlot> slots = new List<RebindSlot>();

    // One row: its name, its key or button as words and as drawn art
    class RowView
    {
        public GameObject root;
        public TMP_Text name;
        public TMP_Text value;
        public Image glyph;
    }

    readonly List<RowView> views = new List<RowView>();
    TMP_Text title;
    RectTransform list;
    Image cursor;
    GameObject backdrop;
    GameObject prompt;
    TMP_FontAsset font;
    TMP_Text rowStyle;    // Options' own row text, when the panel is over Options (its font and look)
    bool overOptions;     // up over the Options screen: its look and its prompts
    float rowX, topY, spacing, labelSize, valueX;

    int quietFrame = -1;   // the menu buttons do nothing this frame (a press just landed)
    int listenFrom = -1;   // waiting: listening starts from this frame

    public bool IsOpen { get; private set; }
    public bool Waiting { get; private set; }
    public int Row { get; private set; }
    public int RowCount => slots.Count + 1;
    public string Title => title.text;

    /// <summary>Whether it's up over the Options screen (else in a pause menu, on a dimmed screen of its own)</summary>
    public bool OverOptions => overOptions;

    public string RowName(int row) => views[row].name.text;
    public string RowValue(int row) => views[row].value.text;

    /// <summary>Whether a row shows its key or button as drawn art (else as words)</summary>
    public bool RowHasGlyph(int row) => views[row].glyph.gameObject.activeSelf;

    /// <summary>The row the arrow cursor is on</summary>
    public int CursorRow => cursor != null && cursor.gameObject.activeSelf ? Row : -1;

    static int CurrentFrame() { return Time.frameCount; }

    static void SaveSeat(int seat, InputActionMap map)
    {
        BindingStore.Current.Keep(seat, map);
        BindingStore.Current.Save();
    }

    /// <summary>
    /// The drawn art for a key or button (a generic path, "&lt;Gamepad&gt;/buttonSouth"), in a style: the prompts' A, B, X,
    /// Y, LB, RB, and the keys that are theirs on the keyboard. Null when there's none (it shows its name)
    /// </summary>
    internal static Sprite GlyphFor(string path, GlyphStyle style)
    {
        if (string.IsNullOrEmpty(path) || !GLYPHS.TryGetValue(path, out string xbox))
            return null;
        ButtonArtSet.Glyph art = ButtonPrompt.Art(xbox);
        if (art.xbox == null)
            return null;
        if (style == GlyphStyle.Keyboard)
            return art.keyboard;
        return style == GlyphStyle.PlayStation && art.playStation != null ? art.playStation : art.XboxArt;
    }

    /// <summary>Builds the (hidden) panel under a screen or a player's pause menu, in a font (null: Bangers)</summary>
    public static ControlsPanel Build(RectTransform parent, TMP_FontAsset font)
    {
        GameObject root = new GameObject("Controls Panel", typeof(RectTransform), typeof(CanvasGroup));
        RectTransform rect = (RectTransform)root.transform;
        rect.SetParent(parent, false);
        Stretch(rect);
        root.GetComponent<CanvasGroup>().blocksRaycasts = false;

        ControlsPanel panel = root.AddComponent<ControlsPanel>();
        panel.Listen = panel.listener.Listen;
        panel.StopListening = panel.listener.Stop;
        panel.font = font != null ? font : Resources.Load<TMP_FontAsset>(BANGERS);
        panel.overOptions = parent.GetComponentInChildren<OptionsPageHeader>(true) != null;

        if (!panel.overOptions)
        {
            Image dim = new GameObject("Backdrop", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            dim.transform.SetParent(rect, false);
            Stretch(dim.rectTransform);
            dim.color = BACKDROP;
            dim.raycastTarget = false;
            panel.backdrop = dim.gameObject;
        }

        GameObject rows = new GameObject("Rows", typeof(RectTransform));
        rows.transform.SetParent(rect, false);
        panel.list = (RectTransform)rows.transform;

        panel.title = Label(panel.list, "Title", null, panel.font, PAUSE_TITLE_SIZE, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, 1400f);

        panel.cursor = new GameObject("Cursor", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        panel.cursor.transform.SetParent(panel.list, false);
        panel.cursor.sprite = ArrowSprite();
        panel.cursor.color = Color.white;
        panel.cursor.raycastTarget = false;
        panel.cursor.rectTransform.sizeDelta = new Vector2(CURSOR_WIDTH, CURSOR_HEIGHT);

        if (!panel.overOptions)
            panel.prompt = ReturnPrompt(rect, panel.font);

        Loc.Changed += panel.OnLanguage;
        root.SetActive(false);
        return panel;
    }

    // B RETURN at the bottom right, as Options shows it (the art follows the device in use)
    static GameObject ReturnPrompt(RectTransform panel, TMP_FontAsset font)
    {
        ButtonArtSet art = ButtonArtSet.Results();
        ButtonArtSet.Glyph back = art == null ? default : new ButtonArtSet.Glyph { xbox = art.backXbox, playStation = art.backPlayStation, keyboard = art.backKeyboard };
        GameObject made = ButtonPrompt.Build(panel, "Return", back, font, PROMPT_HEIGHT, PROMPT_SIZE);
        RectTransform rect = (RectTransform)made.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-70f, 56f);
        LocalizedText.On(made.GetComponentInChildren<TMP_Text>(true), "word.return");
        return made;
    }

    /// <summary>
    /// Opens on a player's map for a set (their seat, 1-4, for saving), listening only to their devices (mine), with
    /// button names in their pad's style
    /// </summary>
    public void Open(InputActionMap playerMap, BindingSet bindingSet, int seatNumber, Func<InputDevice, bool> isMine, GlyphStyle buttons = GlyphStyle.Xbox)
    {
        map = playerMap;
        set = bindingSet;
        seat = seatNumber;
        mine = isMine;
        style = bindingSet == BindingSet.Keyboard ? GlyphStyle.Keyboard : buttons;
        slots = RebindRules.SlotsFor(map, set);
        LocalizedText.On(title, set == BindingSet.Keyboard ? "controls.title.keyboard" : "controls.title.controller");
        BuildRows();

        Row = 0;
        Waiting = false;
        quietFrame = Frame(); // the A that opened it
        IsOpen = true;
        gameObject.SetActive(true);
        Show();
        FadeIn();
    }

    // Opens as Options does: from clear, over a fifth of a second, in unscaled time
    void FadeIn()
    {
        CanvasGroup group = GetComponent<CanvasGroup>();
        if (!Application.isPlaying)
        {
            group.alpha = 1f;
            return;
        }
        group.DOKill();
        group.alpha = 0f;
        group.DOFade(1f, ScreenFade.SECONDS).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
    }

    /// <summary>Up / down: the next row, round from the last to the first. Nothing while waiting</summary>
    public void Move(bool down)
    {
        if (!Usable)
            return;
        Row = (Row + (down ? 1 : RowCount - 1)) % RowCount;
        Show();
    }

    /// <summary>A: wait for a press for the row's control, or reset the set</summary>
    public void Confirm()
    {
        if (!Usable)
            return;

        if (Row == slots.Count)
        {
            RebindRules.Reset(map, set);
            Show();
            return;
        }

        Waiting = true;
        listenFrom = Frame() + 1;
        Show();
    }

    /// <summary>B: close the panel (saving). While waiting the press is what cancels, so B here does nothing</summary>
    public void Back()
    {
        if (!Usable)
            return;
        Close();
    }

    /// <summary>Closes the panel, whatever it's doing, and saves the seat's controls</summary>
    public void Close()
    {
        if (!IsOpen)
            return;
        StopWaiting();
        IsOpen = false;
        gameObject.SetActive(false);
        Saved?.Invoke(seat, map);
    }

    bool Usable => IsOpen && !Waiting && Frame() != quietFrame;

    void Update()
    {
        Tick();
    }

    /// <summary>A frame went by: a wait starts listening from the frame after the A that began it</summary>
    internal void Tick()
    {
        if (IsOpen && Waiting && listenFrom >= 0 && Frame() >= listenFrom)
        {
            listenFrom = -1;
            Listen?.Invoke(mine, Heard);
        }
    }

    // The press the wait was for
    void Heard(string path)
    {
        if (!IsOpen || !Waiting)
            return;

        if (path == CancelPath)
        {
            StopWaiting();
        }
        else if (RebindRules.CanBind(map, set, path))
        {
            RebindRules.Bind(map, set, slots[Row].Name, path);
            StopWaiting();
        }
        else
        {
            Listen?.Invoke(mine, Heard); // refused: still waiting
            return;
        }
        quietFrame = Frame();
        Show();
    }

    string CancelPath => set == BindingSet.Keyboard ? "<Keyboard>/backspace" : "<Gamepad>/buttonEast";

    void StopWaiting()
    {
        if (Waiting)
            StopListening?.Invoke();
        Waiting = false;
        listenFrom = -1;
    }

    // Where the rows go: over Options, where its first page's rows are (same spot, spacing and font); else centred
    void Place()
    {
        OptionRow first = null;
        if (overOptions && OptionsMenu.Instance != null)
        {
            IReadOnlyList<OptionRow> general = OptionsMenu.Instance.RowsOn(0);
            first = general.Count > 0 ? general[0] : null;
        }

        int count = RowCount;
        if (first != null && first.transform.parent is RectTransform holder)
        {
            list.anchorMin = holder.anchorMin;
            list.anchorMax = holder.anchorMax;
            list.pivot = holder.pivot;
            list.sizeDelta = holder.sizeDelta;
            list.anchoredPosition = holder.anchoredPosition;
            RectTransform at = (RectTransform)first.transform;
            rowX = at.anchoredPosition.x;
            topY = at.anchoredPosition.y;
            spacing = OptionsMenu.RowSpacing(count);
            labelSize = Mathf.Min(LABEL_SIZE, spacing * 0.9f);
            valueX = OPTIONS_VALUE_X;
            rowStyle = first.Label;
            // Centred over the key column: on the left it ran into the Options logo (smaller and higher, 2026-12-13)
            title.alignment = TextAlignmentOptions.Center;
            title.fontSize = Mathf.Min(40f, spacing * 0.6f);
            Color dimmed = Color.white;
            dimmed.a = DIMMED_TITLE;
            title.color = dimmed;
            title.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            title.rectTransform.anchoredPosition = new Vector2(rowX + valueX, topY + spacing * 0.8f);
        }
        else
        {
            overOptions = false;
            list.anchorMin = list.anchorMax = list.pivot = new Vector2(0.5f, 0.5f);
            list.sizeDelta = Vector2.zero;
            list.anchoredPosition = Vector2.zero;
            rowX = PAUSE_ROW_X;
            topY = PAUSE_TOP;
            spacing = Mathf.Min(PAUSE_MAX_SPACING, PAUSE_SPAN / Mathf.Max(1, count - 1));
            labelSize = Mathf.Min(LABEL_SIZE, spacing * 0.9f);
            valueX = PAUSE_VALUE_X;
            rowStyle = null;
            title.alignment = TextAlignmentOptions.Center;
            title.fontSize = PAUSE_TITLE_SIZE;
            title.color = Color.white;
            title.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            title.rectTransform.anchoredPosition = new Vector2(0f, PAUSE_TOP + PAUSE_TITLE_SIZE * 1.6f);
        }
        if (backdrop != null)
            backdrop.SetActive(!overOptions);
        if (prompt != null)
            prompt.SetActive(!overOptions);
        cursor.rectTransform.sizeDelta = new Vector2(CURSOR_WIDTH, CURSOR_HEIGHT) * (labelSize / LABEL_SIZE);
    }

    void BuildRows()
    {
        foreach (RowView view in views)
        {
            if (Application.isPlaying)
                Destroy(view.root);
            else
                DestroyImmediate(view.root);
        }
        views.Clear();
        Place();

        for (int i = 0; i <= slots.Count; i++)
        {
            GameObject row = new GameObject("Row", typeof(RectTransform));
            RectTransform rect = (RectTransform)row.transform;
            rect.SetParent(list, false);
            rect.sizeDelta = new Vector2(100f, 100f);
            rect.anchoredPosition = new Vector2(rowX, topY - i * spacing);

            RowView view = new RowView { root = row };
            view.name = Label(rect, "Name", rowStyle, font, labelSize, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), new Vector2(LABEL_LEFT, 0f), 700f);
            view.value = Label(rect, "Value", rowStyle, font, labelSize * VALUE_SCALE, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(valueX, 0f), 700f);
            view.glyph = new GameObject("Glyph", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            view.glyph.transform.SetParent(rect, false);
            view.glyph.preserveAspect = true;
            view.glyph.raycastTarget = false;
            RectTransform art = view.glyph.rectTransform;
            art.sizeDelta = new Vector2(labelSize * 1.6f, labelSize * 0.95f);
            art.anchoredPosition = new Vector2(valueX, 0f);
            view.glyph.gameObject.SetActive(false);
            views.Add(view);
        }
        cursor.transform.SetAsLastSibling();
    }

    void Show()
    {
        for (int i = 0; i < views.Count; i++)
        {
            RowView view = views[i];
            bool selected = i == Row;
            Sprite art = null;
            view.name.text = i < slots.Count ? RebindRules.Shown(slots[i]) : RESET;
            if (i == slots.Count)
            {
                view.value.text = "";
            }
            else if (selected && Waiting)
            {
                view.value.text = Loc.Get(set == BindingSet.Keyboard ? "controls.waiting.key" : "controls.waiting.button");
            }
            else
            {
                string path = RebindRules.PathOf(map, slots[i]);
                view.value.text = RebindRules.Display(path, style);
                art = GlyphFor(path, style);
            }

            bool waiting = selected && Waiting && i < slots.Count;
            Color text = waiting ? WAITING : (rowStyle != null ? rowStyle.color : Color.white);
            view.value.color = text;
            view.value.enabled = art == null;
            view.glyph.sprite = art;
            view.glyph.gameObject.SetActive(art != null);
        }

        if (Row < views.Count)
            cursor.rectTransform.anchoredPosition = new Vector2(rowX + LABEL_LEFT + CURSOR_OFFSET, topY - Row * spacing);
        cursor.gameObject.SetActive(views.Count > 0);
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    // A text as Options' rows have it: the screen's own style when there is one, else the font given
    static TMP_Text Label(RectTransform parent, string name, TMP_Text style, TMP_FontAsset font, float size, TextAlignmentOptions alignment, Vector2 pivot, Vector2 position, float width)
    {
        TMP_Text text = ResolutionRow.Text(parent, name, style, size, alignment, pivot, position, width);
        if (style == null)
        {
            if (font != null)
                text.font = font;
            text.color = Color.white;
        }
        return text;
    }

    static Sprite arrow;

    // The white pointer on the picked row, as Options' (a rounded arrowhead drawn here: the screen's own is a scene sprite)
    static Sprite ArrowSprite()
    {
        if (arrow != null)
            return arrow;
        const int SIZE = 64;
        Vector2[] shape = { new Vector2(4, 6), new Vector2(60, 32), new Vector2(4, 58), new Vector2(18, 32) };
        Texture2D texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false) { name = "Controls Arrow", hideFlags = HideFlags.DontSave };
        texture.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < SIZE; y++)
        {
            for (int x = 0; x < SIZE; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < 3; sy++)
                {
                    for (int sx = 0; sx < 3; sx++)
                    {
                        if (Inside(shape, new Vector2(x + (sx + 0.5f) / 3f, y + (sy + 0.5f) / 3f)))
                            hits++;
                    }
                }
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, hits / 9f));
            }
        }
        texture.Apply();
        arrow = Sprite.Create(texture, new Rect(0, 0, SIZE, SIZE), new Vector2(0.5f, 0.5f), 100f);
        arrow.hideFlags = HideFlags.DontSave;
        return arrow;
    }

    static bool Inside(Vector2[] polygon, Vector2 point)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            if ((polygon[i].y > point.y) != (polygon[j].y > point.y)
                && point.x < (polygon[j].x - polygon[i].x) * (point.y - polygon[i].y) / (polygon[j].y - polygon[i].y) + polygon[i].x)
                inside = !inside;
        }
        return inside;
    }

    // The language changed with the panel up
    void OnLanguage()
    {
        if (IsOpen)
            Show();
    }

    void OnDestroy()
    {
        Loc.Changed -= OnLanguage;
        StopWaiting();
    }
}

/// <summary>
/// Hears the next fresh button or key press on a player's own devices, as the generic path the Player map binds
/// ("&lt;Keyboard&gt;/k", "&lt;Gamepad&gt;/buttonNorth"), for one Controls panel (each panel has its own, so two players
/// can wait at once). A button already down when an event arrives isn't a press: the A that chose the row, still held,
/// doesn't bind itself (onAnyButtonPress reports every button above its press point, held or not)
/// </summary>
public class RebindListener
{
    IDisposable listening;
    Func<InputDevice, bool> mine;
    Action<string> heard;

    public void Listen(Func<InputDevice, bool> isMine, Action<string> onHeard)
    {
        Stop();
        mine = isMine;
        heard = onHeard;
        listening = InputSystem.onAnyButtonPress.Call(OnPress);
    }

    public void Stop()
    {
        listening?.Dispose();
        listening = null;
        heard = null;
    }

    void OnPress(InputControl control)
    {
        if (heard == null || control == null || (mine != null && !mine(control.device)))
            return;
        // The event hasn't reached the device's state yet: a button pressed there already was held, not pressed now
        if (control is ButtonControl button && button.isPressed)
            return;
        string path = GenericPath(control);
        if (path == null)
            return;
        Action<string> callback = heard;
        Stop();
        callback(path);
    }

    /// <summary>A control as the Player map binds it: by kind of device, not this one</summary>
    public static string GenericPath(InputControl control)
    {
        string device = control.device is Keyboard ? "<Keyboard>" : control.device is Gamepad ? "<Gamepad>" : null;
        if (device == null || control.path.Length <= control.device.path.Length)
            return null;
        return device + control.path.Substring(control.device.path.Length);
    }
}
