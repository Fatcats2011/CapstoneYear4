using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class OptionsMenu : SingletonMonobehaviour<OptionsMenu>, IMouseMenu
{
    const string SETTINGS_FILE_NAME = GameSettings.FILE_NAME;

    [Header("Options Numbers")]
    [SerializeField] float[] volumeValues;

    [Header("BGM Info")]
    [SerializeField] GameObject bgmSelector;
    [SerializeField] float bgmValue;
    [SerializeField] int bgmPosition;

    [Header("SFX Info")]
    [SerializeField] GameObject sfxSelector;
    [SerializeField] float sfxValue;
    [SerializeField] int sfxPosition;

    [Header("Fullscreen Info")]
    [SerializeField] int fullscreenPosition;

    int qualityPosition;

    [Header("Selector Objects")]
    [SerializeField] GameObject selector;
    [Tooltip("The drawn rows: only their spot is used now (every page is built by code, and the drawn rows stay hidden)")]
    [SerializeField] GameObject[] selectorObjects;
    [SerializeField] MainMenu menu;

    SoundManager soundManager;
    GameSettings current; // the settings loaded or saved last, display keys included

    // Every page, GENERAL first, is built by code and turned with the shoulders. See
    // docs/superpowers/specs/2026-10-24-options-pages-design.md
    const float HEADER_BELOW_TOP = 72f;
    const float HEADER_RIGHT = 150f; // clear of the logo in the top left
    const float FLAG_X = 1045f; // the language flag, right of the value and clear of the longest name
    const float FLAG_HEIGHT = 44f;
    static readonly int[] FRAME_CAPS = { 0, 30, 60, 120, 144, 165, 240 };
    OptionsBook book;
    readonly List<List<OptionRow>> pageRows = new List<List<OptionRow>>(); // by page, GENERAL first
    readonly List<GameObject> pageObjects = new List<GameObject>();
    OptionsPageHeader header;

    /// <summary>The pages (null until Start)</summary>
    internal OptionsBook Book => book;

    OptionSetting controlsRow;
    ControlsPanel controls;

    // The display rows wait for A: stepping only changes what they show, A applies it and asks to keep it
    OptionSetting fullscreenSetting;
    OptionSetting resolutionSetting;
    List<ScreenSize> sizes;
    int appliedFullscreen;
    int appliedSize;
    DisplayKeepPrompt prompt;
    float lastDisplayApply = float.NegativeInfinity;
    int undoFullscreen, undoSize, undoWidth, undoHeight;

    /// <summary>The FULLSCREEN row (null until Start)</summary>
    internal OptionSetting FullscreenRowSetting => fullscreenSetting;

    /// <summary>The RESOLUTION row (null until Start)</summary>
    internal OptionSetting ResolutionRowSetting => resolutionSetting;

    /// <summary>The sizes the Resolution row steps through, by its values</summary>
    internal IReadOnlyList<ScreenSize> Sizes => sizes;

    /// <summary>The "Keep these settings?" prompt (null until Start)</summary>
    internal DisplayKeepPrompt KeepPrompt => prompt;

    /// <summary>Whether the keep prompt is up: it takes the menu's buttons</summary>
    bool PromptUp => prompt != null && prompt.IsOpen;

    /// <summary>Whoever works the Options menu now (MenuInteractions), whose controls the Controls page changes</summary>
    internal PlayerInput Owner;

    /// <summary>The Controls panel, while it's up: it takes the menu's buttons</summary>
    internal ControlsPanel Controls => controls != null && controls.IsOpen ? controls : null;

    /// <summary>Whether the selector is on the row that opens the Controls panel</summary>
    internal bool OnControlsRow => book != null && book.Selected == controlsRow;

    // The Controls panel, as a pause menu opens it, for whoever works this menu. The page behind it hides while it's up
    void OpenControls()
    {
        if (Owner == null || pageObjects.Count == 0)
            return;
        if (controls == null)
            controls = ControlsPanel.Build((RectTransform)pageObjects[0].transform.parent, null);
        PauseMenu.OpenControlsFor(controls, Owner);
        pageObjects[book.Page].SetActive(false);
        if (selector != null)
            selector.SetActive(false);
    }

    void AfterControls()
    {
        if (selector != null)
            selector.SetActive(true);
        ShowPage();
    }

    /// <summary>The code-built rows on a page, GENERAL being 0</summary>
    internal IReadOnlyList<OptionRow> RowsOn(int page) => page >= 0 && page < pageRows.Count ? pageRows[page] : new List<OptionRow>();

    private void Start()
    {
        soundManager = SoundManager.Instance;
        LoadOptions();
        BuildPages();
    }

    // GENERAL, DISPLAY, AUDIO, ACCESSIBILITY and CONTROLS: rows at the drawn rows' spacing, in the screen's font. The
    // scene's drawn rows (Music and Effects sliders, Fullscreen) stay hidden: their rows are built here, GENERAL's too
    void BuildPages()
    {
        if (selectorObjects == null || selectorObjects.Length == 0 || !(selectorObjects[0].transform is RectTransform firstRow)
            || !(selectorObjects[selectorObjects.Length - 1].transform is RectTransform lastRow)
            || !(firstRow.parent is RectTransform positions) || !(positions.parent is RectTransform screen))
            return;

        OptionSetting language = LanguageSetting();
        book = new OptionsBook(
            OptionsPage.Keyed("options.page.general", language, UnitsSetting(), SplitScreenSetting(), ButtonPromptsSetting(), PlayerNamesSetting(), PauseOnFocusSetting()),
            OptionsPage.Keyed("options.page.display", FullscreenSetting(), ResolutionSetting(), FullscreenStyleSetting(), VSyncSetting(), FrameCapSetting(), QualitySetting()),
            OptionsPage.Keyed("options.page.audio", MusicSetting(), EffectsSetting(), BackgroundSetting()),
            OptionsPage.Keyed("options.page.accessibility", ReduceMotionSetting(), RumbleSetting(), ColourblindSetting(), TextSizeSetting()),
            OptionsPage.Keyed("pause.controls", controlsRow = new OptionSetting("options.controls.open", new[] { 0 }, choice => ">", 0) { LabelKey = "options.controls.open" }));

        TMP_Text style = positions.GetComponentInChildren<TMP_Text>(true);
        float rowX = lastRow.anchoredPosition.x;
        float topY = firstRow.anchoredPosition.y + ROWS_UP; // the smaller logo leaves room higher up
        for (int page = 0; page < book.Pages.Count; page++)
        {
            GameObject holder = new GameObject("Page " + book.Pages[page].Name, typeof(RectTransform));
            RectTransform rect = holder.GetComponent<RectTransform>();
            rect.SetParent(screen, false);
            rect.anchorMin = positions.anchorMin;
            rect.anchorMax = positions.anchorMax;
            rect.pivot = positions.pivot;
            rect.sizeDelta = positions.sizeDelta;
            rect.anchoredPosition = positions.anchoredPosition;

            List<OptionRow> rowsHere = new List<OptionRow>();
            IReadOnlyList<OptionSetting> settings = book.Pages[page].Settings;
            for (int i = 0; i < settings.Count; i++)
            {
                OptionRow row = OptionRow.Create(rect, style, settings[i], new Vector2(rowX, topY - i * RowSpacing(settings.Count)));
                if (settings[i] == language)
                    LanguageFlag.Create((RectTransform)row.transform, new Vector2(0.5f, 0.5f), new Vector2(FLAG_X, 0f), FLAG_HEIGHT);
                rowsHere.Add(row);
            }
            OptionRow.AlignColumn(rowsHere);
            pageRows.Add(rowsHere);
            pageObjects.Add(holder);
            holder.SetActive(page == 0);
        }

        HideDrawnRows(positions, screen);
        prompt = DisplayKeepPrompt.Create(screen, style);
        prompt.Kept += OnDisplayKept;
        prompt.Reverted += OnDisplayReverted;

        string[] names = new string[book.Pages.Count];
        for (int i = 0; i < names.Length; i++)
            names[i] = book.Pages[i].Name;
        header = OptionsPageHeader.Create(screen, style, names, HEADER_BELOW_TOP, HEADER_RIGHT);
        Loc.Changed += OnLanguage;
    }

    // A page's row gap: the drawn spacing, closed up on a page with more rows than fit, so its last row
    // ends where the FIT_ROWS'th would and never goes below the screen
    internal const int FIT_ROWS = 7;
    internal const float ROWS_UP = 140f; // the built rows start this far above the drawn first row, under the smaller logo
    internal static float RowSpacing(int rows)
    {
        return rows <= FIT_ROWS ? ResolutionRow.ROW_SPACING : ResolutionRow.ROW_SPACING * (FIT_ROWS - 1) / (rows - 1);
    }

    // The scene's drawn rows and sliders: the built pages replace them
    void HideDrawnRows(RectTransform positions, RectTransform screen)
    {
        positions.gameObject.SetActive(false);
        foreach (GameObject slider in new[] { bgmSelector, sfxSelector })
        {
            if (slider == null)
                continue;
            slider.SetActive(false);
            Transform holder = slider.transform.parent;
            if (holder != null && holder != screen && holder != positions)
                holder.gameObject.SetActive(false);
        }
    }

    // The language changed: the page names and every built row show it
    void OnLanguage()
    {
        if (book == null)
            return;
        string[] names = new string[book.Pages.Count];
        for (int i = 0; i < names.Length; i++)
            names[i] = book.Pages[i].Name;
        if (header != null)
            header.Rename(names);
        foreach (List<OptionRow> rowsHere in pageRows)
        {
            foreach (OptionRow row in rowsHere)
                row.Refresh();
            OptionRow.AlignColumn(rowsHere); // a translation's labels can be far longer
        }
    }

    void OnDestroy()
    {
        Loc.Changed -= OnLanguage;
    }

    // GENERAL's LANGUAGE row, with the flag of the language spoken: left and right change the game's language at once,
    // saved at once (docs/superpowers/specs/2026-10-24-localization-design.md)
    OptionSetting LanguageSetting()
    {
        int[] languages = new int[LocaleCodes.All.Length];
        for (int i = 0; i < languages.Length; i++)
            languages[i] = i;
        OptionSetting setting = new OptionSetting("LANGUAGE", languages, i => LanguageRules.Name(LocaleCodes.All[i]),
            Mathf.Max(0, System.Array.IndexOf(LocaleCodes.All, Loc.Language))) { LabelKey = "options.language" };
        setting.Changed += i =>
        {
            current.language = LocaleCodes.All[i];
            Loc.SetLanguage(current.language);
        };
        return setting;
    }

    // DISPLAY's FULLSCREEN and RESOLUTION: stepping only changes what they show, with A to apply it. A change that
    // applied on every step could be spammed into breaking the window (playtest, 2026-12-12)
    string WaitingForA(bool waiting)
    {
        return waiting ? "   " + Loc.Get("options.resolution.apply", GlyphRules.HintName("south")) : "";
    }

    OptionSetting FullscreenSetting()
    {
        appliedFullscreen = current.fullscreenPosition;
        fullscreenSetting = new OptionSetting("FULLSCREEN", new[] { 0, 1 },
            choice => Loc.Get(choice == 1 ? "word.on" : "word.off") + WaitingForA(choice != appliedFullscreen), appliedFullscreen) { LabelKey = "word.fullscreen" };
        return fullscreenSetting;
    }

    OptionSetting ResolutionSetting()
    {
        List<ScreenSize> listed = new List<ScreenSize>();
        foreach (Resolution resolution in Screen.resolutions)
            listed.Add(new ScreenSize(resolution.width, resolution.height));
        ScreenSize now = new ScreenSize(Screen.width, Screen.height);
        sizes = ResolutionRules.Choices(listed);
        if (sizes.Count == 0)
            sizes.Add(now);
        appliedSize = ResolutionRules.StartIndex(sizes, new ScreenSize(current.width, current.height), now);

        int[] indexes = new int[sizes.Count];
        for (int i = 0; i < indexes.Length; i++)
            indexes[i] = i;
        resolutionSetting = new OptionSetting("RESOLUTION", indexes, index => ResolutionRules.Label(sizes[index], index != appliedSize), appliedSize)
        { LabelKey = "options.resolution" };
        return resolutionSetting;
    }

    OptionSetting FullscreenStyleSetting()
    {
        OptionSetting setting = OptionSetting.KeyedToggle("options.fullscreenstyle", "options.borderless", "options.exclusive", current.exclusiveFullscreen);
        // windowed: no fullscreen to style. Off Windows always borderless (DisplayRules.ExclusiveWorks)
        setting.Dimmed = () => current.fullscreenPosition == 0 || !DisplayRules.ExclusiveWorks;
        setting.Changed += value => { current.exclusiveFullscreen = value; DisplaySettings.Apply(current); };
        return setting;
    }

    OptionSetting VSyncSetting()
    {
        OptionSetting setting = OptionSetting.KeyedToggle("options.vsync", "word.off", "word.on", current.vsync);
        setting.Changed += value => { current.vsync = value; DisplaySettings.Apply(current); };
        return setting;
    }

    OptionSetting FrameCapSetting()
    {
        OptionSetting setting = new OptionSetting("FRAME CAP", FRAME_CAPS, cap => cap == 0 ? Loc.Get("word.off") : cap.ToString(), current.frameCap) { LabelKey = "options.framecap" };
        setting.Dimmed = () => current.vsync == 1; // the cap only applies with VSync off (docs/controls.md)
        setting.Changed += value => { current.frameCap = value; DisplaySettings.Apply(current); };
        return setting;
    }

    OptionSetting QualitySetting()
    {
        int[] levels = new int[GraphicsQuality.LEVEL_COUNT];
        for (int i = 0; i < levels.Length; i++)
            levels[i] = i;
        OptionSetting setting = OptionSetting.Keyed("options.quality", levels, level => "options.quality." + GraphicsQuality.LevelNames[level].ToLowerInvariant(), qualityPosition);
        setting.Changed += value => { qualityPosition = value; GraphicsQuality.Apply(value); };
        return setting;
    }

    OptionSetting SplitScreenSetting()
    {
        string[] words = { "options.split.boxed", "options.split.stacked", "options.split.sidebyside" };
        OptionSetting setting = OptionSetting.Keyed("options.split", new[] { 0, 1, 2 }, layout => words[layout], current.splitLayout);
        setting.Changed += value =>
        {
            current.splitLayout = value;
            SplitScreenLayout.TwoPlayers = (SplitLayout)value;
            if (PlayerInstantiate.Instance != null)
                PlayerInstantiate.Instance.RefreshCameraRects();
        };
        return setting;
    }

    // GENERAL's BUTTON PROMPTS: AUTO follows the device in use; XBOX and PLAYSTATION show that pad's art for every pad; KEYBOARD
    // shows keys everywhere. Every prompt on screen shows its art again at once (GlyphRules.ModeChanged)
    OptionSetting ButtonPromptsSetting()
    {
        string[] words = { "options.prompts.auto", "options.prompts.xbox", "options.prompts.playstation", "options.prompts.keyboard" };
        OptionSetting setting = OptionSetting.Keyed("options.prompts", new[] { 0, 1, 2, 3 }, mode => words[mode], current.promptMode);
        setting.Changed += value => { current.promptMode = value; GlyphRules.Mode = (PromptMode)value; };
        return setting;
    }

    // GENERAL's PLAYER NAMES: off hides the Steam picture over remote ghosts and the highlight reel's name tags
    OptionSetting PlayerNamesSetting()
    {
        OptionSetting setting = OptionSetting.KeyedToggle("options.playernames", "word.off", "word.on", current.playerNames);
        setting.Changed += value => { current.playerNames = value; PlayerNames.Floating = value == 1; };
        return setting;
    }

    // GENERAL's PAUSE ON FOCUS LOSS: on, an offline match pauses when the window loses focus (PauseOnFocusLoss)
    OptionSetting PauseOnFocusSetting()
    {
        OptionSetting setting = OptionSetting.KeyedToggle("options.pausefocus", "word.off", "word.on", current.pauseOnFocusLoss);
        setting.Changed += value => { current.pauseOnFocusLoss = value; PauseOnFocusLoss.Enabled = value == 1; };
        return setting;
    }

    // Music and Effects, at the drawn sliders' steps (volumeValues), shown as a share of the loudest
    OptionSetting MusicSetting()
    {
        int[] steps = VolumeChoices(volumeValues.Length);
        OptionSetting setting = new OptionSetting("MUSIC", steps, VolumeWords, Nearest(steps, bgmPosition)) { LabelKey = "options.music" };
        setting.Changed += value => { bgmPosition = value; bgmValue = volumeValues[value]; soundManager.SetMusic(bgmValue); };
        return setting;
    }

    OptionSetting EffectsSetting()
    {
        int[] steps = VolumeChoices(volumeValues.Length);
        OptionSetting setting = new OptionSetting("EFFECTS", steps, VolumeWords, Nearest(steps, sfxPosition)) { LabelKey = "options.effects" };
        setting.Changed += value => { sfxPosition = value; sfxValue = volumeValues[value]; soundManager.SetSFX(sfxValue); };
        return setting;
    }

    /// <summary>
    /// The slider positions the Music and Effects rows step through: 0% to 100% in tens. The drawn sliders had 12
    /// positions, so every position stepped about 9% (playtest, 2026-10-31); the rows skip the ones between the tens
    /// </summary>
    public static int[] VolumeChoices(int positions)
    {
        if (positions < 2)
            return new[] { 0 };
        int[] choices = new int[VOLUME_STEPS + 1];
        for (int step = 0; step <= VOLUME_STEPS; step++)
            choices[step] = Mathf.RoundToInt((float)step * (positions - 1) / VOLUME_STEPS);
        return choices;
    }

    /// <summary>A slider position as the rows show it: its step's tens ("40%")</summary>
    public static string VolumePercent(int position, int positions)
    {
        if (positions < 2)
            return "100%";
        return Mathf.RoundToInt((float)position * VOLUME_STEPS / (positions - 1)) * (100 / VOLUME_STEPS) + "%";
    }

    /// <summary>The choice nearest a position (one saved before the rows stepped in tens)</summary>
    public static int Nearest(int[] choices, int position)
    {
        int best = choices[0];
        foreach (int choice in choices)
        {
            if (Mathf.Abs(choice - position) < Mathf.Abs(best - position))
                best = choice;
        }
        return best;
    }

    const int VOLUME_STEPS = 10;

    string VolumeWords(int position)
    {
        return VolumePercent(position, volumeValues.Length);
    }

    OptionSetting BackgroundSetting()
    {
        OptionSetting setting = OptionSetting.Keyed("options.background", new[] { 1, 0 }, mute => mute == 1 ? "options.background.mute" : "options.background.keep", current.backgroundMute);
        setting.Changed += value => { current.backgroundMute = value; ApplyVolume(); };
        return setting;
    }

    OptionSetting UnitsSetting()
    {
        OptionSetting setting = OptionSetting.Keyed("options.units", new[] { 0, 1 }, imperial => imperial == 1 ? "options.units.imperial" : "options.units.metric", current.units);
        setting.Changed += value => { current.units = value; Units.Imperial = value == 1; };
        return setting;
    }

    OptionSetting ReduceMotionSetting()
    {
        OptionSetting setting = OptionSetting.KeyedToggle("options.reducemotion", "word.off", "word.on", current.reduceMotion);
        setting.Changed += value => { current.reduceMotion = value; Comfort.ReduceMotion = value == 1; };
        return setting;
    }

    // OFF, LOW, NORMAL, STRONG (HapticRules.Factor). Saved as two lines: rumble (on or off, which older builds read) and
    // its strength. A new strength gives a short pulse on the pad of whoever changed it
    OptionSetting RumbleSetting()
    {
        int[] levels = { (int)RumbleLevel.Off, (int)RumbleLevel.Low, (int)RumbleLevel.Normal, (int)RumbleLevel.Strong };
        RumbleLevel saved = HapticRules.LevelFromSaved(current.rumble, current.rumbleStrength);
        OptionSetting setting = OptionSetting.Keyed("options.rumble", levels, level => HapticRules.LevelKey((RumbleLevel)level), (int)saved);
        setting.Changed += value =>
        {
            RumbleLevel level = (RumbleLevel)value;
            current.rumble = HapticRules.SavedRumble(level);
            current.rumbleStrength = HapticRules.SavedStrength(level, current.rumbleStrength);
            Comfort.Level = level;
            if (level == RumbleLevel.Off)
                Haptics.StopAll(); // a held rumble stops now
            else if (Owner != null)
                Haptics.Sample(Owner.GetDevice<UnityEngine.InputSystem.Gamepad>());
        };
        return setting;
    }

    OptionSetting ColourblindSetting()
    {
        OptionSetting setting = OptionSetting.KeyedToggle("options.colourblind", "word.off", "word.on", current.colourblind);
        setting.Changed += value => { current.colourblind = value; Colourblind.On = value == 1; };
        return setting;
    }

    OptionSetting TextSizeSetting()
    {
        int[] scales = new int[TextSize.SCALES.Length];
        for (int i = 0; i < scales.Length; i++)
            scales[i] = i;
        OptionSetting setting = new OptionSetting("TEXT SIZE", scales, TextSize.Label, current.textSize) { LabelKey = "options.textsize" };
        setting.Changed += value =>
        {
            current.textSize = value;
            TextSize.Set(value);
            foreach (List<OptionRow> rows in pageRows)
                OptionRow.AlignColumn(rows); // the labels' room, measured again at the new size
        };
        return setting;
    }

    // There is no Master row any more (playtest, 2026-12-12: just Music and Effects): the listener stays at full, and a
    // master saved by an older build is ignored
    void ApplyVolume()
    {
        AudioVolume.Set(GameSettings.MAX_MASTER_POSITION, current.backgroundMute == 1);
    }

    ///<summary>
    /// LB / RB (F / R): the previous or next page, round from the last to the first
    ///</summary>
    public void TurnPage(bool right)
    {
        if (book == null || Controls != null || PromptUp)
            return;
        book.TurnPage(right);
        ShowPage();
    }

    // The page turned to: its rows shown, the others hidden, the selector on its top row
    void ShowPage()
    {
        for (int i = 0; i < pageObjects.Count; i++)
            pageObjects[i].SetActive(book.Page == i);
        if (header != null)
            header.Show(book.Page);

        RefreshRows();
        MoveSelectorTo(pageRows[book.Page][book.Row].transform);
    }

    // A row changed: every row on the page shows its value (one can dim another, as VSync does Frame cap)
    void RefreshRows()
    {
        if (book == null)
            return;
        foreach (OptionRow row in pageRows[book.Page])
            row.Refresh();
        OptionRow.AlignColumn(pageRows[book.Page]);
    }

    // The mouse (MouseMenus): the page's rows, the width of the screen each (the values sit far right of the labels). A
    // click on a row steps its value towards the click; on the Fullscreen or Resolution value it applies it, as A does.
    // With the keep prompt up, its two buttons are the rows
    IReadOnlyList<RectTransform> IMouseMenu.MouseRows
    {
        get
        {
            List<RectTransform> list = new List<RectTransform>();
            if (Controls != null)
                return list; // as in a pause menu: the panel's for the pad and keyboard
            if (PromptUp)
            {
                list.Add(prompt.KeepRect);
                list.Add(prompt.RevertRect);
            }
            else if (book != null)
                foreach (OptionRow row in pageRows[book.Page])
                    list.Add((RectTransform)row.transform);
            return list;
        }
    }

    int IMouseMenu.MouseSelected => PromptUp ? prompt.Choice : book != null ? book.Row : 0;
    bool IMouseMenu.MouseRowsSpanTheScreen => !PromptUp;
    Camera IMouseMenu.MouseCamera => null;

    void IMouseMenu.MouseSelect(int row)
    {
        if (PromptUp)
        {
            prompt.Pick(row);
            return;
        }
        if (book == null)
            return;
        book.Select(row);
        MoveSelectorTo(pageRows[book.Page][book.Row].transform);
    }

    void IMouseMenu.MouseClick(int row, Vector2 point, Camera camera)
    {
        if (PromptUp)
        {
            prompt.Pick(row);
            prompt.Confirm();
            return;
        }
        if (book == null)
            return;
        if (OnControlsRow)
        {
            OpenControls();
            return;
        }

        float valueX = RectTransformUtility.WorldToScreenPoint(camera, pageRows[book.Page][book.Row].Value.transform.position).x;

        // The Fullscreen and Resolution values: a click on it applies it, either side of it steps
        if (book.Selected == fullscreenSetting || book.Selected == resolutionSetting)
        {
            int zone = MouseMenuRules.Zone(point.x, valueX);
            if (zone == 0)
                Confirm();
            else
                ScrollMenuLeftRight(zone > 0);
            return;
        }

        // A built row: a step towards the click
        ScrollMenuLeftRight(MouseMenuRules.StepsRight(point.x, valueX));
    }

    void IMouseMenu.MouseBack()
    {
        ExitMenu();
    }

    // The canvas opens from scale 0, where a world-space move puts the arrow nowhere (it stayed at the scene's old first row
    // until a page turn, 2026-12-13): once it has size, the arrow follows the picked row
    void LateUpdate()
    {
        if (book == null || selector == null || !selector.activeInHierarchy || pageRows == null || book.Page >= pageRows.Count)
            return;
        if (Mathf.Approximately(selector.transform.lossyScale.y, 0f))
            return;
        var rows = pageRows[book.Page];
        if (book.Row < rows.Count)
            MoveSelectorTo(rows[book.Row].transform);
    }

    void MoveSelectorTo(Transform row)
    {
        // Local when they share a parent: the canvas opens from scale 0, where world heights all collapse to its centre and the
        // arrow stayed between rows until a page turn (2026-12-13)
        if (selector.transform.parent == row.parent)
        {
            Vector3 local = selector.transform.localPosition;
            selector.transform.localPosition = new Vector3(local.x, row.localPosition.y, local.z);
        }
        else
            selector.transform.position = new Vector3(selector.transform.position.x, row.position.y, selector.transform.position.z);
    }

    ///<summary>
    /// A in Options: on the Fullscreen or Resolution row, applies what they show and asks to keep it; with the prompt up,
    /// does what its button says
    ///</summary>
    public void Confirm()
    {
        if (PromptUp)
        {
            prompt.Confirm();
            return;
        }
        if (Controls != null)
        {
            controls.Confirm();
            return;
        }
        if (OnControlsRow)
        {
            OpenControls();
            return;
        }

        if (book != null && (book.Selected == fullscreenSetting || book.Selected == resolutionSetting))
            ApplyDisplayChange();
    }

    /// <summary>
    /// Applies the Fullscreen and Resolution rows' picks, then asks "Keep these settings?" (back to the old ones if not
    /// answered in ten seconds). Does nothing if neither row shows a new pick, the prompt is already up, or a change was
    /// made in the last half second (the window is still settling)
    /// </summary>
    internal bool ApplyDisplayChange()
    {
        if (prompt == null || PromptUp || fullscreenSetting == null || resolutionSetting == null)
            return false;
        if (!DisplayKeepRules.Settled(Time.unscaledTime, lastDisplayApply))
            return false;
        if (fullscreenSetting.Value == appliedFullscreen && resolutionSetting.Value == appliedSize)
            return false;

        undoFullscreen = appliedFullscreen;
        undoSize = appliedSize;
        // No size saved yet (a first run): the window's own size, or Revert would bring the default 1280x720 instead
        undoWidth = current.width > 0 ? current.width : Screen.width;
        undoHeight = current.height > 0 ? current.height : Screen.height;

        appliedFullscreen = fullscreenSetting.Value;
        appliedSize = resolutionSetting.Value;
        fullscreenPosition = appliedFullscreen;
        current.fullscreenPosition = appliedFullscreen;
        current.width = sizes[appliedSize].Width;
        current.height = sizes[appliedSize].Height;
        DisplaySettings.Apply(current, true);
        lastDisplayApply = Time.unscaledTime;

        if (selector != null)
            selector.SetActive(false);
        RefreshRows();
        prompt.Open();
        return true;
    }

    // KEEP: the new settings are saved
    void OnDisplayKept()
    {
        if (selector != null)
            selector.SetActive(true);
        lastDisplayApply = Time.unscaledTime;
        SaveOptions();
        RefreshRows();
    }

    // REVERT, B, or the countdown ran out: the old size and mode come back
    void OnDisplayReverted()
    {
        if (selector != null)
            selector.SetActive(true);
        appliedFullscreen = undoFullscreen;
        appliedSize = undoSize;
        fullscreenPosition = appliedFullscreen;
        current.fullscreenPosition = appliedFullscreen;
        current.width = undoWidth;
        current.height = undoHeight;
        fullscreenSetting.SetValue(appliedFullscreen);
        resolutionSetting.SetValue(appliedSize);
        DisplaySettings.Apply(current, true);
        lastDisplayApply = Time.unscaledTime;
        RefreshRows();
    }

    // Picks that were never applied with A aren't kept: the rows show what's applied again
    void DropUnappliedPicks()
    {
        if (fullscreenSetting == null || resolutionSetting == null)
            return;
        fullscreenSetting.SetValue(appliedFullscreen);
        resolutionSetting.SetValue(appliedSize);
    }

    string SettingsFilePath => Path.Combine(Application.persistentDataPath, SETTINGS_FILE_NAME);

    ///<summary>
    /// Saves the game's option settings
    ///</summary>
    public void SaveOptions()
    {
        // Keeps the display keys this menu has no rows for yet (DisplaySettings)
        current = (current ?? new GameSettings(bgmPosition, sfxPosition, fullscreenPosition, qualityPosition))
            .WithMenuPositions(bgmPosition, sfxPosition, fullscreenPosition, qualityPosition);
        // Hints are earned in a match and saved by Hints itself: never write back an older mask
        current.hintsSeen = Hints.Seen;
        // The online match count is earned in a match and saved by BoostPrompts itself: never write back an older count
        current.onlineMatches = BoostPrompts.OnlineMatches;

        try
        {
            File.WriteAllText(SettingsFilePath, current.ToText());
        }
        catch (Exception e) // a full disk or read-only folder shouldn't break the menu
        {
            Debug.LogWarning($"Could not save settings to {SettingsFilePath}: {e.Message}");
        }
    }

    ///<summary>
    /// Loads the game's option settings
    ///</summary>
    public void LoadOptions()
    {
        // The values set in the inspector are the defaults
        GameSettings settings = new GameSettings(bgmPosition, sfxPosition, fullscreenPosition, GraphicsQuality.DefaultLevel(SteamManager.IsSteamDeck));

        try
        {
            if (File.Exists(SettingsFilePath))
                settings = GameSettings.Parse(File.ReadAllText(SettingsFilePath), settings);
        }
        catch (Exception e) // an unreadable file falls back to the defaults
        {
            Debug.LogWarning($"Could not load settings from {SettingsFilePath}: {e.Message}");
        }

        // No Master row any more: a low master saved by an older build must not leave the game quiet
        settings.masterPosition = GameSettings.MAX_MASTER_POSITION;

        current = settings;
        bgmPosition = settings.bgmPosition;
        sfxPosition = settings.sfxPosition;
        fullscreenPosition = settings.fullscreenPosition;
        qualityPosition = settings.qualityLevel;

        // Loads values as either loaded values or defualt values
        bgmValue = volumeValues[bgmPosition];
        soundManager.SetMusic(bgmValue);

        sfxValue = volumeValues[sfxPosition];
        soundManager.SetSFX(sfxValue);

        UpdateFullscreen(fullscreenPosition);

        GraphicsQuality.Apply(qualityPosition);

        // The Options pages' settings
        SplitScreenLayout.TwoPlayers = (SplitLayout)settings.splitLayout;
        AudioVolume.Set(GameSettings.MAX_MASTER_POSITION, settings.backgroundMute == 1);
        Comfort.ReduceMotion = settings.reduceMotion == 1;
        Comfort.Level = HapticRules.LevelFromSaved(settings.rumble, settings.rumbleStrength);
        Colourblind.On = settings.colourblind == 1;
        TextSize.Set(settings.textSize);
        Units.Imperial = settings.units == 1;
        GlyphRules.Mode = (PromptMode)settings.promptMode;
        PlayerNames.Floating = settings.playerNames == 1;
        PauseOnFocusLoss.Enabled = settings.pauseOnFocusLoss == 1;
        HouseRules.LoadSaved(settings);
        Hints.Seen = settings.hintsSeen;
        BoostPrompts.OnlineMatches = settings.onlineMatches;

        // The language: the one picked here before, else Steam's, else the PC's, else English (LanguageRules)
        Loc.SetLanguage(LanguageRules.Pick(settings.language, SteamNames.Language(), Application.systemLanguage));
    }

    ///<summary>
    /// MATCH RULES changed (RulesPanel): kept in settings.cfg at once
    ///</summary>
    public void SetRules(HouseRules rules)
    {
        if (current == null)
            current = new GameSettings(bgmPosition, sfxPosition, fullscreenPosition, qualityPosition);
        rules.Into(current);
        SaveOptions();
    }

    ///<summary>
    /// Options is opening: the rows show what's set now
    ///</summary>
    public void UpdateSelectors()
    {
        DropUnappliedPicks();
        RefreshRows();
    }

    ///<summary>
    /// Main method which allows users to scroll up/ down
    ///</summary>
    public void ScrollMenuUpDown(bool direction)
    {
        if (PromptUp)
        {
            prompt.Move();
            return;
        }
        if (Controls != null)
        {
            controls.Move(direction);
            return;
        }

        if (book == null)
            return;
        book.Move(direction);
        MoveSelectorTo(pageRows[book.Page][book.Row].transform);
    }

    ///<summary>
    /// Main method which allows users to scroll
    ///</summary>
    public void ScrollMenuLeftRight(bool direction)
    {
        if (PromptUp)
        {
            prompt.Move();
            return;
        }
        if (Controls != null || book == null)
            return;

        // Saved at once: Options can be left other ways than B (an invite accepted), or the game quit from it. The
        // Fullscreen and Resolution rows only change what they show: A applies it
        if (book.Step(direction))
        {
            RefreshRows();
            SaveOptions();
        }
    }

    ///<summary>
    /// Exits the options of the main menu
    ///</summary>
    public void ExitMenu()
    {
        // B with the keep prompt up goes back to the old screen settings, and stays in Options
        if (PromptUp)
        {
            prompt.Cancel();
            return;
        }

        // B with the Controls panel up is its own Back; once it closes, the page shows again
        if (Controls != null)
        {
            controls.Back();
            if (!controls.IsOpen)
                AfterControls();
            return;
        }

        // A size or mode picked without A isn't kept
        DropUnappliedPicks();
        SaveOptions();

        // Options opens on GENERAL next time
        if (book != null)
        {
            book.Reset();
            ShowPage();
        }

        menu.SwapToMainMenu();
    }

    /// <summary>
    /// Switches windowed (0) or fullscreen (1), applying the rest of the display settings with it: size, exclusive or
    /// borderless, VSync and the frame cap (DisplaySettings)
    /// </summary>
    public void UpdateFullscreen(int fullscreenValue)
    {
        if (current == null)
            current = new GameSettings(bgmPosition, sfxPosition, fullscreenValue, qualityPosition);
        current.fullscreenPosition = fullscreenValue;

        DisplaySettings.Apply(current);
    }
}
