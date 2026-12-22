using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The rematch vote on the results screen, built by code under the results canvas (no prefab edits): one slim line
/// along the bottom edge, under the cards, with the A REMATCH and B BACK TO LOBBY prompts (ButtonGlyph art from
/// ButtonArtSet.Results, words only without it) side by side and the wait count at its right end, and each player's READY
/// or OUT: a tag on their results card (ResultsAwardsView), or without cards a mark under their score. In the scores' font
/// </summary>
public class ResultsVoteView : MonoBehaviour
{
    const float PROMPT_HEIGHT = 38f;  // the buttons: inside the strip's line
    const float LABEL_SIZE = 32f;
    const float LINE_SIZE = 44f;
    const float PROMPT_GAP = 48f;     // between the prompts, and the count
    const float BACKING_PAD = 18f;
    const float BACKING_ALPHA = 0.72f;
    const float COUNTDOWN_SIZE = 30f;
    const float COUNTDOWN_WIDTH = 470f; // fixed, so the count's changing text never moves the prompts
    static readonly Color DIMMED = new Color(1f, 1f, 1f, 0.35f);

    Canvas canvas; // the view covers it all, whatever box it's under
    TMP_Text line;
    TMP_Text[] scores;
    TMP_Text[] marks;
    Color[] scoreColours;
    int[] seatOfScore; // the seat each score shows: the scores are in finishing order
    ResultsAwardsView cards; // the players' cards, which carry the marks (null: the marks sit under the scores)

    /// <summary>
    /// B's word: BACK TO LOBBY, but LEAVE on an online guest, whose B (with no vote to take back) leaves the session for the
    /// title screen (ResultsVote.Press)
    /// </summary>
    internal static string BackKey(bool online, bool authority)
    {
        return online && !authority ? "dispatch.leave" : "results.backtolobby";
    }

    public static ResultsVoteView Build(Transform parent, TMP_Text[] scores, ResultsAwardsView cards = null)
    {
        GameObject root = new GameObject("Rematch Vote", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        ResultsVoteView view = root.AddComponent<ResultsVoteView>();
        view.cards = cards;
        view.canvas = parent.GetComponentInParent<Canvas>();
        view.CoverCanvas();
        TMP_FontAsset font = scores.Length > 0 && scores[0] != null ? scores[0].font : null;

        RectTransform row = view.Strip(font);

        ButtonArtSet art = ButtonArtSet.Results();
        Prompt(row, "results.rematch", font, art != null ? art.confirmXbox : null, art != null ? art.confirmPlayStation : null, art != null ? art.confirmKeyboard : null);
        Prompt(row, BackKey(GameAuthority.IsOnline, GameAuthority.IsAuthority), font, art != null ? art.backXbox : null, art != null ? art.backPlayStation : null, art != null ? art.backKeyboard : null);
        view.line = Countdown(row, font);
        view.scores = scores;
        view.marks = new TMP_Text[scores.Length];
        view.scoreColours = new Color[scores.Length];
        for (int i = 0; i < scores.Length; i++)
        {
            if (scores[i] == null)
                continue;
            view.scoreColours[i] = scores[i].color;
            if (cards != null)
                continue;
            TMP_Text mark = Text(scores[i].transform, "Rematch Mark", font, LINE_SIZE);
            RectTransform rect = mark.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0, -6);
            rect.sizeDelta = new Vector2(300, 60);
            view.marks[i] = mark;
        }
        return view;
    }

    // The strip: one line centred along the bottom edge, on a dark card so the words read over the scene. Returns the line the prompts go in
    RectTransform Strip(TMP_FontAsset font)
    {
        GameObject strip = new GameObject("Strip", typeof(RectTransform));
        strip.transform.SetParent(transform, false);
        RectTransform rect = (RectTransform)strip.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, ResultsAwardsView.PROMPT_STRIP);

        HorizontalLayoutGroup layout = strip.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = PROMPT_GAP;
        layout.padding = new RectOffset((int)BACKING_PAD, (int)BACKING_PAD, 0, 0);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        ContentSizeFitter fit = strip.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

        Image backing = new GameObject("Backing", typeof(RectTransform)).AddComponent<Image>();
        backing.transform.SetParent(strip.transform, false);
        backing.sprite = GameCard.Rounded();
        backing.type = Image.Type.Sliced;
        backing.color = new Color(GameCard.FRAME.r, GameCard.FRAME.g, GameCard.FRAME.b, BACKING_ALPHA);
        backing.raycastTarget = false;
        backing.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Stretch(backing.rectTransform);
        return rect;
    }

    // The wait count, last in the line: its own width, so a changing number doesn't move the prompts
    static TMP_Text Countdown(Transform row, TMP_FontAsset font)
    {
        TMP_Text count = Text(row, "Countdown", font, COUNTDOWN_SIZE);
        count.alignment = TextAlignmentOptions.Left;
        count.enableWordWrapping = false;
        count.enableAutoSizing = true;
        count.fontSizeMin = COUNTDOWN_SIZE * 0.6f;
        count.fontSizeMax = COUNTDOWN_SIZE;
        LayoutElement size = count.gameObject.AddComponent<LayoutElement>();
        size.preferredWidth = size.minWidth = COUNTDOWN_WIDTH;
        return count;
    }

    /// <summary>
    /// A local match's results: no vote, just A BACK TO LOBBY in the vote's strip (playtest, 2026-12-19). Built once; again,
    /// the one there
    /// </summary>
    public static ResultsVoteView BuildReturn(Transform parent, TMP_Text[] scores)
    {
        Transform there = parent.Find(RETURN);
        if (there != null)
            return there.GetComponent<ResultsVoteView>();

        GameObject root = new GameObject(RETURN, typeof(RectTransform));
        root.transform.SetParent(parent, false);
        ResultsVoteView view = root.AddComponent<ResultsVoteView>();
        view.canvas = parent.GetComponentInParent<Canvas>();
        view.CoverCanvas();
        TMP_FontAsset font = scores.Length > 0 && scores[0] != null ? scores[0].font : null;
        ButtonArtSet art = ButtonArtSet.Results();
        Prompt(view.Strip(font), "results.backtolobby", font, art != null ? art.confirmXbox : null, art != null ? art.confirmPlayStation : null, art != null ? art.confirmKeyboard : null);
        return view;
    }

    const string RETURN = "Back To Lobby";

    // The results' elements sit in a 100 x 100 box mid-screen: stretched over that, "the bottom of the screen" was under
    // the title and the prompts covered EMPLOYEE OF THE MONTH (playtest, 2026-10-24). The view covers the whole canvas
    // instead, again each frame as the window's size can change
    void CoverCanvas()
    {
        RectTransform rect = (RectTransform)transform;
        RectTransform whole = canvas != null ? (RectTransform)canvas.rootCanvas.transform : null;
        if (whole == null || rect.parent == null)
        {
            Stretch(rect);
            return;
        }
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = whole.rect.size;
        // In local units: the canvas is at scale 0 until it first draws. The boxes between are at scale 1
        Vector3 offset = whole.rect.center;
        for (Transform box = rect.parent; box != null && box != whole; box = box.parent)
            offset -= box.localPosition;
        rect.localPosition = offset;
    }

    void LateUpdate()
    {
        CoverCanvas();
    }

    /// <summary>Which seat each score shows (the scores are in finishing order)</summary>
    public void ShowSeats(int[] seatOfScore)
    {
        this.seatOfScore = seatOfScore;
    }

    /// <summary>Shows a board: the marks and the countdown, or the outcome once decided</summary>
    public void Show(RematchBoard board)
    {
        if (line != null)
            line.text = board.Outcome == RematchOutcome.Rematch ? Loc.Get("results.rematching")
                : board.Outcome == RematchOutcome.Lobby ? Loc.Get("results.tolobby")
                : Loc.Get("results.waiting", board.SecondsLeft);

        for (int i = 0; i < marks.Length; i++)
        {
            if (scores[i] == null)
                continue;
            int seat = seatOfScore != null ? (i < seatOfScore.Length ? seatOfScore[i] : -1) : i;
            bool shown = seat >= 0 && scores[i].gameObject.activeInHierarchy;
            if (cards != null)
            {
                cards.ShowVote(i, !shown ? VoteMark.None : board.HasVoted(seat) ? VoteMark.Ready : board.IsIn(seat) ? VoteMark.None : VoteMark.Out);
                continue;
            }
            if (marks[i] == null)
                continue;
            marks[i].text = !shown ? "" : board.HasVoted(seat) ? Loc.Get("results.ready") : board.IsIn(seat) ? "" : Loc.Get("results.out");
            scores[i].color = shown && !board.IsIn(seat) ? scoreColours[i] * DIMMED : scoreColours[i];
        }
    }

    static void Prompt(Transform row, string label, TMP_FontAsset font, Sprite xbox, Sprite playStation, Sprite keyboard)
    {
        GameObject prompt = new GameObject(label, typeof(RectTransform));
        prompt.transform.SetParent(row, false);
        HorizontalLayoutGroup layout = prompt.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 14;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;

        if (xbox != null)
        {
            GameObject button = new GameObject("Button", typeof(RectTransform), typeof(Image));
            button.transform.SetParent(prompt.transform, false);
            Image image = button.GetComponent<Image>();
            image.sprite = xbox;
            image.preserveAspect = true;
            LayoutElement size = button.AddComponent<LayoutElement>();
            size.preferredHeight = PROMPT_HEIGHT;
            size.preferredWidth = size.minWidth = PROMPT_HEIGHT; // a long word gives way, not the button
            ButtonGlyph glyph = button.AddComponent<ButtonGlyph>();
            glyph.xbox = xbox;
            glyph.playStation = playStation;
            glyph.keyboard = keyboard;
            glyph.Show(LastDevice.Current);
        }

        TMP_Text text = Text(prompt.transform, "Label", font, LABEL_SIZE);
        LocalizedText.On(text, label);
        text.enableWordWrapping = false;
        // A longer language shrinks into the card rather than spilling over its edge (playtest, 2026-12-19)
        text.enableAutoSizing = true;
        text.fontSizeMax = LABEL_SIZE;
        text.fontSizeMin = LABEL_SIZE * 0.55f;
    }

    static TMP_Text Text(Transform parent, string name, TMP_FontAsset font, float size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
