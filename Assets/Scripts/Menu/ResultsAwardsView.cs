using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>What a results card says about its player's rematch vote</summary>
public enum VoteMark { None, Ready, Out }

/// <summary>
/// The players' cards on the results screen, built by code (no prefab edits): one under each ghost on the podium, along
/// the bottom of the screen, so the podium itself stays clear. A card has
/// - the player's picture (their Steam picture, or their ghost: as the scoreboard shows them) in a frame of their
///   place's colour (gold, silver, bronze, grey), with their name and score beside it;
/// - their award, filling the rest of the card: its joke name over its plain count (AwardRules);
/// - a READY or OUT tag on its top edge once the rematch vote opens (ResultsVoteView).
/// The winner's card is a little bigger, edged in gold. The cards slide up one after another, the winner's last.
/// The scene's own scores (a number in a purple box per player) say where each ghost stands: each card is centred on
/// its score, and the scores themselves, their boxes and the big title are restyled (the title goes to the top of the
/// screen, on one line). The scores are in finishing order, so each card is told which seat its score shows. Awards
/// that arrive after the cards are up still show (Follow). See docs/superpowers/specs/2026-10-24-awards-design.md
/// </summary>
public class ResultsAwardsView : MonoBehaviour
{
    // Sizes in the canvas's 1920 x 1080
    internal const float WIDTH = 300f;
    internal const float HEIGHT = 250f;
    internal const float PROMPT_STRIP = 44f; // the rematch prompts' line along the bottom edge (ResultsVoteView): the cards rest on it
    const float BOTTOM = 20f + PROMPT_STRIP; // the cards' gap from the bottom of the screen
    const float EDGE = 12f;            // ...and at least this from its sides
    const float PAD = 12f;
    const float PICTURE = 76f;         // the player's picture, framed
    const float FRAME = 4f;
    const float HEADER = 84f;
    const float AWARD = 128f;          // the award's block: the rest of the card under the header
    const float WINNER_SCALE = 1.07f;
    const float SLIDE = 46f;           // how far below its place a card starts
    const float APPEAR = 0.35f;        // seconds a card takes to arrive
    const float STAGGER = 0.16f;       // ...and how long after the card before it
    const float TITLE_TOP = 26f;
    internal const float CARD_GAP = 22f; // between two cards side by side
    static readonly Vector2 TITLE_SIZE = new Vector2(820f, 72f); // clear of the rematch prompts in the top-left corner
    static readonly Vector2 HEADLINE_SIZE = new Vector2(500f, 40f);
    const float TOO_CLOSE_TOP = 150f;  // TOO CLOSE TO CALL: its top edge's gap from the top of the screen, under the title and headline
    const float TOO_CLOSE_TOP_STAGE = 330f; // ...on the courtyard's stage: under its banner, which the title would cover (film 2026-12-20)
    const float TOO_CLOSE_SIZE = 84f;
    const float TOO_CLOSE_PULSE = 9.4f; // radians a second: about 1.5 pulses a second
    static readonly Vector2 TOO_CLOSE_BOX = new Vector2(1200f, 100f);

    static readonly Color PANEL = new Color(0.07f, 0.05f, 0.11f, 0.86f);
    static readonly Color WINNER_PANEL = new Color(0.1f, 0.07f, 0.16f, 1f);
    static readonly Color GOLD = new Color(1f, 0.82f, 0.25f);
    static readonly Color MONEY = new Color(0.85f, 0.78f, 1f);
    static readonly Color RULE = new Color(1f, 1f, 1f, 0.16f);
    static readonly Color INK = new Color(0.06f, 0.05f, 0.08f, 1f);
    static readonly Color READY = new Color(0.25f, 0.82f, 0.42f);
    static readonly Color OUT = new Color(0.9f, 0.3f, 0.3f);
    static readonly Color[] MEDALS =
    {
        GOLD, new Color(0.82f, 0.85f, 0.9f), new Color(0.83f, 0.55f, 0.32f), new Color(0.5f, 0.52f, 0.6f),
    };
    const float GONE = 0.5f;    // the card of a player who left the vote
    // A card up without its score (a finalist's, in the reveal's stand-off) is framed in this, not its place's medal: the
    // gold or silver would name the winner before the Winner beat (film 2026-12-21)
    static readonly Color UNPLACED = new Color(0.62f, 0.56f, 0.78f);

    Card[] cards;
    readonly List<MoneySource> shown = new List<MoneySource>();
    TMP_Text[] scores;
    TMP_Text title;     // the scene's big title, moved to the top (null without one)
    TMP_Text headline;  // the mode's name, small, under the title
    TMP_Text tooClose;  // TOO CLOSE TO CALL, big, top centre, for a close finish's stand-off
    bool tooCloseOn;
    bool titleHidden;   // the stage's banner has the title and the mode's name (HideScreenTitle)
    bool awardsHeld;
    System.Func<int, float?> under; // where each card stands, as a share of the screen's width (PlaceUnder)
    int[] counting = new int[0];    // the cards CountUp is counting
    float countClock, countSeconds, countStall;
    GameMode mode = GameMode.Standard;
    int[] following;    // the seats Follow shows, while it listens
    bool listening;
    float clock;        // seconds since the cards were first shown

    class Card
    {
        public GameObject Root;
        public RectTransform Rect;
        public CanvasGroup Fade;
        public Image Frame;
        public GameObject Edge;   // the gold edge a winner's card wears (off on the rest)
        public Image Panel;
        public bool Winner;       // first place, tied or not: gold edge and bigger, once its score shows
        public Color Medal;       // its place's colour, framing its picture once its score shows
        public RawImage Picture;
        public System.Func<Texture> PictureOf; // asked each frame: a Steam picture can arrive late
        public TMP_Text Player, Money, Award, Line, Vote;
        public GameObject VoteTag;
        public Image VoteBack;
        public GameObject AwardBlock;
        public RectTransform AwardRect;
        public TMP_Text[] Labels, Amounts;   // the breakdown's halves, in reading order (made once, reused)
        public string Breakdown = "";        // the breakdown as text, "" with nothing to show
        public float Extra;                  // how much taller than HEIGHT the breakdown makes the card
        public bool Scored = true;           // whether its score shows: its breakdown waits for it (Prepare: not yet)
        public bool HasBoard;                // whether awards came for it (Board, Seat: the last), kept for its score
        public AwardBoard Board;
        public int Seat;
        public Vector2 Home;      // where it rests, in the cards' space
        public float Delay;       // seconds after the first card before it slides in
        public bool Named;        // whether Prepare has filled its header
        public bool Left;
        public string MoneyText = "";  // the score as it reads once shown
        public bool AwardPending;      // an award is in, but held back
        public bool AwardWaiting;      // ...and released, waiting for its turn
        public float AwardAt;          // when it shows
    }

    /// <summary>Builds a card for each score (hidden until shown), in the scores' font</summary>
    public static ResultsAwardsView Build(Transform parent, TMP_Text[] scores)
    {
        GameObject root = new GameObject("Results Cards", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        ResultsAwardsView view = root.AddComponent<ResultsAwardsView>();
        TMP_FontAsset font = scores.Length > 0 && scores[0] != null ? scores[0].font : null;

        view.scores = scores;
        view.cards = new Card[scores.Length];
        view.title = TitleBeside(parent, scores);
        view.headline = Text(root.transform, "Mode", font, 34f, GOLD, TextAlignmentOptions.Center);
        view.headline.rectTransform.sizeDelta = HEADLINE_SIZE;
        view.headline.gameObject.SetActive(false);
        view.tooClose = Text(root.transform, "Too Close", font, TOO_CLOSE_SIZE, GOLD, TextAlignmentOptions.Center);
        view.tooClose.rectTransform.sizeDelta = TOO_CLOSE_BOX;
        view.tooClose.gameObject.SetActive(false);
        for (int i = 0; i < scores.Length; i++)
        {
            if (scores[i] == null)
                continue;
            HideOldScore(scores[i]);
            view.cards[i] = MakeCard(root.transform, i, font);
        }
        SetLayer(root.transform, scores.Length > 0 && scores[0] != null ? scores[0].gameObject.layer : parent.gameObject.layer);
        view.Place();
        return view;
    }

    // The scene's score is only a marker now: its number and the box behind it don't draw
    static void HideOldScore(TMP_Text score)
    {
        score.enabled = false;
        foreach (Transform child in score.transform)
        {
            if (child.GetComponent<Image>() != null)
                child.gameObject.SetActive(false);
        }
    }

    // The big title: the one text beside the scores, or beside their box, that isn't a score
    static TMP_Text TitleBeside(Transform parent, TMP_Text[] scores)
    {
        Transform box = scores.Length > 0 && scores[0] != null ? scores[0].transform.parent : null;
        foreach (Transform among in new[] { box, parent })
        {
            if (among == null)
                continue;
            foreach (Transform child in among)
            {
                TMP_Text text = child.GetComponent<TMP_Text>();
                if (text != null && System.Array.IndexOf(scores, text) < 0)
                    return text;
            }
        }
        return null;
    }

    // Everything the view makes is drawn with the results' own elements
    static void SetLayer(Transform box, int layer)
    {
        box.gameObject.layer = layer;
        foreach (Transform child in box)
            SetLayer(child, layer);
    }

    static Card MakeCard(Transform parent, int place, TMP_FontAsset font)
    {
        Card card = new Card();
        card.Root = new GameObject("Card " + (place + 1), typeof(RectTransform));
        card.Rect = (RectTransform)card.Root.transform;
        card.Rect.SetParent(parent, false);
        card.Rect.anchorMin = card.Rect.anchorMax = new Vector2(0.5f, 0.5f);
        card.Rect.pivot = new Vector2(0.5f, 0f);
        card.Rect.sizeDelta = new Vector2(WIDTH, HEIGHT);
        card.Rect.localScale = Vector3.one * (place == 0 ? WINNER_SCALE : 1f);
        card.Fade = card.Root.AddComponent<CanvasGroup>();
        card.Fade.interactable = card.Fade.blocksRaycasts = false;

        // The gold edge (on a winner's card: any card can be one, in a tie for first), then the panel
        Image edge = Box(card.Rect, "Gold Edge", CardPanel.Get(), GOLD, true);
        Stretch(edge, -4f);
        card.Edge = edge.gameObject;
        card.Winner = place == 0;
        card.Edge.SetActive(card.Winner);
        // (solid on a winner's, or the gold behind would tint it)
        card.Panel = Box(card.Rect, "Panel", CardPanel.Get(), place == 0 ? WINNER_PANEL : PANEL, true);
        Stretch(card.Panel, 0f);

        // The header: the picture in its place's colour, then the name over the score
        card.Medal = MEDALS[Mathf.Clamp(place, 0, MEDALS.Length - 1)];
        card.Frame = Box(card.Rect, "Picture Frame", CardPanel.Get(), card.Medal, true);
        At(card.Frame.rectTransform, PAD, -PAD - (HEADER - PICTURE) / 2f, PICTURE, PICTURE);
        card.Picture = new GameObject("Picture", typeof(RectTransform)).AddComponent<RawImage>();
        card.Picture.transform.SetParent(card.Frame.transform, false);
        Stretch(card.Picture.rectTransform, FRAME);
        card.Picture.raycastTarget = false;
        card.Picture.enabled = false;
        float textLeft = PAD + PICTURE + 12f;
        card.Player = Text(card.Rect, "Player", font, 28f, Color.white, TextAlignmentOptions.BottomLeft);
        At(card.Player.rectTransform, textLeft, -PAD, WIDTH - textLeft - PAD, 36f);
        card.Money = Text(card.Rect, "Money", font, 46f, MONEY, TextAlignmentOptions.TopLeft);
        At(card.Money.rectTransform, textLeft, -PAD - 34f, WIDTH - textLeft - PAD, HEADER - 34f);

        At(Box(card.Rect, "Rule", null, RULE, false).rectTransform, PAD, -PAD - HEADER - 2f, WIDTH - 2f * PAD, 2f);

        // The breakdown: up to four sources, two to a row, under the rule (label left, amount right in each half)
        float half = (WIDTH - 2f * PAD) / 2f;
        card.Labels = new TMP_Text[MoneyRules.SOURCES];
        card.Amounts = new TMP_Text[MoneyRules.SOURCES];
        for (int i = 0; i < MoneyRules.SOURCES; i++)
        {
            float x = PAD + (i % 2) * half + (i % 2 == 0 ? 0f : 6f);
            float y = BreakdownTop(i / 2);
            card.Labels[i] = Text(card.Rect, "Source " + i, font, BreakdownRules.TEXT, MONEY, TextAlignmentOptions.MidlineLeft);
            At(card.Labels[i].rectTransform, x, y, half - 6f, BreakdownRules.ROW);
            card.Amounts[i] = Text(card.Rect, "Amount " + i, font, BreakdownRules.TEXT, MONEY, TextAlignmentOptions.MidlineRight);
            At(card.Amounts[i].rectTransform, x, y, half - 6f, BreakdownRules.ROW);
            card.Labels[i].gameObject.SetActive(false);
            card.Amounts[i].gameObject.SetActive(false);
        }

        // The award
        card.AwardBlock = new GameObject("Award", typeof(RectTransform));
        RectTransform award = (RectTransform)card.AwardBlock.transform;
        award.SetParent(card.Rect, false);
        card.AwardRect = award;
        At(award, PAD, AwardTop(0f), WIDTH - 2f * PAD, AWARD);
        card.Award = Text(award, "Name", font, 50f, GOLD, TextAlignmentOptions.Bottom);
        At(card.Award.rectTransform, 0f, -6f, WIDTH - 2f * PAD, 66f);
        card.Line = Text(award, "Line", font, 30f, Color.white, TextAlignmentOptions.Top);
        At(card.Line.rectTransform, 0f, -74f, WIDTH - 2f * PAD, 44f);

        // The vote's tag, half over the top edge
        card.VoteBack = Box(card.Rect, "Vote", CardPanel.Get(), READY, true);
        card.VoteTag = card.VoteBack.gameObject;
        RectTransform tag = card.VoteBack.rectTransform;
        tag.anchorMin = tag.anchorMax = new Vector2(1f, 1f);
        tag.pivot = new Vector2(1f, 0.5f);
        tag.anchoredPosition = new Vector2(-10f, 0f);
        tag.sizeDelta = new Vector2(116f, 36f);
        card.Vote = Text(tag, "Label", font, 24f, INK, TextAlignmentOptions.Center);
        Stretch(card.Vote.rectTransform, 5f);
        card.VoteTag.SetActive(false);

        card.AwardBlock.SetActive(false);
        card.Root.SetActive(false);
        return card;
    }

    // From the card's top: a breakdown row's top, and the award block's (under the breakdown's rows)
    static float BreakdownTop(int row) { return -PAD - HEADER - 5f - row * BreakdownRules.ROW; }
    static float AwardTop(float extra) { return -PAD - HEADER - 8f - extra; }

    /// <summary>The card of a score (finishing order); tests</summary>
    internal GameObject CardOf(int score) { return cards[score]?.Root; }
    internal string PlayerName(int score) { return cards[score].Player.text; }
    internal string Money(int score) { return cards[score].Money.text; }
    internal Texture Picture(int score) { return cards[score].Picture.enabled ? cards[score].Picture.texture : null; }
    internal Color FrameColour(int score) { return cards[score].Frame.color; }
    internal Color PanelColour(int score) { return cards[score].Panel.color; }
    internal string AwardName(int score) { return cards[score].Award.text; }
    internal string AwardLine(int score) { return cards[score].Line.text; }
    internal bool AwardShown(int score) { return cards[score].AwardBlock.activeSelf; }
    internal string VoteText(int score) { return cards[score].VoteTag.activeSelf ? cards[score].Vote.text : ""; }
    internal string BreakdownText(int score) { return cards[score].Breakdown; }
    internal float CardHeight(int score) { return cards[score].Rect.sizeDelta.y; }
    internal int RowsShown(int score) { int shown = 0; foreach (TMP_Text label in cards[score].Labels) if (label.gameObject.activeSelf) shown++; return shown; }
    internal TMP_Text Title => title;
    internal string Headline => headline.gameObject.activeSelf ? headline.text : "";
    internal TMP_Text TooCloseText => tooClose;

    /// <summary>
    /// The mode the cards are of: its name shows under the title, and the money breakdown only in a mode won on money
    /// (the awards the mode gives are picked with it: AwardRules.Fits)
    /// </summary>
    public void SetMode(GameMode played)
    {
        mode = played;
        headline.text = Loc.Get(ResultsScoreRules.HeadlineKey(played));
        headline.gameObject.SetActive(!titleHidden);
    }

    /// <summary>The scene's title and the mode's name aren't drawn: the stage's banner has them</summary>
    public void HideScreenTitle()
    {
        titleHidden = true;
        if (title != null)
            title.enabled = false;
        headline.gameObject.SetActive(false);
    }

    /// <summary>
    /// A score's player: the card comes up with their picture (asked each frame until there is one: null shows the
    /// frame alone) framed in their finishing place's colour (1 = first; ties share one), name and score. A seat of -1
    /// is nobody: no card. Prepare and Reveal in one, the cards arriving one after another (the no-stage results)
    /// </summary>
    public void ShowPlayer(int score, int seat, int place, string player, string money, System.Func<Texture> picture = null)
    {
        Prepare(score, seat, place, player, money, picture);
        Card card = CardAt(score);
        if (card != null && card.Named)
            Show(card, true, true);
    }

    /// <summary>
    /// Fills a score's card (picture, name, place's colour, score) and shows nothing: Reveal brings it up (the place's
    /// colour, as the gold edge, only once its score shows). A seat of
    /// -1 is nobody: no card
    /// </summary>
    public void Prepare(int score, int seat, int place, string player, string money, System.Func<Texture> picture = null)
    {
        Card card = CardAt(score);
        if (card == null)
            return;
        if (seat < 0)
        {
            card.Named = false;
            card.Root.SetActive(false);
            return;
        }
        card.Medal = MEDALS[Mathf.Clamp(place - 1, 0, MEDALS.Length - 1)];
        card.PictureOf = picture;
        ShowPicture(card);
        card.Player.text = player;
        card.Money.text = money;
        card.MoneyText = money;
        card.Named = true;
        card.Winner = place == 1; // every player tied for first is a winner
        Score(card, false); // its frame, panel, edge, size and breakdown wait for its score
    }

    /// <summary>The prepared card pops up now; without its score the money slot stays empty (ShowScore fills it)</summary>
    public void Reveal(int score, bool withScore)
    {
        Card card = CardAt(score);
        if (card != null && card.Named)
            Show(card, withScore, false);
    }

    /// <summary>A revealed card's score appears</summary>
    public void ShowScore(int score)
    {
        Card card = CardAt(score);
        if (card != null && card.Named)
        {
            card.Money.text = card.MoneyText;
            Score(card, true);
        }
    }

    // Whether a card's score shows, and with it its place's look (Crown) and where its money came from: the breakdown's
    // amounts add up to its score and its rows set its height, so a card without its score shows neither (review
    // 2026-12-21: the stand-off cards gave the winner away)
    void Score(Card card, bool on)
    {
        card.Scored = on;
        Crown(card, on);
        LayBreakdown(card);
    }

    // A card wears its place only with its score: the medal frame, and on a winner's the gold edge, size and darker
    // panel. Up without it (the reveal's stand-off) it looks like every other finalist's, or it would give the winner away
    // before the Winner beat (film 2026-12-20, 2026-12-21). Every card tied for first is a winner's (spec: "every card
    // showing first place")
    static void Crown(Card card, bool on)
    {
        bool gold = on && card.Winner;
        card.Edge.SetActive(gold);
        card.Rect.localScale = Vector3.one * (gold ? WINNER_SCALE : 1f);
        card.Frame.color = on ? card.Medal : UNPLACED;
        card.Panel.color = gold ? WINNER_PANEL : PANEL;
    }

    /// <summary>Whether scores are counting up (CountUp, until FinishCount; tests)</summary>
    internal bool Counting => counting.Length > 0;

    /// <summary>Whether a score's card wears the winner's gold edge (tests)</summary>
    internal bool Crowned(int score) { Card card = CardAt(score); return card != null && card.Edge != null && card.Edge.activeSelf; }

    /// <summary>
    /// These cards' scores count up together from 0 (over seconds), neck and neck: one number on all, climbing towards
    /// the lowest of their scores and stalling at stallShare (0.9) of it. FinishCount ends it
    /// </summary>
    public void CountUp(int[] scores, float seconds, float stallShare)
    {
        counting = (int[])scores.Clone();
        countClock = 0f;
        countSeconds = Mathf.Max(0.01f, seconds);
        countStall = Mathf.Clamp01(stallShare);
        Count(0f);
    }

    /// <summary>Every counting score jumps to its real text</summary>
    public void FinishCount()
    {
        foreach (int score in counting)
        {
            Card card = CardAt(score);
            if (card != null && card.Named)
                card.Money.text = card.MoneyText;
        }
        counting = new int[0];
    }

    /// <summary>
    /// While true, Show keeps the award blocks off the cards; setting it false shows them, one after another
    /// </summary>
    public bool AwardsHeld
    {
        get { return awardsHeld; }
        set
        {
            if (awardsHeld == value)
                return;
            awardsHeld = value;
            if (!value)
                ReleaseAwards();
        }
    }

    /// <summary>
    /// Each card stands at the x (0 = the screen's left edge, 1 = its right) the function gives for its score, kept on
    /// the screen; a null leaves that card on its score's marker, as the cards were
    /// </summary>
    public void PlaceUnder(System.Func<int, float?> viewportX)
    {
        under = viewportX;
    }

    float TooCloseTop => under != null ? TOO_CLOSE_TOP_STAGE : TOO_CLOSE_TOP;

    /// <summary>TOO CLOSE TO CALL, large, top centre, for a close finish's stand-off: it pulses, or under Reduce motion shows steady</summary>
    public void TooClose(bool on)
    {
        tooCloseOn = on;
        tooClose.gameObject.SetActive(on);
        if (on)
        {
            tooClose.text = Loc.Get("results.tooclose");
            Pulse();
        }
    }

    Card CardAt(int score) { return score >= 0 && score < cards.Length ? cards[score] : null; }

    // The card comes up, with or without its score; a card already up only changes its score
    void Show(Card card, bool withScore, bool staggered)
    {
        card.Money.text = withScore ? card.MoneyText : "";
        Score(card, withScore);
        Raise(card, staggered);
    }

    /// <summary>
    /// Shows the awards: each score's card is its seat's (seatOfScore[i]; -1: no card). A seat
    /// without an award keeps its card, with no award on it
    /// </summary>
    public void Show(AwardBoard board, int[] seatOfScore)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            Card card = cards[i];
            if (card == null)
                continue;
            int seat = seatOfScore != null && i < seatOfScore.Length ? seatOfScore[i] : -1;
            if (seat < 0)
            {
                card.Root.SetActive(false);
                continue;
            }
            // A prepared card comes up with its player (ShowPlayer, or the reveal's Reveal), never with the awards
            if (!card.Named)
            {
                card.Player.text = "P" + (seat + 1);
                card.Money.text = scores[i] != null ? scores[i].text : "";
                Raise(card, true);
            }

            Award award = board.AwardOf(seat);
            card.AwardPending = awardsHeld && award != Award.None;
            card.AwardWaiting = false;
            card.AwardBlock.SetActive(!awardsHeld && award != Award.None);
            card.Award.text = AwardRules.Name(award);
            card.Line.text = AwardRules.Line(award, board.CountOf(seat));
            ShowBreakdown(card, board, seat);
        }
    }

    // The sources that paid, two to a row under the rule; the card grows by the rows (upward: its pivot is its bottom
    // edge) and the award keeps its place against the bottom. Set from scratch each time, so a second Show never stacks
    void ShowBreakdown(Card card, AwardBoard board, int seat)
    {
        card.Board = board;
        card.Seat = seat;
        card.HasBoard = true;
        LayBreakdown(card);
    }

    // The card's rows and height as its awards and score stand now: none without awards, in a mode that isn't won on
    // money (where money came from says nothing there), or before its score shows (Score)
    void LayBreakdown(Card card)
    {
        shown.Clear();
        if (card.HasBoard && card.Scored && ResultsScoreRules.MoneyWon(mode))
            BreakdownRules.Shown(card.Board, card.Seat, shown);
        card.Extra = BreakdownRules.ExtraHeight(shown.Count);
        card.Rect.sizeDelta = new Vector2(WIDTH, HEIGHT + card.Extra);
        card.AwardRect.anchoredPosition = new Vector2(PAD, AwardTop(card.Extra));
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < MoneyRules.SOURCES; i++)
        {
            bool used = i < shown.Count;
            card.Labels[i].gameObject.SetActive(used);
            card.Amounts[i].gameObject.SetActive(used);
            if (!used)
                continue;
            string label = Loc.Get(BreakdownRules.Key(shown[i]));
            string amount = "$" + card.Board.MoneyOf(card.Seat, shown[i]);
            card.Labels[i].text = label;
            card.Amounts[i].text = amount;
            if (i > 0)
                text.Append(i % 2 == 0 ? "\n" : " | ");
            text.Append(label).Append(' ').Append(amount);
        }
        card.Breakdown = text.ToString();
    }

    // Each card's picture, as its source has it now
    void ShowPictures()
    {
        foreach (Card card in cards)
        {
            if (card != null && card.Root.activeSelf)
                ShowPicture(card);
        }
    }

    static void ShowPicture(Card card)
    {
        Texture shown = card.PictureOf != null ? card.PictureOf() : null;
        if (card.Picture.texture != shown)
            card.Picture.texture = shown;
        if (card.Picture.enabled != (shown != null))
            card.Picture.enabled = shown != null;
    }

    /// <summary>A score's player's rematch vote: READY, OUT (they left: the card fades), or nothing yet</summary>
    public void ShowVote(int score, VoteMark mark)
    {
        Card card = score >= 0 && score < cards.Length ? cards[score] : null;
        if (card == null)
            return;
        card.VoteTag.SetActive(mark != VoteMark.None);
        card.Left = mark == VoteMark.Out;
        if (mark == VoteMark.None)
            return;
        card.Vote.text = Loc.Get(mark == VoteMark.Ready ? "results.ready" : "results.out");
        card.VoteBack.color = mark == VoteMark.Ready ? READY : OUT;
    }

    /// <summary>
    /// The cards are up: shows the awards picked or heard this match, and any that arrive while they stay up (a client
    /// whose results opened before the host's awards reached it). Hide stops it
    /// </summary>
    public void Follow(int[] seatOfScore)
    {
        following = seatOfScore;
        if (!listening)
        {
            listening = true;
            AwardSync.Arrived += OnArrived;
        }
        if (AwardSync.HasLast)
            Show(AwardSync.Last, following);
    }

    /// <summary>Hides every card and the title (the results are done with) and stops following</summary>
    public void Hide()
    {
        StopFollowing();
        counting = new int[0];
        tooCloseOn = false;
        tooClose.gameObject.SetActive(false);
        foreach (Card card in cards)
        {
            if (card == null)
                continue;
            card.Root.SetActive(false);
            card.AwardPending = card.AwardWaiting = false;
            card.HasBoard = false; // a second results waits for its own awards
        }
        if (title != null)
            title.enabled = false;
        headline.gameObject.SetActive(false);
    }

    /// <summary>Every card at rest, as if it had finished arriving (tests)</summary>
    internal void Settle()
    {
        clock = 1000f;
        ApplyAwards();
        ShowPictures();
        Place();
        Move();
    }

    void OnArrived(AwardBoard board)
    {
        Show(board, following);
    }

    void StopFollowing()
    {
        if (listening)
            AwardSync.Arrived -= OnArrived;
        listening = false;
    }

    // AwardSync's events are static: a view left behind with its scene never keeps listening
    void OnDestroy()
    {
        StopFollowing();
    }

    // A card comes up: the first time, staggered it waits its turn (the last place first, the winner last), else it pops now
    void Raise(Card card, bool staggered)
    {
        if (card.Root.activeSelf)
            return;
        card.Root.SetActive(true);
        int place = System.Array.IndexOf(cards, card);
        card.Delay = clock + (staggered ? (cards.Length - 1 - place) * STAGGER : 0f);
        card.Fade.alpha = 0f;
    }

    void LateUpdate()
    {
        Tick(Time.unscaledDeltaTime);
    }

    /// <summary>One frame of the view, given the seconds that passed (tests drive it)</summary>
    internal void Tick(float seconds)
    {
        clock += seconds;
        Count(seconds);
        Pulse();
        ApplyAwards();
        ShowPictures();
        Place();
        Move();
    }

    // The counting scores, side by side: one number on all, climbing towards the lowest and stalling short of it, so
    // the leader never reads ahead before the winner beat
    void Count(float seconds)
    {
        if (counting.Length == 0)
            return;
        int lowest = int.MaxValue;
        foreach (int score in counting)
        {
            Card card = CardAt(score);
            if (card == null || !card.Named)
                return;
            lowest = Mathf.Min(lowest, CountValue(card.MoneyText));
        }
        countClock += seconds;
        float share = Mathf.Clamp01(countClock / countSeconds);
        int shown = Mathf.Min(Mathf.FloorToInt(lowest * share), Mathf.FloorToInt(lowest * countStall));
        foreach (int score in counting)
            cards[score].Money.text = CountText(cards[score].MoneyText, shown);
    }

    // A score's number: a time's seconds (1:23), else its first run of digits ($975, 975 PTS)
    static int CountValue(string text)
    {
        Match time = Regex.Match(text, "^([0-9]+):([0-9]{2})$");
        if (time.Success)
            return int.Parse(time.Groups[1].Value) * 60 + int.Parse(time.Groups[2].Value);
        Match digits = Regex.Match(text, "[0-9]+");
        return digits.Success && int.TryParse(digits.Value, out int value) ? value : 0;
    }

    // The same text with that number in its place
    static string CountText(string text, int value)
    {
        if (Regex.IsMatch(text, "^[0-9]+:[0-9]{2}$"))
            return DynamicNumberUI.TimerText(value);
        return new Regex("[0-9]+").Replace(text, value.ToString(), 1);
    }

    void Pulse()
    {
        if (!tooCloseOn)
            return;
        Color colour = tooClose.color;
        colour.a = Comfort.ReduceMotion ? 1f : 0.7f + 0.3f * Mathf.Sin(clock * TOO_CLOSE_PULSE);
        tooClose.color = colour;
    }

    // Held awards, released: the first shows now, the rest one STAGGER after another (the last place first)
    void ReleaseAwards()
    {
        int turn = 0;
        for (int i = cards.Length - 1; i >= 0; i--)
        {
            Card card = cards[i];
            if (card == null || !card.AwardPending)
                continue;
            card.AwardPending = false;
            card.AwardWaiting = true;
            card.AwardAt = clock + turn++ * STAGGER;
        }
        ApplyAwards();
    }

    void ApplyAwards()
    {
        foreach (Card card in cards)
        {
            if (card != null && card.AwardWaiting && clock >= card.AwardAt)
            {
                card.AwardWaiting = false;
                card.AwardBlock.SetActive(true);
            }
        }
    }

    // Each card under its ghost: centred on its score, along the bottom of the screen, never off its sides. The scores
    // and the canvas can move (the window's size), so again each frame
    void Place()
    {
        RectTransform whole = Whole();
        Flatten(whole);
        Vector2 origin = CanvasPoint(transform, Vector2.zero, whole);
        Rect screen = whole != null ? whole.rect : new Rect(-960f, -540f, 1920f, 1080f);
        float[] xs = new float[cards.Length];
        float[] halves = new float[cards.Length];
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i] == null)
                continue;
            halves[i] = WIDTH * cards[i].Rect.localScale.x / 2f;
            float? stand = under != null ? under(i) : null;
            xs[i] = stand.HasValue ? screen.xMin + stand.Value * screen.width : CanvasPoint(scores[i].rectTransform, MarkOf(scores[i]), whole).x;
            if (under != null)
                xs[i] = Mathf.Clamp(xs[i], screen.xMin + EDGE + halves[i], screen.xMax - EDGE - halves[i]); // each on its step, on the screen
        }
        if (under == null)
            Pack(xs, halves, i => cards[i] != null, screen.xMin + EDGE, screen.xMax - EDGE);
        else
            Spread(xs, halves, i => cards[i] != null, screen.xMin + EDGE, screen.xMax - EDGE);
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i] != null)
                cards[i].Home = new Vector2(xs[i], screen.yMin + BOTTOM) - origin;
        }

        RectTransform line = headline.rectTransform;
        line.anchorMin = line.anchorMax = new Vector2(0.5f, 0.5f);
        line.localPosition = new Vector3(screen.center.x - origin.x, screen.yMax - TITLE_TOP - TITLE_SIZE.y - HEADLINE_SIZE.y / 2f + 6f - origin.y, 0f);

        RectTransform close = tooClose.rectTransform;
        close.sizeDelta = new Vector2(Mathf.Min(TOO_CLOSE_BOX.x, screen.width - 2f * EDGE), TOO_CLOSE_BOX.y);
        close.localPosition = new Vector3(screen.center.x - origin.x, screen.yMax - TooCloseTop - TOO_CLOSE_BOX.y / 2f - origin.y, 0f);

        if (title != null && title.enabled)
        {
            RectTransform rect = title.rectTransform;
            float scale = Mathf.Max(0.01f, rect.localScale.x);
            rect.sizeDelta = TITLE_SIZE / scale;
            title.margin = Vector4.zero;
            title.alignment = TextAlignmentOptions.Center;
            title.enableWordWrapping = false;
            title.enableAutoSizing = true;
            title.fontSizeMin = 12f;
            Vector2 at = new Vector2(screen.center.x, screen.yMax - TITLE_TOP - TITLE_SIZE.y / 2f);
            Vector2 parentAt = rect.parent != null ? CanvasPoint(rect.parent, Vector2.zero, whole) : Vector2.zero;
            Vector2 pivot = (rect.pivot - new Vector2(0.5f, 0.5f)) * TITLE_SIZE;
            Vector2 flat = at - parentAt + pivot;
            rect.localPosition = new Vector3(flat.x, flat.y, rect.localPosition.z);
        }
    }

    /// <summary>
    /// The cards in one row, side by side: the winner's (0) stays over its score, the rest close up to it in the order
    /// their scores sit, CARD_GAP apart (audit 2026-12-12: last place stood off the podium with a gap before its card, so
    /// it read as nobody's). Then the row moves to stay between left and right
    /// </summary>
    internal static void Pack(float[] xs, float[] halves, System.Func<int, bool> shown, float left, float right)
    {
        List<int> order = new List<int>();
        for (int i = 0; i < xs.Length; i++)
        {
            if (shown(i))
                order.Add(i);
        }
        if (order.Count == 0)
            return;
        order.Sort((a, b) => xs[a].CompareTo(xs[b]));
        int anchor = order.Contains(0) ? order.IndexOf(0) : 0;
        for (int k = anchor + 1; k < order.Count; k++)
            xs[order[k]] = xs[order[k - 1]] + halves[order[k - 1]] + CARD_GAP + halves[order[k]];
        for (int k = anchor - 1; k >= 0; k--)
            xs[order[k]] = xs[order[k + 1]] - halves[order[k + 1]] - CARD_GAP - halves[order[k]];

        float first = xs[order[0]] - halves[order[0]], last = xs[order[order.Count - 1]] + halves[order[order.Count - 1]];
        float shift = last - first > right - left ? (left + right) / 2f - (first + last) / 2f
            : first < left ? left - first : last > right ? right - last : 0f;
        foreach (int i in order)
            xs[i] += shift;
    }

    /// <summary>
    /// Cards standing under their steps, moved apart only as far as needed to sit CARD_GAP apart (film 2026-12-20: the
    /// third and fourth steps stand closer than two cards' width, and their cards ran into each other). Each overlapping
    /// pair gives way half each; then the row moves to stay between left and right
    /// </summary>
    internal static void Spread(float[] xs, float[] halves, System.Func<int, bool> shown, float left, float right)
    {
        List<int> order = new List<int>();
        for (int i = 0; i < xs.Length; i++)
        {
            if (shown(i))
                order.Add(i);
        }
        if (order.Count < 2)
            return;
        order.Sort((a, b) => xs[a].CompareTo(xs[b]));
        for (int pass = 0; pass < 32; pass++)
        {
            bool moved = false;
            for (int k = 1; k < order.Count; k++)
            {
                int a = order[k - 1], b = order[k];
                float overlap = xs[a] + halves[a] + CARD_GAP + halves[b] - xs[b];
                if (overlap <= 0.01f)
                    continue;
                xs[a] -= overlap / 2f;
                xs[b] += overlap / 2f;
                moved = true;
            }
            if (!moved)
                break;
        }
        float first = xs[order[0]] - halves[order[0]], last = xs[order[order.Count - 1]] + halves[order[order.Count - 1]];
        float shift = last - first > right - left ? (left + right) / 2f - (first + last) / 2f
            : first < left ? left - first : last > right ? right - last : 0f;
        foreach (int i in order)
            xs[i] += shift;
    }

    // The cards slide up into place and fade in, each after its delay; a player who left the vote fades
    void Move()
    {
        foreach (Card card in cards)
        {
            if (card == null || !card.Root.activeSelf)
                continue;
            float arrived = PodiumActs.Smooth((clock - card.Delay) / APPEAR);
            card.Rect.localPosition = card.Home + Vector2.down * SLIDE * (1f - arrived);
            card.Fade.alpha = arrived * (card.Left ? GONE : 1f);
        }
    }

    // The point of a score its card centres on: the middle of the box behind it when the scene has one, else the
    // middle of its text (the scene's scores are left-aligned in boxes far wider than their text)
    static Vector2 MarkOf(TMP_Text score)
    {
        foreach (Transform child in score.transform)
        {
            if (child.GetComponent<Image>() != null)
                return child.localPosition;
        }
        Rect box = score.rectTransform.rect;
        Vector4 margin = score.margin;
        box.xMin += margin.x;
        box.xMax -= margin.z;
        float width = Mathf.Min(score.GetPreferredValues(score.text).x, box.width);
        float middle = score.horizontalAlignment == HorizontalAlignmentOptions.Left ? box.xMin + width / 2f
            : score.horizontalAlignment == HorizontalAlignmentOptions.Right ? box.xMax - width / 2f
            : box.center.x;
        return new Vector2(middle, box.center.y);
    }

    // The results' boxes sit in front of and behind the canvas (their z): the cards lie flat on it
    void Flatten(RectTransform whole)
    {
        float depth = 0f;
        for (Transform box = transform.parent; box != null && box != whole; box = box.parent)
            depth += box.localPosition.z;
        Vector3 at = transform.localPosition;
        if (at.z != -depth)
            transform.localPosition = new Vector3(at.x, at.y, -depth);
    }

    // The canvas everything sits in: the root canvas, or without one (tests) the topmost box
    RectTransform Whole()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null)
            return (RectTransform)canvas.rootCanvas.transform;
        Transform top = transform;
        while (top.parent != null)
            top = top.parent;
        return top as RectTransform;
    }

    // A point of a box (some of the results' boxes are plain transforms), in the canvas's own units. Worked out from the boxes' places and scales, not their world
    // positions: the canvas is at scale 0 until it first draws
    internal static Vector2 CanvasPoint(Transform rect, Vector2 point, Transform whole)
    {
        for (Transform box = rect; box != null && box != whole; box = box.parent)
            point = Vector2.Scale(point, box.localScale) + (Vector2)box.localPosition;
        return point;
    }

    static Image Box(Transform parent, string name, Sprite sprite, Color colour, bool sliced)
    {
        Image image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        image.sprite = sprite;
        image.color = colour;
        image.raycastTarget = false;
        if (sliced)
        {
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f;
        }
        return image;
    }

    // From its parent's top-left corner, its own top-left there
    static void At(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    static void Stretch(Image image, float inset) { Stretch(image.rectTransform, inset); }

    static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
    }

    static TMP_Text Text(Transform parent, string name, TMP_FontAsset font, float size, Color colour, TextAlignmentOptions alignment)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.alignment = alignment;
        text.color = colour;
        text.enableWordWrapping = false;
        text.enableAutoSizing = true; // never past its box: long names and long languages shrink
        text.fontSizeMin = Mathf.Min(12f, size);
        text.fontSizeMax = size;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }
}
