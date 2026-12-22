using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The loading screen's controls picture (docs/superpowers/specs/2026-12-19-loading-screens-design.md, Controls picture),
/// one per device in use on this machine, taking turns (ControlsPictureRules):
/// - a pad: the old loading painting's pad (Controls_Controller, or its PlayStation twin Controls_PlayStation) with each
///   driving control's word beside it, the bound button's glyph chip by the word where the game has one, and a white
///   leader from the word to the control, straight or with one elbow, never across another control, word or leader. A
///   control bound to a button the picture doesn't draw names it under its word instead
/// - the keyboard: a tidy grid, two columns of three: each control's key caps (the player's own keys) and then its word
/// The words are the game's own, through LoadingTextFit; the player's rebinds show; the pictures never shrink for bigger text
/// </summary>
public sealed class ControlsPicture : MonoBehaviour
{
    // A pad picture's words: the word's box, the glyph chip beside it, the leader's width and its gaps
    const float LABEL_WIDTH = 220f, LABEL_HEIGHT = 50f, NAME_SIZE = 42f, KEY_SIZE = 26f, CHIP = 44f, CHIP_GAP = 8f;
    const float LINE_WIDTH = 6f, LINE_GAP = 8f, END_GAP = 6f, MARGIN = 12f, LABEL_GAP = 16f, FADE_SECONDS = 0.3f;

    // The search for where the words go (Search): a leader keeps PAD_CLEAR from a control it doesn't point at and
    // LINE_CLEAR from another word; words stand at heights SLOT apart
    const float PAD_CLEAR = 4f, LINE_CLEAR = 3f, SLOT = 6f, MIN_ELBOW = 10f;
    const float WRONG_SIDE_COST = 1000f, ELBOW_COST = 14f, LENGTH_COST = 0.05f;
    const int SEARCH_BUDGET = 20000, MOST_SPOTS = 80;
    // An elbowed leader's slanted part: so far across per step up or down (0: straight down or up). Besides these, a
    // leader may slant through the gap between two controls near its own (Aims), as the painting threads the face buttons
    static readonly float[] SLANTS = { 0f, 0.6f, 1f, 1.8f };
    const float AIM_NEAR = 0.16f; // how near (0..1 of the picture) a control's neighbours are, for the gaps between them

    // Each control: its strings key, then the controls it points at on a pad and its keys on the keyboard (a RebindRules
    // slot name, or an action whose own binding for the device it is: the sticks)
    static readonly (string key, string[] pad, string[] keys)[] LABELS =
    {
        ("controls.brake", new[] { "BRAKE" }, new[] { "BRAKE" }),
        ("loading.controls.steer", new[] { "Steer" }, new[] { "STEER LEFT", "STEER RIGHT" }),
        ("controls.accelerate", new[] { "ACCELERATE" }, new[] { "ACCELERATE" }),
        ("controls.drift", new[] { "DRIFT" }, new[] { "DRIFT" }),
        ("controls.boost", new[] { "BOOST" }, new[] { "BOOST" }),
        ("loading.controls.camera", new[] { "Camera Rotation X", "SWAP CAMERA" }, new[] { "SWAP CAMERA", "CAMERA LEFT", "CAMERA RIGHT" }),
    };

    // The keyboard's grid, as the old keyboard screen had it: the left column, then the right
    static readonly string[] GRID = { "controls.accelerate", "controls.brake", "loading.controls.steer", "controls.boost", "controls.drift", "loading.controls.camera" };
    const int GRID_ROWS = 3;
    const float GRID_EDGE = 56f, GRID_COLUMN_GAP = 64f, ROW_PITCH = 140f, CAP = 78f, CAP_GAP = 12f, CAP_TEXT = 36f, CAP_PAD = 16f;
    const float CAP_SIDE = 7f, CAP_SHADOW = 5f, WORD_GAP = 26f, WORD_SIZE = 48f, WORD_HEIGHT = 66f, WORD_ROOM = 200f;
    static readonly Color CAP_FACE = new Color(0.965f, 0.953f, 0.988f), CAP_EDGE = new Color(0.69f, 0.667f, 0.769f);
    static readonly Color CAP_LETTER = new Color(0.25f, 0.08f, 0.47f), CAP_DROP = new Color(0.05f, 0.01f, 0.12f, 0.45f);

    sealed class Label
    {
        public string Key;
        public string PointName, Unplaced;                                          // a pad: its control's name; its others' off the picture
        public bool Linked = true;                                                  // a pad: whether its leader is drawn (Unlink)
        public RectTransform Rect;                                                  // the word's box
        public TMP_Text Name, KeyName;
        public Image Chip;                                                          // a pad: the bound button's glyph
        public readonly List<Vector2> Points = new List<Vector2>();                 // a pad: its controls, 0..1 on the picture
        public readonly List<RectTransform> Lines = new List<RectTransform>();
        public readonly List<(Vector2 from, Vector2 to)> Drawn = new List<(Vector2, Vector2)>(); // its leaders as drawn
        public readonly List<string> CapText = new List<string>();                  // the keyboard: its keys' names
        public readonly List<Cap> Caps = new List<Cap>();
        public int CapsShown;
    }

    sealed class Cap
    {
        public RectTransform Rect;
        public TMP_Text Text;
    }

    // One place a pad's word can go: its box (with the chip), its leaders (from the word to the controls)
    sealed class Spot
    {
        public int Owner;
        public Rect Box, Word;
        public float Side;
        public readonly List<(Vector2 from, Vector2 to)> Lines = new List<(Vector2 from, Vector2 to)>();
        public float Cost;
        public int Id; // its number in a search, for the search's table of clashes
    }

    sealed class Page
    {
        public ControlsDevice Device;
        public CanvasGroup Group;
        public RectTransform Picture;                       // a pad: the pad
        public RectTransform LineLayer;
        public readonly List<Label> Labels = new List<Label>();
    }

    readonly Page[] pages = new Page[3]; // by ControlsDevice
    List<ControlsDevice> devices = new List<ControlsDevice> { ControlsDevice.Controller };
    bool online;
    float seconds;
    InputActionMap fallbackMap;

    /// <summary>The picture showing now (the one before may still be fading out)</summary>
    internal ControlsDevice Showing { get; private set; }

    /// <summary>The pictures in turn, in the order they take turns (tests)</summary>
    internal IReadOnlyList<ControlsDevice> Devices => devices;

    /// <summary>
    /// Draws the pictures for this machine's players (seat 0-based, control scheme, their Player map): a pad player's picture
    /// follows the button art the game shows (GlyphRules.StyleFor with no device: the BUTTON PROMPTS pick, else Xbox).
    /// LoadingScreenView passes each player's own device instead (the other Show). Only tests call this one
    /// </summary>
    internal void Show(IReadOnlyList<(int seat, string scheme, InputActionMap map)> localPlayers, bool online)
    {
        List<(int, ControlsDevice, InputActionMap)> players = new List<(int, ControlsDevice, InputActionMap)>();
        if (localPlayers != null)
            foreach ((int seat, string scheme, InputActionMap map) player in localPlayers)
                players.Add((player.seat, ControlsPictureRules.DeviceOf(player.scheme, GlyphRules.StyleFor(null)), player.map));
        Show(players, online);
    }

    /// <summary>Draws the pictures for this machine's players (seat 0-based, which picture is theirs, their Player map)</summary>
    public void Show(IReadOnlyList<(int seat, ControlsDevice device, InputActionMap map)> localPlayers, bool online)
    {
        this.online = online;
        seconds = 0f;

        List<(int seat, ControlsDevice device)> seats = new List<(int seat, ControlsDevice device)>();
        InputActionMap defaults = null;
        if (localPlayers != null)
            foreach ((int seat, ControlsDevice device, InputActionMap map) player in localPlayers)
            {
                seats.Add((player.seat, player.device));
                if (defaults == null)
                    defaults = player.map;
            }
        if (defaults == null)
            defaults = FallbackMap();

        devices = ControlsPictureRules.Devices(seats.Select(s => s.device));
        foreach (ControlsDevice device in devices)
        {
            int own = ControlsPictureRules.OwnBindingsSeat(device, seats);
            Fill(PageOf(device), own < 0 ? null : OwnMap(own, localPlayers, defaults), defaults);
        }

        Showing = ControlsPictureRules.Showing(devices, 0f, online);
        foreach (Page page in pages)
            if (page != null)
                Fade(page, 1f, true);
    }

    /// <summary>Advances the picture's clock by unscaled seconds: switches and cross-fades</summary>
    internal void Step(float delta)
    {
        seconds += delta;
        Showing = ControlsPictureRules.Showing(devices, seconds, online);
        foreach (Page page in pages)
            if (page != null)
                Fade(page, delta / FADE_SECONDS, false);
    }

    void Fade(Page page, float by, bool snap)
    {
        float target = page.Device == Showing && devices.Contains(page.Device) ? 1f : 0f;
        page.Group.alpha = snap ? target : Mathf.MoveTowards(page.Group.alpha, target, by);
        page.Group.gameObject.SetActive(page.Group.alpha > 0f || target > 0f);
    }

    // The seat's own map: the player's, which PlayerInstantiate gave the seat's saved controls; with none at hand, a copy
    // of the game's map given them from bindings.cfg (BindingStore's seats count from 1)
    static InputActionMap OwnMap(int seat, IReadOnlyList<(int seat, ControlsDevice device, InputActionMap map)> players, InputActionMap defaults)
    {
        foreach ((int seat, ControlsDevice device, InputActionMap map) player in players)
            if (player.seat == seat && player.map != null)
                return player.map;
        if (defaults == null)
            return null;
        InputActionMap copy = defaults.Clone();
        BindingStore.Current.Apply(seat + 1, copy);
        return copy;
    }

    InputActionMap FallbackMap()
    {
        if (fallbackMap == null)
        {
            InputActionAsset asset = Resources.Load<InputActionAsset>(KeyboardControls.ASSET);
            fallbackMap = asset != null ? asset.FindActionMap(BindingStore.PLAYER_MAP) : null;
        }
        return fallbackMap;
    }

    void Fill(Page page, InputActionMap own, InputActionMap defaults)
    {
        bool keyboard = page.Device == ControlsDevice.Keyboard;
        InputActionMap map = own ?? defaults;
        GlyphStyle style = keyboard ? GlyphStyle.Keyboard : page.Device == ControlsDevice.PlayStation ? GlyphStyle.PlayStation : GlyphStyle.Xbox;
        for (int i = 0; i < LABELS.Length; i++)
        {
            Label label = page.Labels[i];
            label.Points.Clear();
            label.CapText.Clear();
            label.PointName = null;
            List<string> unplaced = new List<string>();
            Sprite chip = null;
            foreach (string control in keyboard ? LABELS[i].keys : LABELS[i].pad)
            {
                string path = PathOf(map, keyboard, control, own != null);
                if (string.IsNullOrEmpty(path)) // a control with no key or button: its word alone
                    continue;
                string shown = RebindRules.Display(path, style);
                if (keyboard)
                {
                    if (!label.CapText.Contains(shown))
                        label.CapText.Add(shown);
                    continue;
                }
                // The word's leader goes to its first control on the picture (one leader a word: two from one word
                // would cross the pad). Another control on the same spot (the right stick's press) needs nothing more;
                // one elsewhere, or off the picture, shows by the word: its glyph chip, else its name
                bool drawn = TryAnchor(page.Device, path, out Vector2 point);
                Sprite glyph = ControlsPanel.GlyphFor(path, style);
                if (drawn && label.Points.Count == 0)
                {
                    label.Points.Add(point);
                    label.PointName = shown;
                    if (chip == null)
                        chip = glyph;
                }
                else if (drawn && label.Points.Contains(point))
                    continue;
                else if (glyph != null && chip == null)
                    chip = glyph;
                else if (!unplaced.Contains(shown))
                    unplaced.Add(shown);
            }
            label.Unplaced = string.Join(" / ", unplaced);
            label.Linked = true;
            if (label.Chip != null)
            {
                label.Chip.sprite = chip;
                label.Chip.rectTransform.sizeDelta = new Vector2(ChipWidth(chip), CHIP);
                label.Chip.gameObject.SetActive(chip != null);
            }
            ShowKeyName(label);
        }
        Layout(page);
    }

    // A control's key or button: a slot's as bound now (own) or as the game has it, else an action's own binding (a stick)
    static string PathOf(InputActionMap map, bool keyboard, string control, bool own)
    {
        if (map == null)
            return null;
        foreach (RebindSlot slot in RebindRules.SlotsFor(map, keyboard ? BindingSet.Keyboard : BindingSet.Controller))
            if (slot.Name == control)
                return own ? RebindRules.PathOf(map, slot) : map.FindAction(slot.Action).bindings[slot.BindingIndex].path;

        InputAction action = map.FindAction(control);
        if (action == null)
            return null;
        string device = keyboard ? "<Keyboard>/" : "<Gamepad>/";
        foreach (InputBinding binding in action.bindings)
            if (!binding.isComposite && !binding.isPartOfComposite && binding.path.StartsWith(device))
                return own ? binding.effectivePath : binding.path;
        return null;
    }

    // A pad word's button names: those off the picture, and its own control's when its leader isn't drawn and no chip shows it
    static void ShowKeyName(Label label)
    {
        List<string> names = new List<string>();
        bool chip = label.Chip != null && label.Chip.sprite != null;
        if (!label.Linked && !chip && !string.IsNullOrEmpty(label.PointName))
            names.Add(label.PointName);
        if (!string.IsNullOrEmpty(label.Unplaced))
            names.Add(label.Unplaced);
        label.KeyName.text = string.Join(" / ", names);
        label.KeyName.gameObject.SetActive(names.Count > 0);
    }

    // A stick's axis ("<Gamepad>/leftStick/x") points at the stick
    static bool TryAnchor(ControlsDevice device, string path, out Vector2 point)
    {
        if (ControlsAnchors.TryPoint(device, path, out point))
            return true;
        int slash = path.LastIndexOf('/');
        return slash > path.IndexOf('/') && ControlsAnchors.TryPoint(device, path.Substring(0, slash), out point);
    }

    Page PageOf(ControlsDevice device)
    {
        Page page = pages[(int)device];
        if (page != null)
            return page;

        page = new Page { Device = device };
        RectTransform root = Stretched(new GameObject(device + " Picture", typeof(RectTransform)).GetComponent<RectTransform>(), transform);
        page.Group = root.gameObject.AddComponent<CanvasGroup>();
        page.Group.blocksRaycasts = page.Group.interactable = false;
        bool keyboard = device == ControlsDevice.Keyboard;

        if (!keyboard)
        {
            Image picture = new GameObject("Picture", typeof(RectTransform)).AddComponent<Image>();
            picture.rectTransform.SetParent(root, false);
            picture.sprite = Resources.Load<Sprite>(ControlsAnchors.Picture(device));
            picture.preserveAspect = true;
            picture.raycastTarget = false;
            page.Picture = picture.rectTransform;
            page.LineLayer = Stretched(new GameObject("Leaders", typeof(RectTransform)).GetComponent<RectTransform>(), root);
        }

        foreach ((string key, string[] pad, string[] keys) entry in LABELS)
        {
            Label label = new Label { Key = entry.key };
            label.Rect = new GameObject("Label " + entry.key, typeof(RectTransform)).GetComponent<RectTransform>();
            label.Rect.SetParent(root, false);
            float size = keyboard ? WORD_SIZE : NAME_SIZE;
            Vector2 box = keyboard ? new Vector2(WORD_ROOM, WORD_HEIGHT) : new Vector2(LABEL_WIDTH, LABEL_HEIGHT);
            label.Rect.sizeDelta = box;
            label.Name = Text(label.Rect, "Name", size, Color.white, box, Vector2.zero);
            LoadingTextFit.Apply(label.Name, size, LoadingTextFit.LABEL_FLOOR);
            LocalizedText.On(label.Name, entry.key);
            label.KeyName = Text(label.Rect, "Key", KEY_SIZE, GameCard.GOLD, new Vector2(LABEL_WIDTH, KEY_SIZE + 4f), new Vector2(0f, -(LABEL_HEIGHT + KEY_SIZE) * 0.5f));
            label.KeyName.gameObject.SetActive(false);
            if (!keyboard)
            {
                label.Chip = new GameObject("Chip", typeof(RectTransform)).AddComponent<Image>();
                label.Chip.rectTransform.SetParent(root, false);
                label.Chip.rectTransform.sizeDelta = new Vector2(CHIP, CHIP);
                label.Chip.preserveAspect = true;
                label.Chip.raycastTarget = false;
                label.Chip.gameObject.SetActive(false);
            }
            page.Labels.Add(label);
        }

        pages[(int)device] = page;
        return page;
    }

    static RectTransform Stretched(RectTransform rect, Transform parent)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    static TMP_Text Text(RectTransform parent, string name, float size, Color colour, Vector2 box, Vector2 at)
    {
        TMP_Text text = GameCard.Words(parent, name, size, colour);
        text.rectTransform.sizeDelta = box;
        text.rectTransform.anchoredPosition = at;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        return text;
    }

    void Layout(Page page)
    {
        Vector2 area = ((RectTransform)transform).rect.size;
        if (page.Device == ControlsDevice.Keyboard)
            KeyboardLayout(page, area);
        else
            PadLayout(page, area);
    }

    // ---------------------------------------------------------------- a pad

    // The pad between two columns of words, as big as the columns leave room for (the columns are as wide at every text
    // size: bigger text never shrinks the pad); each word in a column at the height that lets its leaders reach their
    // controls past every other control, word and leader (Search), as level with its controls as it can be
    void PadLayout(Page page, Vector2 area)
    {
        float widest = CHIP;
        foreach (Label label in page.Labels)
            widest = Mathf.Max(widest, ChipWidth(label));
        float column = LABEL_WIDTH + CHIP_GAP + widest;
        Vector2 room = new Vector2(Mathf.Max(0f, area.x - 2f * (column + MARGIN)), Mathf.Max(0f, area.y - 2f * MARGIN));
        Sprite sprite = page.Picture.GetComponent<Image>().sprite;
        float aspect = sprite != null ? sprite.rect.width / sprite.rect.height : 640f / 470f;
        Vector2 size = room.x / aspect <= room.y ? new Vector2(room.x, room.x / aspect) : new Vector2(room.y * aspect, room.y);
        page.Picture.sizeDelta = size;
        page.Picture.anchoredPosition = Vector2.zero;

        // The search is the costly part (about 90 ms for a crowded rebind): a layout found once is kept by what it depends on
        string key = LayoutKey(page, area, size);
        if (layouts.TryGetValue(key, out (int[] unlinked, List<Spot> chosen) found))
        {
            foreach (int index in found.unlinked)
                Unlink(page.Labels[index]);
            for (int i = 0; i < page.Labels.Count; i++)
                DrawPadLabel(page, page.Labels[i], found.chosen[i], area);
            return;
        }

        IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes = ControlsAnchors.PadShapes(page.Device);
        List<int> unlinkedNow = new List<int>();
        List<List<Spot>> options = new List<List<Spot>>();
        for (int i = 0; i < page.Labels.Count; i++)
            options.Add(ColumnSpots(page.Labels[i], i, area, size, shapes));
        List<Spot> chosen = Search(options, LABEL_GAP);
        // No clean place for every word at once (a rebind can put two words on neighbouring face buttons): the word with
        // the fewest places loses its leader and shows its button by its word instead (its chip, else its name), until
        // the rest fit. Its word still stands level with its button
        while (chosen == null)
        {
            int worst = -1;
            for (int i = 0; i < page.Labels.Count; i++)
                if (page.Labels[i].Linked && page.Labels[i].Points.Count > 0 && (worst < 0 || options[i].Count < options[worst].Count))
                    worst = i;
            if (worst < 0)
                break;
            Unlink(page.Labels[worst]);
            unlinkedNow.Add(worst);
            options[worst] = ColumnSpots(page.Labels[worst], worst, area, size, shapes);
            chosen = Search(options, LABEL_GAP);
        }
        if (chosen == null) // can't happen: words without leaders always stack; each at its own best place
            chosen = options.Select(list => list.Count > 0 ? list[0] : null).ToList();
        if (layouts.Count >= MAX_LAYOUTS)
            layouts.Clear();
        layouts[key] = (unlinkedNow.ToArray(), chosen);
        for (int i = 0; i < page.Labels.Count; i++)
            DrawPadLabel(page, page.Labels[i], chosen[i], area);
    }

    // Finished pad layouts by what they depend on: the picture, its area and size, the language and text size, and each word's
    // controls, leader and chip. The same bindings shown again (a rematch, the next load) never search again
    internal static void ForgetLayouts() { layouts.Clear(); } // tests
    const int MAX_LAYOUTS = 64;
    static readonly Dictionary<string, (int[] unlinked, List<Spot> chosen)> layouts = new Dictionary<string, (int[], List<Spot>)>();

    static string LayoutKey(Page page, Vector2 area, Vector2 size)
    {
        System.Text.StringBuilder key = new System.Text.StringBuilder();
        key.Append(page.Device).Append('|').Append(Loc.Language).Append('|').Append(TextSize.Scale).Append('|').Append(area).Append(size);
        foreach (Label label in page.Labels)
        {
            key.Append('|').Append(label.Linked ? 'L' : 'u').Append(label.KeyName.gameObject.activeSelf ? 'k' : '-')
               .Append(label.Chip != null && label.Chip.gameObject.activeSelf ? ChipWidth(label) : 0f);
            foreach (Vector2 point in label.Points)
                key.Append(';').Append(point.x).Append(',').Append(point.y);
        }
        return key.ToString();
    }

    static void Unlink(Label label)
    {
        label.Linked = false;
        ShowKeyName(label);
    }

    static Vector2 Middle(Label label)
    {
        if (label.Points.Count == 0)
            return new Vector2(1f, -1f); // nothing to point at: the bottom of the right column
        Vector2 sum = Vector2.zero;
        foreach (Vector2 point in label.Points)
            sum += point;
        return sum / label.Points.Count;
    }

    // A chip's width: square, or up to twice as wide for a wide glyph (a shoulder button, R1 / L1), so it stays legible
    static float ChipWidth(Sprite sprite)
    {
        if (sprite == null || sprite.rect.height <= 0f)
            return CHIP;
        return CHIP * Mathf.Clamp(sprite.rect.width / sprite.rect.height, 1f, 2f);
    }

    static float ChipWidth(Label label)
    {
        return label.Chip != null && label.Chip.gameObject.activeSelf ? ChipWidth(label.Chip.sprite) : CHIP;
    }

    // Where a word stands in its column, for a side and a height: its word's box, and its box with the chip
    static (Rect word, Rect box, float start) Column(Label label, float side, float y, Vector2 area)
    {
        bool chip = label.Chip != null && label.Chip.gameObject.activeSelf;
        bool named = label.KeyName.gameObject.activeSelf;
        float outer = side * area.x * 0.5f;
        float inner = outer - side * LABEL_WIDTH;
        float height = LABEL_HEIGHT + (named ? KEY_SIZE + 4f : 0f);
        Rect word = Rect.MinMaxRect(Mathf.Min(outer, inner), y + LABEL_HEIGHT * 0.5f - height, Mathf.Max(outer, inner), y + LABEL_HEIGHT * 0.5f);
        Rect box = word;
        float start = inner - side * LINE_GAP;
        if (chip)
        {
            float chipInner = inner - side * (CHIP_GAP + ChipWidth(label));
            box = Rect.MinMaxRect(Mathf.Min(outer, chipInner), word.yMin, Mathf.Max(outer, chipInner), word.yMax);
            start = chipInner - side * LINE_GAP;
        }
        return (word, box, start);
    }

    // A pad word's places: both columns at every height, each with its leader straight or with one elbow (a level run
    // from the word, then a slant to the control: at a set slant, or through a gap between the controls round it),
    // cheapest first (its own side, level with its control, straight, short). Never a place whose leader crosses another
    // control. A word whose leader isn't drawn (Unlink) goes level with its control on either side; one with nothing to
    // point at goes low on the right
    static List<Spot> ColumnSpots(Label label, int owner, Vector2 area, Vector2 picture, IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes)
    {
        List<Spot> spots = new List<Spot>();
        bool lone = label.Points.Count == 0;
        bool lines = !lone && label.Linked;
        float own = lone || Middle(label).x >= 0.5f ? 1f : -1f;
        float wanted = lone ? -area.y : (Middle(label).y - 0.5f) * picture.y;
        float top = area.y * 0.5f - LABEL_HEIGHT * 0.5f;
        foreach (float side in new[] { -1f, 1f })
        {
            if (lone && side < 0f)
                continue;
            for (float y = top; ; y -= SLOT)
            {
                (Rect word, Rect box, float start) at = Column(label, side, y, area);
                if (at.box.yMin < -area.y * 0.5f - 0.5f)
                    break;
                if (!lines)
                {
                    spots.Add(new Spot { Owner = owner, Box = at.box, Word = at.word, Side = side,
                        Cost = Mathf.Abs(y - wanted) + (side != own ? WRONG_SIDE_COST : 0f) });
                    continue;
                }
                Vector2 from = new Vector2(at.start, y);
                Vector2 point = label.Points[0];
                Vector2 middle = OnPicture(point, picture);
                int mine = OwnShape(point, shapes);
                // straight (-1); then an elbow at each slant, and through each gap round the control
                List<float> routes = new List<float> { -1f };
                routes.AddRange(SLANTS);
                foreach ((float slant, float aimSide, bool up) aim in Aims(point, picture, shapes))
                    if (aim.aimSide == side && aim.up == (y > middle.y))
                        routes.Add(aim.slant);
                foreach (float slant in routes)
                {
                    Vector2 elbow = from;
                    if (slant >= 0f)
                    {
                        float rise = Mathf.Abs(y - middle.y);
                        elbow = new Vector2(middle.x + side * slant * rise, y);
                        if (rise < MIN_ELBOW || side * (from.x - elbow.x) < MIN_ELBOW)
                            continue;
                    }
                    Vector2 end = EndOf(middle, mine, elbow, picture, shapes);
                    // the slant comes onto its control from the word's side, not from beyond it
                    if (side * (elbow.x - end.x) < -0.5f)
                        continue;
                    // the level run passes no control, its own neither; the slant none but its own
                    if ((slant >= 0f && PadBlocks(from, elbow, -1, picture, shapes)) || PadBlocks(elbow, end, mine, picture, shapes))
                        continue;
                    Spot spot = new Spot { Owner = owner, Box = at.box, Word = at.word, Side = side };
                    if (slant >= 0f)
                        spot.Lines.Add((from, elbow));
                    spot.Lines.Add((elbow, end));
                    float length = Vector2.Distance(from, elbow) + Vector2.Distance(elbow, end);
                    spot.Cost = Mathf.Abs(y - wanted) + (side != own ? WRONG_SIDE_COST : 0f) + (slant >= 0f ? ELBOW_COST : 0f) + length * LENGTH_COST;
                    spots.Add(spot);
                }
            }
        }
        spots.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        if (spots.Count > MOST_SPOTS)
            spots.RemoveRange(MOST_SPOTS, spots.Count - MOST_SPOTS);
        return spots;
    }

    // The slants from a control through the middle of the gap between each two of its neighbours: (so far across per step
    // up or down, which side it leaves toward, whether it leaves upward)
    static List<(float slant, float side, bool up)> Aims(Vector2 point, Vector2 picture, IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes)
    {
        List<(float, float, bool)> aims = new List<(float, float, bool)>();
        Vector2 at = OnPicture(point, picture);
        List<Vector2> near = new List<Vector2>();
        foreach ((string name, Vector2 middle, Vector2 half, bool round) shape in shapes)
        {
            float apart = Vector2.Distance(shape.middle, point);
            if (apart > 0f && apart < AIM_NEAR)
                near.Add(OnPicture(shape.middle, picture));
        }
        for (int i = 0; i < near.Count; i++)
            for (int j = i + 1; j < near.Count; j++)
            {
                Vector2 gap = (near[i] + near[j]) * 0.5f - at;
                if (Mathf.Abs(gap.x) >= 1f && Mathf.Abs(gap.y) >= 1f)
                    aims.Add((Mathf.Abs(gap.x) / Mathf.Abs(gap.y), Mathf.Sign(gap.x), gap.y > 0f));
            }
        return aims;
    }

    // The shape a control's point lies in (a d-pad arm lies in the d-pad), or -1
    static int OwnShape(Vector2 point, IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes)
    {
        for (int i = 0; i < shapes.Count; i++)
        {
            Vector2 d = point - shapes[i].middle;
            if (shapes[i].round ? (d.x * d.x) / (shapes[i].half.x * shapes[i].half.x) + (d.y * d.y) / (shapes[i].half.y * shapes[i].half.y) <= 1.0001f
                                : Mathf.Abs(d.x) <= shapes[i].half.x + 0.0001f && Mathf.Abs(d.y) <= shapes[i].half.y + 0.0001f)
                return i;
        }
        return -1;
    }

    // Where a leader from `from` stops short of its control: END_GAP outside the control's shape
    static Vector2 EndOf(Vector2 middle, int shape, Vector2 from, Vector2 picture, IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes)
    {
        Vector2 toward = from - middle;
        if (shape < 0 || toward.sqrMagnitude < 1f)
            return middle;
        Vector2 dir = toward.normalized;
        Vector2 centre = OnPicture(shapes[shape].middle, picture);
        float t;
        if (shapes[shape].round)
        {
            // |middle + t dir - centre| = r + gap
            float r = shapes[shape].half.x * picture.x + END_GAP;
            Vector2 m = middle - centre;
            float b = Vector2.Dot(m, dir), c = m.sqrMagnitude - r * r;
            t = -b + Mathf.Sqrt(Mathf.Max(0f, b * b - c));
        }
        else
        {
            Vector2 half = new Vector2(shapes[shape].half.x * picture.x + END_GAP, shapes[shape].half.y * picture.y + END_GAP);
            Vector2 m = middle - centre;
            float tx = Mathf.Abs(dir.x) > 1e-5f ? ((dir.x > 0f ? half.x : -half.x) - m.x) / dir.x : float.MaxValue;
            float ty = Mathf.Abs(dir.y) > 1e-5f ? ((dir.y > 0f ? half.y : -half.y) - m.y) / dir.y : float.MaxValue;
            t = Mathf.Min(tx, ty);
        }
        t = Mathf.Min(Mathf.Max(0f, t), toward.magnitude);
        return middle + dir * t;
    }

    // Whether a leader passes over a control on the pad other than its own (-1: any control at all)
    static bool PadBlocks(Vector2 from, Vector2 to, int own, Vector2 picture, IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes)
    {
        for (int i = 0; i < shapes.Count; i++)
        {
            if (i == own)
                continue;
            Vector2 middle = OnPicture(shapes[i].middle, picture);
            Vector2 half = new Vector2(shapes[i].half.x * picture.x, shapes[i].half.y * picture.y);
            if (shapes[i].round ? Distance(middle, from, to) < half.x + PAD_CLEAR
                                : Cuts(from, to, new Rect(middle - half, half * 2f), PAD_CLEAR))
                return true;
        }
        return false;
    }

    void DrawPadLabel(Page page, Label label, Spot spot, Vector2 area)
    {
        label.Drawn.Clear();
        if (spot == null)
        {
            label.Rect.gameObject.SetActive(false);
            if (label.Chip != null)
                label.Chip.gameObject.SetActive(false);
        }
        else
        {
            label.Rect.gameObject.SetActive(true);
            label.Rect.sizeDelta = new Vector2(LABEL_WIDTH, LABEL_HEIGHT);
            label.Rect.anchoredPosition = new Vector2(spot.Word.center.x, spot.Word.yMax - LABEL_HEIGHT * 0.5f);
            label.Name.rectTransform.sizeDelta = new Vector2(LABEL_WIDTH, LABEL_HEIGHT);
            label.Name.rectTransform.anchoredPosition = Vector2.zero;
            label.Name.alignment = label.KeyName.alignment = spot.Side < 0f ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
            if (label.Chip != null && label.Chip.gameObject.activeSelf)
                label.Chip.rectTransform.anchoredPosition = new Vector2(
                    spot.Side * (area.x * 0.5f - LABEL_WIDTH - CHIP_GAP - ChipWidth(label) * 0.5f), label.Rect.anchoredPosition.y);
            label.Drawn.AddRange(spot.Lines);
        }
        for (int i = 0; i < label.Drawn.Count; i++)
        {
            if (label.Lines.Count <= i)
                label.Lines.Add(Wire(page.LineLayer, "Leader", Color.white));
            Segment(label.Lines[i], label.Drawn[i].from, label.Drawn[i].to);
            label.Lines[i].gameObject.SetActive(true);
        }
        for (int i = label.Drawn.Count; i < label.Lines.Count; i++)
            label.Lines[i].gameObject.SetActive(false);
    }

    static RectTransform Wire(RectTransform parent, string name, Color colour)
    {
        Image image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.sprite = GameCard.Rounded();
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 18f / (LINE_WIDTH * 0.5f); // round ends
        image.color = colour;
        image.raycastTarget = false;
        return image.rectTransform;
    }

    static void Segment(RectTransform line, Vector2 from, Vector2 to)
    {
        Vector2 along = to - from;
        line.anchoredPosition = (from + to) * 0.5f;
        line.sizeDelta = new Vector2(along.magnitude + LINE_WIDTH, LINE_WIDTH); // the ends overlap by half a width, so an elbow closes
        line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg);
    }

    static Vector2 OnPicture(Vector2 point, Vector2 picture)
    {
        return new Vector2((point.x - 0.5f) * picture.x, (point.y - 0.5f) * picture.y);
    }

    // ---------------------------------------------------------------- the keyboard

    // Two columns of three, as the old keyboard screen had them, evenly spaced and centred in the area: each control's key
    // caps (its keys as the player has them bound, side by side), then its word. In each column the caps stand right
    // against the words, which start level. The caps are as big at every text size; a cap's name is the game's own key
    // name (RebindRules.Display), shrinking to fit a narrow cap
    void KeyboardLayout(Page page, Vector2 area)
    {
        float columnWidth = (area.x - 2f * GRID_EDGE - GRID_COLUMN_GAP) * 0.5f;
        for (int column = 0; column < 2; column++)
        {
            List<Label> cells = new List<Label>();
            for (int row = 0; row < GRID_ROWS; row++)
                cells.Add(page.Labels.Find(l => l.Key == GRID[column * GRID_ROWS + row]));

            // Each cap's width: its name at the caps' size, at least square; a row too wide for its word's room narrows its caps
            List<List<float>> widths = new List<List<float>>();
            float capsColumn = 0f;
            foreach (Label label in cells)
            {
                List<float> row = new List<float>();
                foreach (string name in label.CapText)
                    row.Add(Mathf.Max(CAP, CapTextWidth(page, label, name) + 2f * CAP_PAD));
                float total = row.Sum() + CAP_GAP * Mathf.Max(0, row.Count - 1);
                float most = columnWidth - WORD_GAP - WORD_ROOM;
                if (total > most && total > 0f)
                {
                    float scale = (most - CAP_GAP * Mathf.Max(0, row.Count - 1)) / row.Sum();
                    for (int i = 0; i < row.Count; i++)
                        row[i] *= scale;
                    total = most;
                }
                widths.Add(row);
                capsColumn = Mathf.Max(capsColumn, total);
            }

            float left = -area.x * 0.5f + GRID_EDGE + column * (columnWidth + GRID_COLUMN_GAP);
            float wordsAt = left + capsColumn + (capsColumn > 0f ? WORD_GAP : 0f);
            for (int row = 0; row < GRID_ROWS; row++)
            {
                Label label = cells[row];
                float y = ((GRID_ROWS - 1) * 0.5f - row) * ROW_PITCH;
                // The caps end at the words' edge: the last one stands by the word
                List<float> row_ = widths[row];
                float x = wordsAt - (capsColumn > 0f ? WORD_GAP : 0f) - (row_.Sum() + CAP_GAP * Mathf.Max(0, row_.Count - 1));
                for (int i = 0; i < row_.Count; i++)
                {
                    Cap cap = CapAt(page, label, i);
                    cap.Text.text = label.CapText[i];
                    cap.Rect.sizeDelta = new Vector2(row_[i], CAP);
                    cap.Rect.anchoredPosition = new Vector2(x + row_[i] * 0.5f, y - CAP_SIDE * 0.5f); // the face level with the word
                    cap.Text.rectTransform.sizeDelta = new Vector2(row_[i] - CAP_PAD, CAP - CAP_SIDE - 6f);
                    cap.Rect.gameObject.SetActive(true);
                    x += row_[i] + CAP_GAP;
                }
                for (int i = row_.Count; i < label.Caps.Count; i++)
                    label.Caps[i].Rect.gameObject.SetActive(false);
                label.CapsShown = row_.Count;

                float wordWidth = left + columnWidth - wordsAt;
                label.Rect.gameObject.SetActive(true);
                label.Rect.sizeDelta = new Vector2(wordWidth, WORD_HEIGHT);
                label.Rect.anchoredPosition = new Vector2(wordsAt + wordWidth * 0.5f, y);
                label.Name.rectTransform.sizeDelta = new Vector2(wordWidth, WORD_HEIGHT);
                label.Name.rectTransform.anchoredPosition = Vector2.zero;
                label.Name.alignment = TextAlignmentOptions.Left;
                label.KeyName.gameObject.SetActive(false);
            }
        }
    }

    // A cap's name's width at the caps' own text size (not the text-size setting's: the caps don't grow)
    static float CapTextWidth(Page page, Label label, string name)
    {
        TMP_Text measure = CapAt(page, label, 0).Text;
        float measured = measure.enableAutoSizing ? measure.fontSizeMax : measure.fontSize;
        return measure.GetPreferredValues(name, float.PositiveInfinity, float.PositiveInfinity).x * CAP_TEXT / Mathf.Max(1f, measured);
    }

    // A key cap: a soft drop shadow, the cap's darker side, its white face and the key's name in purple
    static Cap CapAt(Page page, Label label, int index)
    {
        while (label.Caps.Count <= index)
        {
            RectTransform root = new GameObject("Key Cap", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(page.Group.transform, false);
            Image drop = Panel(root, "Shadow", CAP_DROP, new Vector2(CAP_SHADOW * 0.5f, -CAP_SIDE - CAP_SHADOW));
            Image side = Panel(root, "Side", CAP_EDGE, new Vector2(0f, -CAP_SIDE));
            Image face = Panel(root, "Face", CAP_FACE, Vector2.zero);
            drop.rectTransform.offsetMin += new Vector2(-2f, 0f);
            face.rectTransform.offsetMin = new Vector2(0f, CAP_SIDE);
            side.rectTransform.offsetMax = new Vector2(0f, -CAP_SIDE);
            side.rectTransform.offsetMin = Vector2.zero;
            TMP_Text text = GameCard.Words(face.rectTransform, "Key", CAP_TEXT, CAP_LETTER);
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.enableAutoSizing = true;
            text.fontSizeMin = 12f;
            text.fontSizeMax = CAP_TEXT;
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.Caps.Add(new Cap { Rect = root, Text = text });
        }
        return label.Caps[index];
    }

    static Image Panel(RectTransform parent, string name, Color colour, Vector2 offset)
    {
        Image image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        RectTransform rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offset;
        rect.offsetMax = offset;
        image.sprite = GameCard.Rounded();
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 1.6f;
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    // ---------------------------------------------------------------- the search

    // Picks a place for every word at once: the cheapest set (fewest long, slid, elbowed or crossing leaders) in which no
    // two boxes come within `gap` and no leader crosses another leader or a box. Places in the order of fewest choices;
    // gives up on a set it can't finish in SEARCH_BUDGET steps. Null when no set works
    static List<Spot> Search(List<List<Spot>> options, float gap)
    {
        int[] order = Enumerable.Range(0, options.Count).OrderBy(i => options[i].Count).ToArray();
        Spot[] placed = new Spot[options.Count];
        Spot[] best = null;
        float bestCost = float.MaxValue;
        int budget = SEARCH_BUDGET;
        int count = 0;
        foreach (List<Spot> list in options)
            foreach (Spot spot in list)
                spot.Id = count++;
        sbyte[] known = new sbyte[count * count]; // each pair's clash, worked out once: 1 clear, 2 clashing

        bool Clashes(Spot a, Spot b)
        {
            int at = a.Id * count + b.Id;
            if (known[at] == 0)
                known[at] = known[b.Id * count + a.Id] = (sbyte)(Clash(a, b, gap) ? 2 : 1);
            return known[at] == 2;
        }

        void Step(int depth, float cost)
        {
            if (cost >= bestCost || --budget < 0)
                return;
            if (depth == order.Length)
            {
                best = (Spot[])placed.Clone();
                bestCost = cost;
                return;
            }
            foreach (Spot spot in options[order[depth]])
            {
                bool clashes = false;
                for (int i = 0; i < depth && !clashes; i++)
                    clashes = Clashes(spot, placed[order[i]]);
                if (clashes)
                    continue;
                placed[order[depth]] = spot;
                Step(depth + 1, cost + spot.Cost);
                placed[order[depth]] = null;
            }
        }

        Step(0, 0f);
        return best?.ToList();
    }

    // Whether two places can't both be used: their boxes within `gap`, a leader through the other's box, two leaders meeting
    static bool Clash(Spot a, Spot b, float gap)
    {
        if (a.Box.xMin < b.Box.xMax + gap && b.Box.xMin < a.Box.xMax + gap && a.Box.yMin < b.Box.yMax + gap && b.Box.yMin < a.Box.yMax + gap)
            return true;
        foreach ((Vector2 from, Vector2 to) s in a.Lines)
        {
            if (Cuts(s.from, s.to, b.Box, LINE_CLEAR))
                return true;
            foreach ((Vector2 from, Vector2 to) t in b.Lines)
                if (Cross(s.from, s.to, t.from, t.to) || Apart(s.from, s.to, t.from, t.to) < LINE_WIDTH + 4f)
                    return true;
        }
        foreach ((Vector2 from, Vector2 to) t in b.Lines)
            if (Cuts(t.from, t.to, a.Box, LINE_CLEAR))
                return true;
        return false;
    }

    /// <summary>Whether two segments meet: cross, touch (one ending on the other, a T) or overlap along one line</summary>
    internal static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        const float TOUCH = 0.5f;
        return Through(a, b, c, d) || Distance(a, c, d) < TOUCH || Distance(b, c, d) < TOUCH || Distance(c, a, b) < TOUCH || Distance(d, a, b) < TOUCH;
    }

    // Whether two segments cross properly, each from one side of the other to the other side
    static bool Through(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        float d1 = Turn(c, d, a), d2 = Turn(c, d, b), d3 = Turn(a, b, c), d4 = Turn(a, b, d);
        return d1 * d2 < 0f && d3 * d4 < 0f;
    }

    // How far apart two segments that don't cross come
    static float Apart(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        return Mathf.Min(Mathf.Min(Distance(a, c, d), Distance(b, c, d)), Mathf.Min(Distance(c, a, b), Distance(d, a, b)));
    }

    static float Turn(Vector2 p, Vector2 q, Vector2 r)
    {
        return (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
    }

    /// <summary>Whether a segment passes through a box grown by `clear`</summary>
    internal static bool Cuts(Vector2 a, Vector2 b, Rect box, float clear)
    {
        Rect r = new Rect(box.x - clear, box.y - clear, box.width + 2f * clear, box.height + 2f * clear);
        if (Mathf.Max(a.x, b.x) <= r.xMin || Mathf.Min(a.x, b.x) >= r.xMax || Mathf.Max(a.y, b.y) <= r.yMin || Mathf.Min(a.y, b.y) >= r.yMax)
            return false;
        if (Inside(a, r) || Inside(b, r))
            return true;
        Vector2 p = new Vector2(r.xMin, r.yMin), q = new Vector2(r.xMax, r.yMin), s = new Vector2(r.xMax, r.yMax), t = new Vector2(r.xMin, r.yMax);
        return Through(a, b, p, q) || Through(a, b, q, s) || Through(a, b, s, t) || Through(a, b, t, p) || Through(a, b, p, s) || Through(a, b, q, t);
    }

    static bool Inside(Vector2 p, Rect r)
    {
        return p.x > r.xMin && p.x < r.xMax && p.y > r.yMin && p.y < r.yMax;
    }

    /// <summary>How far a point is from a segment</summary>
    internal static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector2.Distance(p, a + ab * t);
    }

    static Rect Centred(Vector2 middle, Vector2 size)
    {
        return new Rect(middle - size * 0.5f, size);
    }

    // ---------------------------------------------------------------- what the tests read

    Label LabelIn(ControlsDevice device, string key)
    {
        Page page = pages[(int)device];
        return page == null ? null : page.Labels.Find(label => label.Key == key);
    }

    /// <summary>Where a word points on its pad picture, 0..1 (tests)</summary>
    internal List<Vector2> PointsOf(ControlsDevice device, string key)
    {
        Label label = LabelIn(device, key);
        return label == null ? new List<Vector2>() : new List<Vector2>(label.Points);
    }

    /// <summary>Where a word's leaders end (by its controls), in the picture's area (tests)</summary>
    internal List<Vector2> LineEnds(ControlsDevice device, string key)
    {
        Label label = LabelIn(device, key);
        List<Vector2> ends = new List<Vector2>();
        if (label == null || !label.Rect.gameObject.activeSelf)
            return ends;
        foreach ((Vector2 from, Vector2 to) line in label.Drawn)
            if (!label.Drawn.Any(other => Vector2.Distance(other.from, line.to) < 0.01f)) // an elbow's run ends where its slant starts
                ends.Add(line.to);
        return ends;
    }

    /// <summary>A 0..1 place on a pad picture in the picture's area (tests)</summary>
    internal Vector2 OnPicture(ControlsDevice device, Vector2 point)
    {
        Page page = pages[(int)device];
        return page.Picture.anchoredPosition + OnPicture(point, page.Picture.sizeDelta);
    }

    /// <summary>Every leader drawn on a pad picture (tests), in the picture's area: its ends and whose it is</summary>
    internal List<(Vector2 from, Vector2 to, string owner)> DrawnLines(ControlsDevice device)
    {
        List<(Vector2, Vector2, string)> lines = new List<(Vector2, Vector2, string)>();
        Page page = pages[(int)device];
        if (page != null)
            foreach (Label label in page.Labels)
                foreach ((Vector2 from, Vector2 to) line in label.Drawn)
                    lines.Add((line.from, line.to, label.Key));
        return lines;
    }

    /// <summary>Every word's box shown on a picture (with its chip on a pad), with whose it is (tests)</summary>
    internal List<(Rect box, string owner)> DrawnBoxes(ControlsDevice device)
    {
        List<(Rect, string)> boxes = new List<(Rect, string)>();
        Page page = pages[(int)device];
        if (page == null)
            return boxes;
        foreach (Label label in page.Labels)
        {
            if (!label.Rect.gameObject.activeSelf)
                continue;
            Rect box = Centred(label.Rect.anchoredPosition, label.Rect.sizeDelta);
            if (label.KeyName.gameObject.activeSelf)
                box.yMin -= KEY_SIZE + 4f;
            if (label.Chip != null && label.Chip.gameObject.activeSelf)
            {
                Rect chip = Centred(label.Chip.rectTransform.anchoredPosition, label.Chip.rectTransform.sizeDelta);
                box = Rect.MinMaxRect(Mathf.Min(box.xMin, chip.xMin), Mathf.Min(box.yMin, chip.yMin), Mathf.Max(box.xMax, chip.xMax), Mathf.Max(box.yMax, chip.yMax));
            }
            boxes.Add((box, label.Key));
        }
        return boxes;
    }

    /// <summary>A word's glyph chip on a pad picture, or null when it shows none (tests)</summary>
    internal Sprite ChipOf(ControlsDevice device, string key)
    {
        Label label = LabelIn(device, key);
        return label != null && label.Chip != null && label.Chip.gameObject.activeSelf ? label.Chip.sprite : null;
    }

    /// <summary>Where a pad picture is drawn in its area (tests)</summary>
    internal Rect PictureRect(ControlsDevice device)
    {
        RectTransform picture = pages[(int)device].Picture;
        return Centred(picture.anchoredPosition, picture.sizeDelta);
    }

    /// <summary>The keyboard's grid as drawn (tests): each control's word box and its caps (box and name), left to right</summary>
    internal List<(string key, Rect word, List<(Rect rect, string text)> caps)> KeyboardCells()
    {
        List<(string, Rect, List<(Rect, string)>)> cells = new List<(string, Rect, List<(Rect, string)>)>();
        Page page = pages[(int)ControlsDevice.Keyboard];
        if (page == null)
            return cells;
        foreach (Label label in page.Labels)
        {
            if (!label.Rect.gameObject.activeSelf)
                continue;
            List<(Rect, string)> caps = new List<(Rect, string)>();
            for (int i = 0; i < label.CapsShown; i++)
                caps.Add((Centred(label.Caps[i].Rect.anchoredPosition, label.Caps[i].Rect.sizeDelta), label.Caps[i].Text.text));
            cells.Add((label.Key, Centred(label.Rect.anchoredPosition, label.Rect.sizeDelta), caps));
        }
        return cells;
    }

    /// <summary>A word's text (tests)</summary>
    internal TMP_Text LabelOf(ControlsDevice device, string key)
    {
        Label label = LabelIn(device, key);
        return label == null ? null : label.Name;
    }

    /// <summary>The button's name a pad word shows for a control the picture doesn't draw (tests)</summary>
    internal TMP_Text KeyNameOf(ControlsDevice device, string key)
    {
        Label label = LabelIn(device, key);
        return label == null ? null : label.KeyName;
    }

    /// <summary>Every word on every picture: the screen's localized text</summary>
    internal IEnumerable<TMP_Text> Texts
    {
        get
        {
            foreach (Page page in pages)
                if (page != null)
                    foreach (Label label in page.Labels)
                        yield return label.Name;
        }
    }
}
