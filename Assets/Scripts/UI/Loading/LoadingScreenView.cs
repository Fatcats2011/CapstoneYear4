using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The live loading screen, built in code on the loading world canvas (filmed to a render texture and shown through the
/// wipe): the mode's name and win line, the modifier badges, three rule tiles, the controls picture, the player
/// strip, the online countdown bar and the tip line (docs/superpowers/specs/2026-12-19-loading-screens-design.md, Screen 1).
/// It only draws: LoadingContent says what the page says, TipCycle which tip, ControlsPictureRules which picture,
/// LoadingTiming how full the bar is. The canvas's old painted picture and leaderboard are hidden while it shows and put
/// back when it clears (OldLoadingPieces). Its clocks (arrivals, tips, the picture's switch) start once the wipe has
/// covered, so nothing plays unseen. Unscaled time throughout
/// </summary>
public sealed class LoadingScreenView : MonoBehaviour
{
    // The old picture's frame on the canvas: what the loading camera films
    static readonly Vector2 FRAME = new Vector2(1920f, 1080f);
    const float EDGE = 60f, BORDER = 10f;
    const float MIDDLE_TOP = 240f, MIDDLE_HEIGHT = 510f, TILES_WIDTH = 560f, TILE_HEIGHT = 154f, TILE_STEP = 178f, TILE_LINE_HEIGHT = 100f; // a line box holds two lines at the full size, no room for a third
    const float PICTURE_LEFT = 660f, STRIP_TOP = 772f, STRIP_HEIGHT = 142f;
    const float WIN_TOP = 158f; // clear of the name above it: the marks drawn over its capitals (Ő, Ű) rise well above the letters
    const float BOARD_ONLY_WIDTH = 1300f; // the leaderboard alone, centred: a name stays near its money
    const float BAR_TOP = 938f, BAR_WIDTH = 1000f, BAR_HEIGHT = 14f, TIP_TOP = 966f, TIP_HEIGHT = 60f, TIP_WIDTH = 1100f, TIP_PREFIX = 170f;
    const float ARRIVE_SECONDS = 0.25f, TILE_STAGGER = 0.12f, TILE_SLIDE = 80f, TIP_FADE = 0.25f;
    const string LOGO = "Loading/Logo", BACKGROUND = "Loading/Background";
    /// <summary>
    /// How far in from the page's edges every word stays: the backdrop's slime edge reaches 40 px in at its deepest
    /// (tools/loading-controls-art.py, SLIME_DEEPEST) and has a soft rim
    /// </summary>
    internal const float SAFE = 46f;
    const float BADGES_TOP = 50f;
    const float TITLE_WIDTH = 1040f, TITLE_NARROWEST = 480f, HEADER_GAP = 40f; // the name and win line's boxes; the least room they keep beside the badges; the gap between them and a badge row

    static readonly Color GREEN = new Color(0.094f, 0.878f, 0.549f);
    static readonly Color PURPLE = new Color(0.416f, 0.122f, 0.753f);
    static readonly Color DARK = new Color(0.165f, 0.051f, 0.333f);
    static readonly Color SHADE = new Color(0.078f, 0.024f, 0.176f, 0.6f);

    // A tile's icon (Resources/Loading/Icons) by its line's key
    static readonly Dictionary<string, string> TILE_ICONS = new Dictionary<string, string>
    {
        { "loading.tile.standard.1", "package" }, { "loading.tile.standard.2", "gold" },
        { "loading.tile.standard.3", "steal" }, { "loading.tile.standard.nosteals", "gold" },
        { "loading.tile.goldrush.1", "gold" }, { "loading.tile.goldrush.2", "gold" }, { "loading.tile.goldrush.3", "clock" },
        { "loading.tile.kingscrown.1", "crown" }, { "loading.tile.kingscrown.2", "points" }, { "loading.tile.kingscrown.3", "steal" },
        { "loading.tile.infection.1", "infected" }, { "loading.tile.infection.2", "infected" }, { "loading.tile.infection.3", "points" },
        { "loading.tile.hotpotato.1", "potato" }, { "loading.tile.hotpotato.2", "steal" }, { "loading.tile.hotpotato.3", "clock" },
        { "loading.golden.tile.1", "package" }, { "loading.golden.tile.2", "gold" },
        { "loading.golden.tile.3", "steal" }, { "loading.golden.tile.nosteals", "gold" },
    };

    sealed class Tile
    {
        public RectTransform Rect;
        public CanvasGroup Group;
        public Image Icon;
        public TMP_Text Number, Line;
        public Vector2 Rest;
    }

    RectTransform root, strip, barFill;
    GameObject content, logo, bar, tipRow;
    CanvasGroup header, pictureGroup, tipGroup, stripGroup, leaderboardGroup;
    PlayerStrip players;
    LoadingLeaderboard leaderboard;
    RectTransform leaderboardArea;
    TMP_Text title, win, tipPrefix, tip;
    ControlsPicture picture;
    readonly List<Tile> tiles = new List<Tile>();
    LoadingBadges badges;
    OldLoadingPieces old;
    readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();
    bool ticking, started, rematch, golden;
    float open, shown, tipAge;
    TipCycle tips;
    LoadingLine[] tipLines = new LoadingLine[0];

    /// <summary>
    /// Unscaled seconds since the cover finished (0 while covering): the scene loader's, which SceneManager sets. Unset, the
    /// page counts as covered from its first step (tests)
    /// </summary>
    internal Func<float> SecondsCovered;

    /// <summary>The view on a loading canvas: built the first time; hides the old picture and leaderboard</summary>
    public static LoadingScreenView On(Canvas loadingCanvas)
    {
        LoadingScreenView view = loadingCanvas.GetComponentInChildren<LoadingScreenView>(true);
        if (view == null)
        {
            RectTransform page = new GameObject("Loading Page", typeof(RectTransform)).GetComponent<RectTransform>();
            page.SetParent(loadingCanvas.transform, false);
            page.SetAsFirstSibling(); // the ready press's objects draw over it
            view = page.gameObject.AddComponent<LoadingScreenView>();
            view.old = new OldLoadingPieces(loadingCanvas.transform, page);
            view.Build(page);
        }
        view.old.Hide();
        return view;
    }

    /// <summary>Tests only: runs inside Guarded after the view is built, so a test can make the page's code throw</summary>
    internal static Action TestFault;

    /// <summary>
    /// Runs a page's code on the canvas's view; if it throws (or the view cannot be built) the exception is logged and the
    /// screen falls back to the old picture and leaderboard, so the scene load behind it always goes on
    /// </summary>
    public static void Guarded(Canvas loadingCanvas, Action<LoadingScreenView> show)
    {
        LoadingScreenView view = null;
        try
        {
            view = On(loadingCanvas);
            TestFault?.Invoke();
            show(view);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            RestoreOld(view != null ? view : Existing(loadingCanvas));
        }
    }

    /// <summary>The page hidden and the canvas's old pieces back, whatever state the page is in (never throws)</summary>
    public static void RestoreOld(LoadingScreenView view)
    {
        if (view == null)
            return;
        try { view.ticking = false; view.root.gameObject.SetActive(false); } catch (Exception) { }
        try { view.old.Restore(); } catch (Exception) { }
    }

    /// <summary>The view already on a loading canvas, or null: clearing never builds one</summary>
    public static LoadingScreenView Existing(Canvas loadingCanvas)
    {
        return loadingCanvas.GetComponentInChildren<LoadingScreenView>(true);
    }

    /// <summary>The page before a match</summary>
    public void ShowPreMatch(LoadingPage page, PlayerRoster roster, bool online, bool rematch)
    {
        Open(true);
        this.rematch = rematch;
        SetGolden(false);
        Fill(page);

        picture.Show(LocalPlayers(roster), online);
        players.Show(roster, online);
        bar.SetActive(online && !rematch);
        Animate();
    }

    /// <summary>
    /// The page before the golden round: the three rule tiles and a leaderboard of the players (place, ghost, colour, name,
    /// seat label, money) in the controls picture's place, then the player strip's ready prompt and the online bar as before
    /// a match. A page with no golden round (LeaderboardOnly) has no tiles, no player strip and so no ready prompt; the
    /// leaderboard stands alone in the middle
    /// </summary>
    public void ShowGolden(LoadingPage page, List<LeaderRow> rows, PlayerRoster roster, bool online)
    {
        Open(true);
        rematch = false;
        SetGolden(true);
        Fill(page);

        bool tiles = !page.LeaderboardOnly;
        float left = tiles ? PICTURE_LEFT : (FRAME.x - BOARD_ONLY_WIDTH) * 0.5f;
        leaderboardArea.anchoredPosition = new Vector2(left, -MIDDLE_TOP);
        leaderboardArea.sizeDelta = new Vector2(tiles ? FRAME.x - EDGE - left : BOARD_ONLY_WIDTH, MIDDLE_HEIGHT);
        leaderboard.Show(rows, roster);

        if (tiles)
            players.Show(roster, online);
        else
            players.Clear();
        bar.SetActive(online);
        Animate();
    }

    // The badges along the top, then the name and win line in the room they leave: one row of badges when it fits beside
    // the name at its full size, else two. The name gives way to the wider row; the win line only to a row that reaches
    // down to it (rows of two-line badges)
    void LayHeader(List<string> words)
    {
        float inside = FRAME.x - 2f * EDGE;
        title.ForceMeshUpdate();
        float name = title.GetPreferredValues(title.text, float.PositiveInfinity, float.PositiveInfinity).x;
        badges.Show(words, Mathf.Min(LoadingBadges.WIDEST, inside - HEADER_GAP - name));

        float titleWidth = TITLE_WIDTH, winWidth = TITLE_WIDTH;
        for (int row = 0; row < badges.Rows; row++)
        {
            float beside = Mathf.Clamp(inside - HEADER_GAP - badges.RowWidth(row), TITLE_NARROWEST, TITLE_WIDTH);
            titleWidth = Mathf.Min(titleWidth, beside); // both rows stand beside the name
            if (BADGES_TOP + badges.RowBottom(row) > WIN_TOP - 8f)
                winWidth = Mathf.Min(winWidth, beside);
        }
        title.rectTransform.sizeDelta = new Vector2(titleWidth, title.rectTransform.sizeDelta.y);
        win.rectTransform.sizeDelta = new Vector2(winWidth, win.rectTransform.sizeDelta.y);
    }

    // The page's name, win line, badges, tiles and tips
    void Fill(LoadingPage page)
    {
        LocalizedText.On(title, page.TitleKey);
        win.gameObject.SetActive(!page.Win.IsEmpty);
        if (!page.Win.IsEmpty)
            LocalizedText.On(win, page.Win.Key, page.Win.Args);
        LayHeader(page.Badges);
        for (int i = 0; i < tiles.Count; i++)
        {
            bool showing = i < page.Tiles.Length;
            tiles[i].Rect.gameObject.SetActive(showing);
            if (!showing)
                continue;
            LocalizedText.On(tiles[i].Line, page.Tiles[i].Key, page.Tiles[i].Args);
            tiles[i].Icon.sprite = Icon(TILE_ICONS.TryGetValue(page.Tiles[i].Key, out string icon) ? icon : "package");
        }

        tipLines = page.Tips ?? new LoadingLine[0];
        tips = tipLines.Length > 0 ? new TipCycle(tipLines.Length, new System.Random()) : null;
        tipRow.SetActive(tips != null);
        ShowTip();
    }

    // The golden page swaps the controls picture for the leaderboard
    void SetGolden(bool on)
    {
        golden = on;
        pictureGroup.gameObject.SetActive(!on);
        leaderboardArea.gameObject.SetActive(on);
        if (!on)
            leaderboard.Clear();
    }

    /// <summary>Back to the menu: the frame and the logo only</summary>
    public void ShowPlain()
    {
        Open(false);
        SetGolden(false);
        players.Clear();
        tips = null;
        tipLines = new LoadingLine[0];
    }

    /// <summary>The screen has gone: stops ticking and puts the canvas's old pieces back</summary>
    public void Clear()
    {
        ticking = false;
        players.Clear();
        leaderboard.Clear();
        tips = null;
        tipLines = new LoadingLine[0];
        root.gameObject.SetActive(false);
        old.Restore();
    }

    void Open(bool page)
    {
        old.Hide();
        root.gameObject.SetActive(true);
        content.SetActive(page);
        logo.SetActive(!page && logo.GetComponent<Image>().sprite != null);
        ticking = page;
        started = false;
        open = shown = tipAge = 0f;
    }

    void Update()
    {
        Step(Time.unscaledDeltaTime);
    }

    /// <summary>Moves the page on by unscaled seconds: arrivals, tips, the controls picture and the countdown bar</summary>
    internal void Step(float delta)
    {
        if (!ticking)
            return;
        open += delta;
        players.Tick();
        leaderboard.Tick();
        float run = delta;
        if (!started)
        {
            // Nothing arrives or changes while the wipe still covers: only the time since the cover counts
            float covered = Covered();
            if (covered <= 0f)
            {
                Animate();
                return;
            }
            started = true;
            run = Mathf.Min(delta, covered);
        }
        shown += run;
        tipAge += run;
        if (tips != null && tips.Tick(run))
        {
            tipAge = 0f;
            ShowTip();
        }
        if (!golden)
            picture.Step(run);
        Animate();
    }

    void Animate()
    {
        float arrived = Mathf.Clamp01(shown / ARRIVE_SECONDS);
        header.alpha = pictureGroup.alpha = stripGroup.alpha = leaderboardGroup.alpha = arrived;
        tipGroup.alpha = Mathf.Clamp01(tipAge / TIP_FADE);

        // One after another, sliding in; with reduce motion all in place, fading together
        bool still = Comfort.ReduceMotion;
        for (int i = 0; i < tiles.Count; i++)
        {
            float t = Mathf.Clamp01((still ? shown : shown - i * TILE_STAGGER) / ARRIVE_SECONDS);
            tiles[i].Group.alpha = t;
            float slide = still ? 0f : (1f - t) * (1f - t) * TILE_SLIDE;
            tiles[i].Rect.anchoredPosition = tiles[i].Rest - new Vector2(slide, 0f);
        }

        if (bar.activeSelf)
            barFill.anchorMax = new Vector2(LoadingTiming.BarLeft(Covered(), rematch), 1f);
    }

    float Covered()
    {
        return SecondsCovered != null ? SecondsCovered() : open;
    }

    void ShowTip()
    {
        if (tips == null)
            return;
        LoadingLine line = tipLines[tips.Current];
        LocalizedText.On(tip, line.Key, line.Args);
    }

    // This machine's people (not its CPU drivers) and their pictures, for the controls picture: a pad player's picture
    // follows the button art their own prompts show (GlyphRules.StyleFor their device, as PlayerStrip's glyphs do)
    static List<(int seat, ControlsDevice device, InputActionMap map)> LocalPlayers(PlayerRoster roster)
    {
        List<(int, ControlsDevice, InputActionMap)> players = new List<(int, ControlsDevice, InputActionMap)>();
        if (roster != null)
            foreach (PlayerSlot slot in roster.LocalPlayers)
            {
                if (slot.IsBot || slot.Input == null)
                    continue;
                InputDevice device = slot.Input.devices.Count > 0 ? slot.Input.devices[0] : null;
                players.Add((slot.Index, ControlsPictureRules.DeviceOf(slot.Input.currentControlScheme, GlyphRules.StyleFor(device)),
                    slot.Input.actions != null ? slot.Input.actions.FindActionMap(BindingStore.PLAYER_MAP) : null));
            }
        return players;
    }

    Sprite Icon(string name)
    {
        if (name == null)
            return null;
        if (!icons.TryGetValue(name, out Sprite sprite))
            icons[name] = sprite = Resources.Load<Sprite>(ControlsAnchors.Icon(name));
        return sprite;
    }

    // ---- Building (once) ----

    void Build(RectTransform page)
    {
        root = page;
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = FRAME;

        // The backdrop: the painted glow, stripes and slime edge; the flat frame only if the picture is missing
        Sprite backdrop = Resources.Load<Sprite>(BACKGROUND);
        if (backdrop != null)
        {
            Image back = Area(root, "Background", Vector2.zero, FRAME).gameObject.AddComponent<Image>();
            back.sprite = backdrop;
            back.raycastTarget = false;
        }
        else
        {
            Panel(root, "Border", GREEN, Vector2.zero, FRAME, 1f);
            Panel(root, "Background", PURPLE, new Vector2(BORDER, -BORDER), FRAME - 2f * BORDER * Vector2.one, 1f);
        }

        Image logoImage = new GameObject("Logo", typeof(RectTransform)).AddComponent<Image>();
        logoImage.rectTransform.SetParent(root, false);
        logoImage.rectTransform.sizeDelta = new Vector2(1000f, 500f);
        logoImage.sprite = Resources.Load<Sprite>(LOGO);
        logoImage.preserveAspect = true;
        logoImage.raycastTarget = false;
        logo = logoImage.gameObject;

        RectTransform body = Area(root, "Page", Vector2.zero, FRAME);
        content = body.gameObject;

        // Top: the mode's name and how to win on the left, the badges on the right
        RectTransform top = Area(body, "Header", Vector2.zero, new Vector2(FRAME.x, MIDDLE_TOP));
        header = top.gameObject.AddComponent<CanvasGroup>();
        title = Words(top, "Mode", 100f, LoadingTextFit.TITLE_FLOOR, GREEN, new Vector2(EDGE, -46f), new Vector2(TITLE_WIDTH, 110f), TextAlignmentOptions.Left, true);
        win = Words(top, "Win", 46f, LoadingTextFit.WIN_FLOOR, Color.white, new Vector2(EDGE, -WIN_TOP), new Vector2(TITLE_WIDTH, 70f), TextAlignmentOptions.TopLeft, true);
        badges = new LoadingBadges(top, new Vector2(-EDGE, -BADGES_TOP), new Vector2(LoadingBadges.WIDEST, MIDDLE_TOP - BADGES_TOP - 8f), DARK, Icon);

        // Middle: three rule tiles on the left, the controls picture (the biggest thing) on the right
        RectTransform tileArea = Area(body, "Tiles", new Vector2(EDGE, -MIDDLE_TOP), new Vector2(TILES_WIDTH, MIDDLE_HEIGHT));
        for (int i = 0; i < 3; i++)
            tiles.Add(NewTile(tileArea, i));

        Vector2 pictureSize = new Vector2(FRAME.x - EDGE - PICTURE_LEFT, MIDDLE_HEIGHT);
        RectTransform pictureArea = Area(body, "Controls", new Vector2(PICTURE_LEFT, -MIDDLE_TOP), pictureSize);
        pictureGroup = pictureArea.gameObject.AddComponent<CanvasGroup>();
        Panel(pictureArea, "Shade", SHADE, Vector2.zero, pictureSize, 1f);
        RectTransform pictureRect = Area(pictureArea, "Picture", Vector2.zero, pictureSize);
        picture = pictureRect.gameObject.AddComponent<ControlsPicture>();

        // The golden round's leaderboard takes the picture's place (the view sizes it per page)
        leaderboardArea = Area(body, "Leaderboard", new Vector2(PICTURE_LEFT, -MIDDLE_TOP), pictureSize);
        leaderboardGroup = leaderboardArea.gameObject.AddComponent<CanvasGroup>();
        leaderboard = leaderboardArea.gameObject.AddComponent<LoadingLeaderboard>();
        leaderboardArea.gameObject.SetActive(false);

        // Bottom: the player strip, the online countdown bar, the tip line
        strip = Area(body, "Player Strip", new Vector2(EDGE, -STRIP_TOP), new Vector2(FRAME.x - 2f * EDGE, STRIP_HEIGHT));
        stripGroup = strip.gameObject.AddComponent<CanvasGroup>();
        players = strip.gameObject.AddComponent<PlayerStrip>();

        RectTransform barBack = Area(body, "Countdown", new Vector2((FRAME.x - BAR_WIDTH) * 0.5f, -BAR_TOP), new Vector2(BAR_WIDTH, BAR_HEIGHT));
        Panel(barBack, "Back", DARK, Vector2.zero, barBack.sizeDelta, 3f);
        barFill = Panel(barBack, "Fill", GREEN, Vector2.zero, barBack.sizeDelta, 3f).rectTransform;
        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = Vector2.one;
        barFill.offsetMin = barFill.offsetMax = Vector2.zero;
        bar = barBack.gameObject;

        RectTransform tipArea = Area(body, "Tip", new Vector2((FRAME.x - TIP_WIDTH) * 0.5f, -TIP_TOP), new Vector2(TIP_WIDTH, TIP_HEIGHT));
        tipRow = tipArea.gameObject;
        tipPrefix = Words(tipArea, "Tip Prefix", 36f, LoadingTextFit.LABEL_FLOOR, GameCard.GOLD, Vector2.zero, new Vector2(TIP_PREFIX, TIP_HEIGHT), TextAlignmentOptions.Right, true);
        LocalizedText.On(tipPrefix, "loading.tip.prefix");
        tip = Words(tipArea, "Tip", 36f, LoadingTextFit.TIP_FLOOR, Color.white, new Vector2(TIP_PREFIX + 16f, 0f), new Vector2(TIP_WIDTH - TIP_PREFIX - 16f, TIP_HEIGHT), TextAlignmentOptions.Left, true);
        tipGroup = tip.gameObject.AddComponent<CanvasGroup>();

        root.gameObject.SetActive(false);
    }

    Tile NewTile(RectTransform parent, int index)
    {
        Tile tile = new Tile { Rest = new Vector2(0f, -index * TILE_STEP) };
        Image back = Panel(parent, "Tile " + (index + 1), new Color(DARK.r, DARK.g, DARK.b, 0.65f), tile.Rest, new Vector2(TILES_WIDTH, TILE_HEIGHT), 1f);
        tile.Rect = back.rectTransform;
        tile.Group = back.gameObject.AddComponent<CanvasGroup>();

        const float DISC = 96f;
        Image disc = Panel(tile.Rect, "Disc", GREEN, new Vector2(20f, -(TILE_HEIGHT - DISC) * 0.5f), new Vector2(DISC, DISC), 18f / (DISC * 0.5f));
        tile.Icon = new GameObject("Icon", typeof(RectTransform)).AddComponent<Image>();
        tile.Icon.rectTransform.SetParent(disc.rectTransform, false);
        tile.Icon.rectTransform.sizeDelta = new Vector2(64f, 64f);
        tile.Icon.color = DARK;
        tile.Icon.preserveAspect = true;
        tile.Icon.raycastTarget = false;

        tile.Number = Words(tile.Rect, "Number", 56f, 56f, GREEN, new Vector2(128f, 0f), new Vector2(44f, TILE_HEIGHT), TextAlignmentOptions.Center, false);
        tile.Number.text = (index + 1).ToString();
        tile.Line = Words(tile.Rect, "Line", 40f, LoadingTextFit.TILE_FLOOR, Color.white, new Vector2(180f, -(TILE_HEIGHT - TILE_LINE_HEIGHT) * 0.5f), new Vector2(TILES_WIDTH - 200f, TILE_LINE_HEIGHT), TextAlignmentOptions.Left, true);
        return tile;
    }

    // A rectangle placed from its parent's top left
    static RectTransform Area(RectTransform parent, string name, Vector2 at, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = at;
        rect.sizeDelta = size;
        return rect;
    }

    static Image Panel(RectTransform parent, string name, Color colour, Vector2 at, Vector2 size, float roundness)
    {
        Image image = Area(parent, name, at, size).gameObject.AddComponent<Image>();
        image.sprite = GameCard.Rounded();
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = roundness;
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    // Words in a box: a localized line (wrap) takes LoadingTextFit's rule, wrapping to two lines before it shrinks; the rest
    // (a number) shrinks to its box on one line
    static TMP_Text Words(RectTransform parent, string name, float size, float smallest, Color colour, Vector2 at, Vector2 box, TextAlignmentOptions align, bool wrap)
    {
        TMP_Text text = GameCard.Words(parent, name, size, colour);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = at;
        rect.sizeDelta = box;
        text.alignment = align;
        if (wrap)
        {
            LoadingTextFit.Apply(text, size, smallest);
            return text;
        }
        text.enableWordWrapping = false;
        text.enableAutoSizing = true;
        text.fontSizeMin = smallest;
        text.fontSizeMax = size;
        text.overflowMode = TextOverflowModes.Overflow;
        return text;
    }

    // ---- What tests and the fit check read ----

    /// <summary>Every localized text on the page</summary>
    internal IReadOnlyList<TMP_Text> Texts
    {
        get
        {
            List<TMP_Text> texts = new List<TMP_Text> { title, win, tipPrefix, tip };
            texts.AddRange(TileTexts);
            texts.AddRange(badges.Texts);
            texts.AddRange(picture.Texts);
            texts.AddRange(players.Texts);
            texts.AddRange(leaderboard.Texts);
            return texts;
        }
    }

    internal TMP_Text Title => title;
    internal TMP_Text WinLine => win;
    internal TMP_Text TipText => tip;
    internal IReadOnlyList<TMP_Text> BadgeTexts => badges.Texts;
    internal IEnumerable<RectTransform> BadgeBoxes => badges.Boxes;
    internal RectTransform TilesBox => (RectTransform)tiles[0].Rect.parent;
    internal RectTransform HeaderBox => (RectTransform)header.transform;
    internal RectTransform PictureBox => (RectTransform)pictureGroup.transform;
    internal RectTransform BarBox => (RectTransform)bar.transform;
    internal RectTransform TipBox => (RectTransform)tipRow.transform;
    internal Image Logo => logo.GetComponent<Image>();
    internal IReadOnlyList<TMP_Text> TileTexts => tiles.ConvertAll(t => t.Line);
    internal ControlsPicture Picture => picture;
    internal PlayerStrip Players => players;
    internal LoadingLeaderboard Leaderboard => leaderboard;
    internal bool PageShowing => root.gameObject.activeSelf;
    internal bool PictureShowing => pictureGroup.gameObject.activeSelf;

    /// <summary>The strip while the page shows its players (the ready press is drawn there), else null</summary>
    internal PlayerStrip LiveStrip => root != null && root.gameObject.activeInHierarchy && players.Showing ? players : null;
    internal bool BarShowing => bar.activeInHierarchy;
    internal float BarFill => barFill.anchorMax.x;
    internal Vector2 TileAt(int index) => tiles[index].Rect.anchoredPosition;
    internal Vector2 TileRest(int index) => tiles[index].Rest;
    internal float TileAlpha(int index) => tiles[index].Group.alpha;
}
