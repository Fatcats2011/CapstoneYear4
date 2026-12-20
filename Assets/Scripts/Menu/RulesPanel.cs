using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// MATCH RULES, over player select (local) or Dispatch (the online host): Start opens it for the player who works the
/// menus. Up / down pick a rule, left / right change it, A or B close it. Each change is the host's rules at once
/// (HouseRules.Current) and saved in settings.cfg (Kept). Built by code on its own canvas, above the menus, in the
/// Dispatch lobby's look: a paper sheet under a green ribbon over a dimmed screen, one rule a line with its value
/// between arrows, the picked rule marked in gold with what it does under the list, the mode's description in a box at
/// the bottom, and the buttons (following the device) under the sheet. Its art is tools/rules-art.py's
/// (Resources/UI/MatchRules). See docs/superpowers/specs/2026-10-24-match-rules-design.md
/// </summary>
public class RulesPanel : MonoBehaviour
{
    const string BANGERS = "Fonts & Materials/Bangers SDF"; // in TextMesh Pro's Examples & Extras Resources
    const string ART = "UI/MatchRules/";

    // Sizes in the canvas's 1920 x 1080 units
    const float CARD_WIDTH = 1040f;
    const float ROW_HEIGHT = 46f; // Standard shows 12 rows: at 52 the sheet ran off the top
    const float ROW_SIZE = 40f;
    const float TITLE_SIZE = 58f;
    const float HINT_SIZE = 30f;
    const float NOTE_SIZE = 27f;
    const float VALUE_WIDTH = 380f;
    const float ARROW_SIZE = 30f;
    const float PROMPT_BUTTON = 60f;
    const float PROMPT_SIZE = 34f;
    const float POP_TIME = 0.16f; // how long a changed value takes to pop and settle

    internal const int SORTING_ORDER = 900; // above the menus, below ControllerPrompts' hints

    // The Dispatch lobby's palette (tools/dispatch-art.py)
    static readonly Color INK = new Color32(0x2A, 0x1A, 0x3A, 0xFF);
    static readonly Color DEEP = new Color32(0x3B, 0x0D, 0x6E, 0xFF);
    static readonly Color PURPLE = new Color32(0x63, 0x2D, 0x91, 0xFF);
    static readonly Color STAMP_RED = new Color32(0xD8, 0x1B, 0x3C, 0xFF);
    static readonly Color FADED = new Color(0.16f, 0.1f, 0.23f, 0.18f); // an arrow with nowhere to go
    const string WARNING = "#D81B3C"; // the note's warnings, in the stamp's red

    bool publicLobby;

    static RulesPanel instance;

    /// <summary>Where a change is kept: the settings file (OptionsMenu); tests swap it</summary>
    internal Action<HouseRules> Kept = KeepInSettings;

    OptionsBook book;
    readonly List<RuleLine> lines = new List<RuleLine>();
    TMP_Text title;
    TMP_Text hint;
    TMP_Text note;
    TMP_FontAsset font;
    RectTransform list;
    RectTransform popping; // the value just changed, popping (null: none)
    float poppedAt;

    // One rule's line: its gold mark, name, value and arrows
    class RuleLine
    {
        public GameObject row;
        public Image mark;
        public TMP_Text name;
        public TMP_Text value;
        public Image left;
        public Image right;
    }

    public bool IsOpen { get; private set; }
    public string ValueOf(int row) => book.Current.Settings[row].ValueLabel;
    public string Note => note.text;
    public string Title => title.text;
    public string NameOf(int row) => lines[row].name.text;

    /// <summary>What the picked rule does, shown under the list</summary>
    public string Hint => hint.text;

    /// <summary>The row marked as picked (gold, with its arrows)</summary>
    public int PickedRow => Row;

    /// <summary>Whether a row shows as picked: its gold mark on</summary>
    public bool Marked(int row) => lines[row].mark.enabled;

    /// <summary>The game's panel while it's up, else null (never makes one)</summary>
    public static RulesPanel Showing => instance != null && instance.IsOpen ? instance : null;

    /// <summary>The game's panel, made the first time it's needed, on a canvas of its own</summary>
    public static RulesPanel Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject canvasObject = new GameObject("Match Rules", typeof(Canvas), typeof(CanvasScaler));
                DontDestroyOnLoad(canvasObject);
                Canvas canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = SORTING_ORDER;
                CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                instance = Build((RectTransform)canvasObject.transform);
            }
            return instance;
        }
    }

    static void KeepInSettings(HouseRules rules)
    {
        if (OptionsMenu.Instance != null)
            OptionsMenu.Instance.SetRules(rules);
    }

    /// <summary>Builds the (hidden) panel over the whole of a canvas</summary>
    public static RulesPanel Build(RectTransform canvas)
    {
        GameObject root = new GameObject("Rules Panel", typeof(RectTransform));
        RectTransform rect = (RectTransform)root.transform;
        rect.SetParent(canvas, false);
        Stretch(rect);
        RulesPanel panel = root.AddComponent<RulesPanel>();
        panel.font = Resources.Load<TMP_FontAsset>(BANGERS);

        // The screen behind, dimmed
        Image backdrop = Picture("Backdrop", rect, null, new Color(0.05f, 0.01f, 0.1f, 0.72f));
        Stretch(backdrop.rectTransform);

        // The sheet: as tall as its rules (each mode shows its own), a little above the middle to leave room for the buttons
        Image card = Picture("Card", rect, "Rules_Card", Color.white);
        card.type = Image.Type.Sliced;
        RectTransform cardRect = card.rectTransform;
        cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0.5f, 0.5f);
        cardRect.sizeDelta = new Vector2(CARD_WIDTH, 600f);
        cardRect.anchoredPosition = new Vector2(0f, 34f);
        VerticalLayoutGroup layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(60, 80, 104, 66); // the sliced paper's shadow is on the right and the bottom
        layout.spacing = 10;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fit = card.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // The ribbon over the sheet's top edge, MATCH RULES on it
        Image ribbon = Picture("Ribbon", cardRect, "Rules_Ribbon", Color.white);
        ribbon.type = Image.Type.Sliced;
        ribbon.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        RectTransform ribbonRect = ribbon.rectTransform;
        ribbonRect.anchorMin = ribbonRect.anchorMax = new Vector2(0.5f, 1f);
        ribbonRect.pivot = new Vector2(0.5f, 0.5f);
        ribbonRect.sizeDelta = new Vector2(780f, 148f);
        ribbonRect.anchoredPosition = new Vector2(-8f, -14f);
        panel.title = Text(ribbonRect, "Title", panel.font, TITLE_SIZE, TextAlignmentOptions.Center, Color.white);
        Stretch(panel.title.rectTransform);
        // On the band, between the tails (the band is the sprite's 24..146 of 190 from the top)
        panel.title.rectTransform.offsetMin = new Vector2(120f, 148f * 44f / 190f);
        panel.title.rectTransform.offsetMax = new Vector2(-120f, -148f * 24f / 190f);
        panel.title.outlineWidth = 0.22f;
        panel.title.outlineColor = DEEP;
        LocalizedText.On(panel.title, "rules.title");

        GameObject rows = new GameObject("Rules", typeof(RectTransform));
        rows.transform.SetParent(cardRect, false);
        panel.list = (RectTransform)rows.transform;
        VerticalLayoutGroup rowsLayout = rows.AddComponent<VerticalLayoutGroup>();
        rowsLayout.childControlWidth = rowsLayout.childControlHeight = true;
        rowsLayout.childForceExpandWidth = true;
        rowsLayout.childForceExpandHeight = false;

        // What the picked rule does
        panel.hint = Text(cardRect, "Hint", panel.font, HINT_SIZE, TextAlignmentOptions.Center, PURPLE);
        panel.hint.enableWordWrapping = true;
        panel.hint.gameObject.AddComponent<LayoutElement>().minHeight = HINT_SIZE * 1.3f;

        // The mode's description, and any warning, in a box at the bottom
        Image memo = Picture("Memo", cardRect, "Rules_Round", new Color(0.24f, 0.1f, 0.4f, 0.09f));
        memo.type = Image.Type.Sliced;
        VerticalLayoutGroup memoLayout = memo.gameObject.AddComponent<VerticalLayoutGroup>();
        memoLayout.padding = new RectOffset(28, 28, 14, 16);
        memoLayout.childControlWidth = memoLayout.childControlHeight = true;
        memoLayout.childForceExpandWidth = true;
        memoLayout.childForceExpandHeight = false;
        panel.note = Text(memo.transform, "Note", panel.font, NOTE_SIZE, TextAlignmentOptions.Center, INK);
        panel.note.enableWordWrapping = true;
        panel.note.lineSpacing = -6f;

        Prompts(cardRect, panel.font);

        Loc.Changed += panel.OnLanguage;
        root.SetActive(false);
        return panel;
    }

    // Under the sheet: d-pad / arrow keys left and right CHANGE, up and down SELECT, A DONE (each following the device)
    static void Prompts(RectTransform card, TMP_FontAsset font)
    {
        GameObject bar = new GameObject("Prompts", typeof(RectTransform));
        RectTransform rect = (RectTransform)bar.transform;
        rect.SetParent(card, false);
        bar.AddComponent<LayoutElement>().ignoreLayout = true;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(-10f, 4f);
        rect.sizeDelta = new Vector2(0f, PROMPT_BUTTON);
        HorizontalLayoutGroup row = bar.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 48;
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = true;
        row.childControlHeight = false;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        bar.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

        Sprite padSides = Resources.Load<Sprite>(ART + "Rules_PadLeftRight");
        Sprite padUpDown = Resources.Load<Sprite>(ART + "Rules_PadUpDown");
        ButtonArtSet set = ButtonArtSet.Results();
        Prompt(rect, font, "Change", new ButtonArtSet.Glyph { xbox = padSides, playStation = padSides, keyboard = Resources.Load<Sprite>(ART + "Rules_KeysLeftRight") }, "rules.change");
        Prompt(rect, font, "Select", new ButtonArtSet.Glyph { xbox = padUpDown, playStation = padUpDown, keyboard = Resources.Load<Sprite>(ART + "Rules_KeysUpDown") }, "word.select");
        Prompt(rect, font, "Done", set == null ? default : new ButtonArtSet.Glyph { xbox = set.confirmXbox, playStation = set.confirmPlayStation, keyboard = set.confirmKeyboard }, "dispatch.done");
    }

    static void Prompt(RectTransform bar, TMP_FontAsset font, string name, ButtonArtSet.Glyph art, string key)
    {
        GameObject prompt = ButtonPrompt.Build(bar, name, art, font, PROMPT_BUTTON, PROMPT_SIZE);
        ContentSizeFitter own = prompt.GetComponent<ContentSizeFitter>();
        if (own != null)
            own.enabled = false; // the bar sizes it
        LocalizedText.On(prompt.GetComponentInChildren<TMP_Text>(true), key);
    }

    /// <summary>The rows in the order they show, when the mode shows them (the Mode row comes first)</summary>
    static readonly Rule[] ORDER = { Rule.WaveLength, Rule.Waves, Rule.RoundTimer, Rule.Steals, Rule.GoldenOrder, Rule.Bots, Rule.Difficulty, Rule.Tutorial, Rule.Speed, Rule.Gravity, Rule.Bounce };

    // The rules as picked so far: a row the mode hides keeps its value for when another mode shows it
    GameMode mode;
    MatchLength length;
    int waves, speed, round;
    bool steals, golden, bots, hardBots, tutorial, lowGravity, highGravity;
    BounceLevel bounce;
    readonly List<Rule?> rowRules = new List<Rule?>(); // null: the Mode row

    /// <summary>Opens on the rules picked. In a public lobby they're kept for later: the match plays normal</summary>
    public void Open(HouseRules rules, bool inPublicLobby = false)
    {
        publicLobby = inPublicLobby;
        mode = rules.Mode;
        length = rules.Length;
        waves = rules.Waves;
        speed = rules.SpeedPercent;
        round = rules.RoundMinutes;
        steals = rules.Steals;
        golden = rules.GoldenOrder;
        bots = rules.Bots;
        hardBots = rules.HardBots;
        tutorial = rules.Tutorial;
        lowGravity = rules.LowGravity;
        highGravity = rules.HighGravity;
        bounce = rules.Bounce;
        Rebuild(0);

        IsOpen = true;
        gameObject.SetActive(true);
        popping = null;
        Show();
    }

    /// <summary>The row a rule shows on, or -1 when the mode hides it</summary>
    public int RowOf(Rule rule) => rowRules.IndexOf(rule);

    /// <summary>The Mode row, or -1 while only one mode can be played</summary>
    public int ModeRow => rowRules.IndexOf(null);

    // Makes the rows the mode shows, then selects the row given (or the last one)
    void Rebuild(int row)
    {
        List<OptionSetting> settings = new List<OptionSetting>();
        rowRules.Clear();
        if (GameModes.Playable.Length > 1)
        {
            List<int> modes = new List<int>();
            foreach (GameMode playable in GameModes.Playable)
                modes.Add((int)playable);
            OptionSetting modeRow = OptionSetting.Keyed("rules.mode", modes, choice => GameModes.Key((GameMode)choice), (int)mode);
            modeRow.Wraps = true;
            modeRow.Changed += value => { mode = (GameMode)value; Changed(); Rebuild(Row); Show(); };
            settings.Add(modeRow);
            rowRules.Add(null);
        }
        foreach (Rule rule in ORDER)
        {
            RuleShow show = ModeRules.For(mode, rule);
            if (show == RuleShow.Hidden || (rule == Rule.Tutorial && GameAuthority.IsOnline) // online never has the tutorial
                || (rule == Rule.Difficulty && !bots)) // nobody to set it for
                continue;
            OptionSetting setting = show == RuleShow.LockedOn ? Locked(rule) : MakeRow(rule);
            setting.Changed += value =>
            {
                Set(rule, value);
                Changed();
                if (rule == Rule.Bots) // CPU DRIVERS comes and goes with it, right under it
                {
                    Rebuild(Row);
                    Show();
                }
            };
            settings.Add(setting);
            rowRules.Add(rule);
        }
        book = new OptionsBook(new OptionsPage("RULES", settings.ToArray()));
        for (int i = 0; i < Mathf.Min(row, settings.Count - 1); i++)
            book.Move(true);
        BuildRows();
    }

    int Row => book != null ? book.Row : 0;

    static readonly string[] LENGTHS = { "rules.length.short", "rules.length.normal", "rules.length.long" };
    static readonly int[] LENGTH_SECONDS = { 45, 60, 90 };

    OptionSetting MakeRow(Rule rule)
    {
        switch (rule)
        {
            case Rule.WaveLength:
                return Labelled("rules.wavelength", new[] { 0, 1, 2 }, choice => Loc.Get("rules.value.seconds", LENGTH_SECONDS[choice]), (int)length);
            case Rule.Waves:
                return Labelled("rules.waves", HouseRules.WaveChoices, choice => choice.ToString(), waves);
            case Rule.RoundTimer:
                return Labelled("rules.roundtimer", HouseRules.RoundChoices, choice => Loc.Get("rules.summary.round", choice), round);
            case Rule.Speed:
                return Labelled("rules.speed", HouseRules.SpeedChoices, choice => Loc.Get("rules.value.percent", choice), speed);
            case Rule.Steals:
                return OptionSetting.KeyedToggle("rules.steals", "word.off", "word.on", steals ? 1 : 0);
            case Rule.GoldenOrder:
                return OptionSetting.KeyedToggle("rules.golden", "word.off", "word.on", golden ? 1 : 0);
            case Rule.Bots:
                return OptionSetting.KeyedToggle("rules.bots", "word.off", "word.on", bots ? 1 : 0);
            case Rule.Difficulty:
                return OptionSetting.KeyedToggle("rules.difficulty", "rules.value.normal", "rules.value.hard", hardBots ? 1 : 0);
            case Rule.Tutorial:
                return OptionSetting.KeyedToggle("rules.tutorial", "word.off", "word.on", tutorial ? 1 : 0);
            case Rule.Gravity:
                // One row for both: low is 0, normal 1, high 2 (they can't be on together)
                return OptionSetting.Keyed("rules.gravity", new[] { 0, 1, 2 }, choice => LEVELS[choice], lowGravity ? 0 : highGravity ? 2 : 1);
            default:
                return OptionSetting.Keyed("rules.bounce", new[] { 0, 1, 2 }, choice => LEVELS[choice], (int)bounce);
        }
    }

    // Low, normal and high, as the Gravity and Bounce rows show them
    static readonly string[] LEVELS = { "rules.value.low", "rules.value.normal", "rules.value.high" };

    static OptionSetting Labelled(string labelKey, IEnumerable<int> choices, Func<int, string> labelOf, int value)
    {
        return new OptionSetting(labelKey, choices, labelOf, value) { LabelKey = labelKey };
    }

    // A rule the mode needs on: shows ON (LOCKED) and doesn't step
    static OptionSetting Locked(Rule rule)
    {
        string key = rule == Rule.Steals ? "rules.steals" : rule == Rule.GoldenOrder ? "rules.golden" : "rules.bots";
        return new OptionSetting(key, new[] { 1 }, choice => Loc.Get("rules.locked", Loc.Get("word.on")), 1) { LabelKey = key, Dimmed = () => true };
    }

    /// <summary>The key of what a row's rule does (the Mode row's when null), shown under the list while it's picked</summary>
    public static string HintKey(Rule? rule)
    {
        switch (rule)
        {
            case null: return "rules.hint.mode";
            case Rule.WaveLength: return "rules.hint.wavelength";
            case Rule.Waves: return "rules.hint.waves";
            case Rule.RoundTimer: return "rules.hint.roundtimer";
            case Rule.Steals: return "rules.hint.steals";
            case Rule.GoldenOrder: return "rules.hint.golden";
            case Rule.Bots: return "rules.hint.bots";
            case Rule.Difficulty: return "rules.hint.difficulty";
            case Rule.Tutorial: return "rules.hint.tutorial";
            case Rule.Speed: return "rules.hint.speed";
            case Rule.Gravity: return "rules.hint.gravity";
            default: return "rules.hint.bounce";
        }
    }

    void Set(Rule rule, int value)
    {
        switch (rule)
        {
            case Rule.WaveLength: length = (MatchLength)value; break;
            case Rule.Waves: waves = value; break;
            case Rule.RoundTimer: round = value; break;
            case Rule.Speed: speed = value; break;
            case Rule.Steals: steals = value == 1; break;
            case Rule.GoldenOrder: golden = value == 1; break;
            case Rule.Bots: bots = value == 1; break;
            case Rule.Difficulty: hardBots = value == 1; break;
            case Rule.Tutorial: tutorial = value == 1; break;
            case Rule.Gravity: lowGravity = value == 0; highGravity = value == 2; break;
            case Rule.Bounce: bounce = (BounceLevel)value; break;
        }
    }

    /// <summary>Up / down: the next rule, round from the last to the first</summary>
    public void Move(bool down)
    {
        if (!IsOpen)
            return;
        book.Move(down);
        Show();
    }

    /// <summary>Left / right: the rule's previous or next choice</summary>
    public void Step(bool right)
    {
        if (IsOpen && book.Step(right))
        {
            Show();
            Pop(Row);
        }
    }

    public void Close()
    {
        IsOpen = false;
        gameObject.SetActive(false);
    }

    HouseRules PickedRules => new HouseRules(length, steals, golden, bots, mode, waves, speed, lowGravity, round, highGravity, bounce, tutorial, hardBots);

    void Changed()
    {
        HouseRules.Current = PickedRules;
        Kept?.Invoke(HouseRules.Current);
    }

    void BuildRows()
    {
        foreach (RuleLine line in lines)
        {
            // Out of the list at once: a destroyed row stays until the frame ends, and the list would lay it out
            line.row.SetActive(false);
            if (Application.isPlaying)
                Destroy(line.row);
            else
                DestroyImmediate(line.row);
        }
        lines.Clear();
        popping = null;

        IReadOnlyList<OptionSetting> settings = book.Current.Settings;
        for (int i = 0; i < settings.Count; i++)
            lines.Add(Line(settings[i], i == settings.Count - 1));
    }

    // A rule's line: the gold mark behind it, its name on the left, its value between its arrows on the right, a dashed
    // rule under it (but the last)
    RuleLine Line(OptionSetting setting, bool last)
    {
        RuleLine line = new RuleLine();
        line.row = new GameObject(setting.Label, typeof(RectTransform));
        RectTransform row = (RectTransform)line.row.transform;
        row.SetParent(list, false);
        LayoutElement size = line.row.AddComponent<LayoutElement>();
        size.preferredHeight = ROW_HEIGHT;
        size.flexibleWidth = 1f;

        line.mark = Picture("Mark", row, "Rules_Highlight", Color.white);
        line.mark.type = Image.Type.Sliced;
        Stretch(line.mark.rectTransform);
        line.mark.rectTransform.offsetMin = new Vector2(-18f, -2f);
        line.mark.rectTransform.offsetMax = new Vector2(18f, 2f);

        if (!last)
        {
            Image dash = Picture("Dash", row, "Rules_Dash", new Color(1f, 1f, 1f, 0.18f));
            dash.type = Image.Type.Tiled;
            RectTransform dashRect = dash.rectTransform;
            dashRect.anchorMin = new Vector2(0f, 0f);
            dashRect.anchorMax = new Vector2(1f, 0f);
            dashRect.pivot = new Vector2(0.5f, 0.5f);
            dashRect.sizeDelta = new Vector2(0f, 6f);
            dashRect.anchoredPosition = Vector2.zero;
        }

        line.name = Text(row, "Name", font, ROW_SIZE, TextAlignmentOptions.MidlineLeft, INK);
        Stretch(line.name.rectTransform);
        line.name.rectTransform.offsetMin = new Vector2(16f, 0f);
        line.name.rectTransform.offsetMax = new Vector2(-VALUE_WIDTH, 0f);
        line.name.enableAutoSizing = true; // a long name in some languages shrinks rather than running into the value
        line.name.fontSizeMin = ROW_SIZE * 0.6f;
        line.name.fontSizeMax = ROW_SIZE;
        line.name.text = setting.Label;

        GameObject box = new GameObject("Value", typeof(RectTransform));
        RectTransform boxRect = (RectTransform)box.transform;
        boxRect.SetParent(row, false);
        boxRect.anchorMin = new Vector2(1f, 0f);
        boxRect.anchorMax = new Vector2(1f, 1f);
        boxRect.pivot = new Vector2(1f, 0.5f);
        boxRect.sizeDelta = new Vector2(VALUE_WIDTH, 0f);
        boxRect.anchoredPosition = Vector2.zero;
        line.left = Arrow(boxRect, "Left", false);
        line.right = Arrow(boxRect, "Right", true);
        line.value = Text(boxRect, "Value", font, ROW_SIZE, TextAlignmentOptions.Midline, PURPLE);
        Stretch(line.value.rectTransform);
        line.value.rectTransform.offsetMin = new Vector2(ARROW_SIZE + 12f, 0f);
        line.value.rectTransform.offsetMax = new Vector2(-ARROW_SIZE - 12f, 0f);
        line.value.enableAutoSizing = true;
        line.value.fontSizeMin = ROW_SIZE * 0.6f;
        line.value.fontSizeMax = ROW_SIZE;
        return line;
    }

    static Image Arrow(RectTransform box, string name, bool right)
    {
        Image arrow = Picture(name + " Arrow", box, "Rules_Arrow", DEEP);
        arrow.preserveAspect = true;
        RectTransform rect = arrow.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(right ? 1f : 0f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(ARROW_SIZE, ARROW_SIZE);
        rect.anchoredPosition = new Vector2(right ? -ARROW_SIZE / 2f - 4f : ARROW_SIZE / 2f + 4f, 0f);
        if (!right)
            rect.localRotation = Quaternion.Euler(0f, 0f, 180f);
        return arrow;
    }

    // The language changed with the panel up. A panel destroyed without its OnDestroy (in the editor, outside Play Mode)
    // stops listening here
    void OnLanguage()
    {
        if (this == null)
        {
            Loc.Changed -= OnLanguage;
            return;
        }
        if (book != null)
            Show();
    }

    void OnDestroy()
    {
        Loc.Changed -= OnLanguage;
    }

    void Show()
    {
        IReadOnlyList<OptionSetting> rules = book.Current.Settings;
        for (int i = 0; i < rules.Count; i++)
        {
            RuleLine line = lines[i];
            OptionSetting rule = rules[i];
            bool picked = i == book.Row;
            line.name.text = rule.Label;
            line.value.text = rule.ValueLabel;
            line.mark.enabled = picked;
            line.name.color = picked ? DEEP : INK;
            line.value.color = rule.IsDimmed ? STAMP_RED : picked ? DEEP : PURPLE;
            // Arrows on the picked rule only, greyed where a step goes nowhere; none on a locked rule
            line.left.enabled = line.right.enabled = picked && !rule.IsDimmed;
            line.left.color = rule.CanStep(false) ? DEEP : FADED;
            line.right.color = rule.CanStep(true) ? DEEP : FADED;
        }
        hint.text = Loc.Get(HintKey(rowRules[book.Row]));
        note.text = NoteFor(PickedRules, publicLobby);
    }

    // The changed value grows a little and settles (Update)
    void Pop(int row)
    {
        popping = lines[row].value.rectTransform;
        poppedAt = Time.unscaledTime;
    }

    void Update()
    {
        if (popping == null)
            return;
        float t = (Time.unscaledTime - poppedAt) / POP_TIME;
        float scale = t >= 1f ? 1f : 1f + 0.18f * Mathf.Sin(t * Mathf.PI);
        popping.localScale = new Vector3(scale, scale, 1f);
        if (t >= 1f)
            popping = null;
    }

    static string NoteFor(HouseRules picked, bool publicLobby)
    {
        if (publicLobby)
            return Warning(Loc.Get("rules.note.public"));
        List<string> lines = new List<string> { Loc.Get(GameModes.DescriptionKey(picked.Mode)) };
        if (ModeRules.For(picked.Mode, Rule.GoldenOrder) == RuleShow.Shown && !picked.GoldenOrder)
            lines.Add(Warning(Loc.Get("rules.note.nogolden")));
        return string.Join("\n", lines);
    }

    static string Warning(string line) => "<color=" + WARNING + ">" + line + "</color>";

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    // An Image of one of the panel's sprites (Resources/UI/MatchRules), tinted; a plain block of the colour without it
    static Image Picture(string name, Transform parent, string sprite, Color colour)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        if (sprite != null)
            image.sprite = Resources.Load<Sprite>(ART + sprite);
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    static TMP_Text Text(Transform parent, string name, TMP_FontAsset font, float size, TextAlignmentOptions alignment, Color colour)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = colour;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        return text;
    }
}
