using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One line of the golden round's leaderboard: the seat, its place, the player's name and the score as the in-match scoreboard writes it</summary>
public readonly struct LeaderRow
{
    public readonly int Seat, Place;
    public readonly string Name, Figure;

    public LeaderRow(int seat, int place, string name, string figure)
    {
        Seat = seat;
        Place = place;
        Name = name;
        Figure = figure;
    }
}

/// <summary>
/// What the golden round's leaderboard says, with no scene: SceneManager gathers each seat's place, score and name and hands
/// them in. A row never carries a company name, the golden order's top value, who can still win or a gap to first
/// </summary>
public static class LoadingLeaderboardRules
{
    const string ELLIPSIS = "\u2026";

    /// <summary>Rows in placement order (a tie keeps seat order); Figure is the score exactly as the in-match scoreboard writes it</summary>
    public static List<LeaderRow> Rows(IReadOnlyList<(int seat, int place, int score, string name)> players, GameMode mode)
    {
        List<(int seat, int place, int score, string name)> sorted = new List<(int, int, int, string)>(players);
        sorted.Sort((a, b) => a.place != b.place ? a.place.CompareTo(b.place) : a.seat.CompareTo(b.seat));

        List<LeaderRow> rows = new List<LeaderRow>(sorted.Count);
        foreach ((int seat, int place, int score, string name) player in sorted)
            rows.Add(new LeaderRow(player.seat, player.place, player.name, Figure(mode, player.score)));
        return rows;
    }

    /// <summary>
    /// The score as the in-match scoreboard writes it. Infection's board rows show no number (they mark infected players
    /// instead), so there the row shows its points as a plain number: Infection is won on points. Hot Potato is won by being
    /// the last one in, not on points, so its rows have no figure at all (the place says who went out when)
    /// </summary>
    public static string Figure(GameMode mode, int score)
    {
        if (mode == GameMode.HotPotato)
            return "";
        string text = Scoreboard.ScoreText(mode, score);
        return text.Length > 0 ? text : score.ToString();
    }

    /// <summary>The seats' standings and names as tuples; a seat with no standing is left out (the scores may be missing)</summary>
    public static List<(int seat, int place, int score, string name)> Players(IEnumerable<int> seats,
        Func<int, (int place, int score)?> standing, Func<int, string> nameOf)
    {
        List<(int, int, int, string)> players = new List<(int, int, int, string)>();
        if (seats == null || standing == null || nameOf == null)
            return players;
        foreach (int seat in seats)
        {
            (int place, int score)? now = standing(seat);
            if (now.HasValue)
                players.Add((seat, now.Value.place, now.Value.score, nameOf(seat)));
        }
        return players;
    }

    // Whether the text before an index and the text after it belong together (joiners, variation marks, flag pairs)
    static bool Joins(string text, int at)
    {
        const char ZWJ = '\u200D';
        char before = text[at - 1], after = text[at];
        if (before == ZWJ || after == ZWJ || after == '\uFE0F' || after == '\uFE0E')
            return true;
        if (!IsRegional(text, at))
            return false;
        int run = 0; // regional indicators just before the index
        for (int i = at; i >= 2 && IsRegional(text, i - 2) && char.IsLowSurrogate(text[i - 1]); i -= 2)
            run++;
        return run % 2 == 1;
    }

    static bool IsRegional(string text, int at)
    {
        if (at + 1 >= text.Length || !char.IsHighSurrogate(text[at]) || !char.IsLowSurrogate(text[at + 1]))
            return false;
        int code = char.ConvertToUtf32(text[at], text[at + 1]);
        return code >= 0x1F1E6 && code <= 0x1F1FF;
    }

    /// <summary>A name cut to fit: unchanged when it fits at the smallest size, else its longest start that fits with "…" after it</summary>
    public static string Fit(string name, Func<string, float> widthAtFloor, float room)
    {
        if (string.IsNullOrEmpty(name) || widthAtFloor(name) <= room)
            return name;

        // Cut between whole characters: a letter keeps its accents, an emoji its joined parts, a flag both halves
        int[] starts = StringInfo.ParseCombiningCharacters(name);
        for (int i = starts.Length - 1; i > 0; i--)
        {
            int at = starts[i];
            if (Joins(name, at))
                continue;
            string cut = name.Substring(0, at).TrimEnd() + ELLIPSIS;
            if (widthAtFloor(cut) <= room)
                return cut;
        }
        return ELLIPSIS;
    }
}

/// <summary>
/// The golden round loading page's leaderboard: one row per player in placement order, each with its place, the ghost in the
/// player's colour (SeatPortrait, as the player strip's cards), the name, the seat label and the money. It only draws what
/// LoadingLeaderboardRules says; Clear gives the portraits' pictures back
/// </summary>
public sealed class LoadingLeaderboard : MonoBehaviour
{
    const float ROW_MAX = 124f, ROW_GAP = 14f, PAD = 14f, PLACE_WIDTH = 70f, FIGURE_WIDTH = 270f, STRIPE = 8f, ACCENT_ROOM = 8f;
    const float NAME_SIZE = 44f, NAME_FLOOR = 26f, SEAT_SIZE = 26f, SEAT_FLOOR = 16f, FIGURE_SIZE = 56f, FIGURE_FLOOR = 30f, PLACE_SIZE = 64f;

    static readonly Color DARK = new Color(0.165f, 0.051f, 0.333f, 0.65f);

    sealed class Row
    {
        public int Seat;
        public RectTransform Rect;
        public SeatPortrait Portrait;
        public TMP_Text Place, Name, SeatLabel, Figure;
        public GameObject Badge;
    }

    readonly List<Row> rows = new List<Row>();
    Transform portraits;
    TMP_Text measurer;

    internal int Rows => rows.Count;

    /// <summary>The seats shown, top to bottom</summary>
    internal List<int> Seats => rows.ConvertAll(r => r.Seat);

    /// <summary>One row per entry, in the order given; a seat the roster no longer has gets no row</summary>
    public void Show(List<LeaderRow> entries, PlayerRoster roster)
    {
        Clear();
        if (entries == null || roster == null)
            return;

        List<LeaderRow> shown = entries.FindAll(e => e.Seat >= 0 && e.Seat < Constants.MAX_PLAYERS && roster[e.Seat] != null);
        if (shown.Count == 0)
            return;

        Vector2 area = ((RectTransform)transform).rect.size;
        float height = Mathf.Min(ROW_MAX, (area.y - (shown.Count - 1) * ROW_GAP) / shown.Count);
        for (int i = 0; i < shown.Count; i++)
            rows.Add(NewRow(shown[i], roster[shown[i].Seat], new Vector2(0f, -i * (height + ROW_GAP)), new Vector2(area.x, height)));
    }

    /// <summary>Every row gone, the portraits' pictures given back</summary>
    public void Clear()
    {
        foreach (Row row in rows)
        {
            row.Portrait.Free();
            Discard(row.Rect.gameObject);
        }
        rows.Clear();
        if (portraits != null)
            Discard(portraits.gameObject);
        portraits = null;
    }

    /// <summary>Each frame: the portraits and the colourblind badges</summary>
    internal void Tick()
    {
        foreach (Row row in rows)
        {
            row.Portrait.Tick();
            row.Badge.SetActive(Colourblind.On);
        }
    }

    Row NewRow(LeaderRow entry, PlayerSlot slot, Vector2 at, Vector2 size)
    {
        Row row = new Row { Seat = entry.Seat };
        Image back = Box(transform, "Row " + (entry.Place), at, size);
        back.sprite = GameCard.Rounded();
        back.type = Image.Type.Sliced;
        back.color = DARK;
        row.Rect = back.rectTransform;

        float portraitSize = size.y - 2f * PAD;
        float portraitLeft = PAD + PLACE_WIDTH;
        if (portraits == null)
            portraits = new GameObject("Leaderboard Portraits").transform; // off the canvas: its scale would shrink the ghost
        row.Portrait = SeatPortrait.Of(slot, row.Rect, portraits, new Vector2(portraitLeft, -PAD), portraitSize);
        Box(row.Rect, "Colour", new Vector2(0f, -PAD), new Vector2(STRIPE, portraitSize)).color = row.Portrait.Colour;

        row.Place = Words(row.Rect, "Place", PLACE_SIZE, PLACE_SIZE, Color.white, new Vector2(PAD, 0f), new Vector2(PLACE_WIDTH - 8f, size.y), TextAlignmentOptions.Center);
        row.Place.text = entry.Place.ToString();

        row.Badge = NewBadge(row.Rect, entry.Seat, new Vector2(portraitLeft + portraitSize - 18f, -(PAD + portraitSize - 18f)));

        float textLeft = portraitLeft + portraitSize + 20f;
        float figureLeft = size.x - PAD - FIGURE_WIDTH;
        bool hasFigure = !string.IsNullOrEmpty(entry.Figure);
        float textWidth = (hasFigure ? figureLeft - 16f : size.x - PAD) - textLeft; // no figure (Hot Potato): the names take its room
        row.Figure = Words(row.Rect, "Figure", FIGURE_SIZE, FIGURE_FLOOR, GameCard.GOLD, new Vector2(figureLeft, 0f), new Vector2(FIGURE_WIDTH, size.y), TextAlignmentOptions.Right);
        row.Figure.text = entry.Figure;
        row.Figure.gameObject.SetActive(hasFigure);

        // The name starts a little lower than the row's padding: the marks drawn over its capitals (Ő, Ű) then stay inside the row
        float nameHeight = (size.y - 2f * PAD) * 0.58f;
        row.Name = Words(row.Rect, "Name", NAME_SIZE, NAME_FLOOR, Color.white, new Vector2(textLeft, -(PAD + ACCENT_ROOM)), new Vector2(textWidth, nameHeight - ACCENT_ROOM), TextAlignmentOptions.Left);
        row.Name.text = LoadingLeaderboardRules.Fit(entry.Name, WidthAtFloor, textWidth);
        row.SeatLabel = Words(row.Rect, "Seat", SEAT_SIZE, SEAT_FLOOR, GameCard.GOLD, new Vector2(textLeft, -(PAD + nameHeight)), new Vector2(textWidth, size.y - 2f * PAD - nameHeight), TextAlignmentOptions.Left);
        row.SeatLabel.text = PlayerNames.Fallback(entry.Seat);
        return row;
    }

    // A name's width at the smallest size it shrinks to: a name that fits there never needs more than an ellipsis from TMP
    float WidthAtFloor(string text)
    {
        if (measurer == null)
        {
            measurer = Words((RectTransform)transform, "Measure", NAME_FLOOR, NAME_FLOOR, Color.clear, Vector2.zero, new Vector2(10f, 10f), TextAlignmentOptions.Left);
            measurer.enableAutoSizing = false;
            measurer.fontSize = NAME_FLOOR;
            measurer.gameObject.SetActive(false);
        }
        return measurer.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x;
    }

    static GameObject NewBadge(RectTransform parent, int seat, Vector2 at)
    {
        const float SIZE = 30f;
        Image badge = Box(parent, "Seat Badge", at, new Vector2(SIZE, SIZE));
        badge.sprite = Colourblind.BadgeOf(seat);
        TMP_Text number = Words(badge.rectTransform, "Number", 20f, 20f, Colourblind.INK, Vector2.zero, new Vector2(SIZE, SIZE), TextAlignmentOptions.Center);
        number.enableAutoSizing = false;
        number.text = (seat + 1).ToString();
        badge.gameObject.SetActive(Colourblind.On);
        return badge.gameObject;
    }

    static Image Box(Transform parent, string name, Vector2 at, Vector2 size)
    {
        Image image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        RectTransform rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = at;
        rect.sizeDelta = size;
        image.raycastTarget = false;
        return image;
    }

    // One line of words that shrink to their box (a name that still does not fit was cut by Fit first)
    static TMP_Text Words(RectTransform parent, string name, float size, float smallest, Color colour, Vector2 at, Vector2 box, TextAlignmentOptions align)
    {
        TMP_Text text = GameCard.Words(parent, name, size, colour);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = at;
        rect.sizeDelta = box;
        text.alignment = align;
        text.enableWordWrapping = false;
        text.richText = false; // a Steam name is the player's own: never read as markup
        text.enableAutoSizing = true;
        text.fontSizeMin = smallest;
        text.fontSizeMax = size;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    static void Discard(GameObject piece)
    {
        if (piece == null)
            return;
        piece.SetActive(false);
        if (Application.isPlaying)
            Destroy(piece);
        else
            DestroyImmediate(piece);
    }

    void OnDestroy()
    {
        Clear();
    }

    // ---- What tests and the fit check read ----

    /// <summary>Every localized text on the leaderboard: names are the players', the rest numbers and seat labels</summary>
    internal IReadOnlyList<TMP_Text> Texts
    {
        get
        {
            List<TMP_Text> texts = new List<TMP_Text>();
            foreach (Row row in rows)
            {
                texts.Add(row.Place);
                texts.Add(row.Name);
                texts.Add(row.SeatLabel);
                texts.Add(row.Figure);
            }
            return texts;
        }
    }

    internal TMP_Text NameOf(int row) => rows[row].Name;
    internal TMP_Text FigureOf(int row) => rows[row].Figure;
    internal TMP_Text SeatLabelOf(int row) => rows[row].SeatLabel;
    internal TMP_Text PlaceOf(int row) => rows[row].Place;
    internal SeatPortrait PortraitOf(int row) => rows[row].Portrait;
}
