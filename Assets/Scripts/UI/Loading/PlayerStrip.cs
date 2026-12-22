using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The loading screen's strip of player cards (bottom): one slim card per seat in seat order, with the ghost in the seat's
/// colour, its name, its seat label, "KEYBOARD" for a keyboard player and "CPU" for a computer-driven one. Locally each
/// person's card also holds their ready button, which turns into a tick when they press it, and a count of who is ready
/// sits under the strip; online there is no ready press, so no button, tick or count. It only draws: LoadingScreenManager
/// still counts the presses. A seat that leaves loses its card. Unscaled time
/// </summary>
public sealed class PlayerStrip : MonoBehaviour
{
    const float CARD_WIDTH = 435f, CARD_HEIGHT = 100f, CARD_GAP = 20f, PORTRAIT = 72f, BUTTON = 56f, COUNT_HEIGHT = 40f, ROW_HEIGHT = 40f; // four cards span the page's 1800 between its edges; the rows hold a label at 150% text size
    const float NAME_TOP = 14f, SEAT_TOP = 52f; // the name sits low enough that the marks drawn over its capitals (Ő, Ű) stay inside the card
    // At a bigger text size the card grows (into the room the page leaves above the countdown bar: 12 at 150%) and its
    // rows with it, so the name, seat, KEYBOARD and CPU are drawn bigger, not shrunk back into their 100% boxes
    const float GROW_CARD = 12f, GROW_NAME = 8f, GROW_ROW = 4f;
    const float SEAT_SHARE = 0.38f; // of the text width: the seat label; the device (KEYBOARD, CPU) takes the rest
    const float POP_SECONDS = 0.25f, POP_SIZE = 0.35f;
    const string READY_BUTTON = "MenUI_Buttons_7"; // the A button: the ready press

    static readonly Color DARK = new Color(0.165f, 0.051f, 0.333f, 0.65f);
    static readonly Color GREEN = new Color(0.094f, 0.878f, 0.549f);

    /// <summary>Whether a seat plays on a keyboard (tests set it: a bare PlayerInput has no control scheme)</summary>
    internal static Func<PlayerSlot, bool> OnKeyboard = slot =>
        slot.Input != null && slot.Input.currentControlScheme == KeyboardControls.SCHEME;

    sealed class Card
    {
        public int Seat;
        public PlayerSlot Slot;
        public RectTransform Rect;
        public SeatPortrait Portrait;
        public TMP_Text Name, SeatLabel, Device;
        public GameObject BadgeObject, ButtonSlot, Tick;
        public bool Bot, Ready;
        public float Pop = POP_SECONDS;
    }

    readonly List<Card> cards = new List<Card>();
    PlayerRoster roster;
    bool online, prompting;
    TMP_Text count;
    Transform portraits;

    // How far toward its 150% sizes the strip is drawn: 0 at 100%, 1 at 150%
    static float Grow => Mathf.Clamp01((TextSize.Scale - 1f) * 2f);

    static float CardHeight => CARD_HEIGHT + GROW_CARD * Grow;

    /// <summary>Whether a page has put its players up (until Clear)</summary>
    internal bool Showing { get; private set; }

    internal int Cards => cards.Count;

    /// <summary>The seats with a card, in order</summary>
    internal List<int> Seats => cards.ConvertAll(c => c.Seat);

    /// <summary>Whether a seat is ready: a CPU driver at once, a person once they have pressed</summary>
    internal bool IsReady(int seat)
    {
        Card card = CardOf(seat);
        return card != null && card.Ready;
    }

    /// <summary>One card per player of the roster, in seat order; the ready marks wait for PromptReady</summary>
    public void Show(PlayerRoster roster, bool online)
    {
        Clear();
        this.roster = roster;
        this.online = online;
        Showing = true;
        if (roster == null)
            return;
        foreach (PlayerSlot slot in roster.Players)
            cards.Add(NewCard(slot));
        count = NewCount();
        Layout();
        Refresh();
    }

    /// <summary>Local: each person's card shows their own ready button (online there is no ready press)</summary>
    public void PromptReady()
    {
        if (online || !Showing)
            return;
        prompting = true;
        Refresh();
    }

    /// <summary>A seat's button becomes a tick; a seat with no card is ignored</summary>
    public void MarkReady(int seat)
    {
        Card card = CardOf(seat);
        if (card == null || card.Ready)
            return;
        card.Ready = true;
        card.Pop = 0f;
        Refresh();
    }

    /// <summary>Each frame: the portraits, the ticks' pop, and a card dropped for a seat that has left</summary>
    public void Tick()
    {
        bool dropped = false;
        for (int i = cards.Count - 1; i >= 0; i--)
        {
            Card card = cards[i];
            if (roster == null || roster[card.Seat] != card.Slot)
            {
                Remove(card);
                cards.RemoveAt(i);
                dropped = true;
                continue;
            }
            card.Portrait.Tick();
            card.BadgeObject.SetActive(Colourblind.On);
            if (card.Pop < POP_SECONDS)
                card.Pop += Time.unscaledDeltaTime;
            card.Tick.transform.localScale = Vector3.one * PopScale(card.Pop);
        }
        if (dropped)
        {
            Layout();
            Refresh();
        }
    }

    /// <summary>Every card and portrait gone, the portraits' pictures given back</summary>
    public void Clear()
    {
        foreach (Card card in cards)
            Remove(card);
        cards.Clear();
        if (count != null)
            Discard(count.transform.parent.gameObject); // its box too
        count = null;
        if (portraits != null)
            Discard(portraits.gameObject);
        portraits = null;
        roster = null;
        prompting = false;
        Showing = false;
    }

    // ---- Drawing ----

    static float PopScale(float age)
    {
        if (Comfort.ReduceMotion || age >= POP_SECONDS)
            return 1f;
        return 1f + POP_SIZE * Mathf.Sin(Mathf.PI * age / POP_SECONDS);
    }

    Card CardOf(int seat)
    {
        return cards.Find(c => c.Seat == seat);
    }

    // What each card and the count show now: buttons and ticks once prompting, a badge in colourblind mode
    void Refresh()
    {
        int people = 0, ready = 0;
        foreach (Card card in cards)
        {
            bool person = !card.Bot;
            if (person)
            {
                people++;
                if (card.Ready)
                    ready++;
            }
            card.ButtonSlot.SetActive(prompting && person && !card.Ready);
            card.Tick.SetActive(prompting && card.Ready);
            card.BadgeObject.SetActive(Colourblind.On);
        }
        if (count != null)
        {
            count.gameObject.SetActive(prompting);
            LocalizedText.On(count, "loading.ready.count", ready, people);
        }
    }

    void Layout()
    {
        float width = cards.Count * CARD_WIDTH + Mathf.Max(0, cards.Count - 1) * CARD_GAP;
        float left = (((RectTransform)transform).rect.width - width) * 0.5f;
        for (int i = 0; i < cards.Count; i++)
            cards[i].Rect.anchoredPosition = new Vector2(left + i * (CARD_WIDTH + CARD_GAP), 0f);
    }

    Card NewCard(PlayerSlot slot)
    {
        Card card = new Card { Seat = slot.Index, Slot = slot, Bot = slot.IsBot, Ready = slot.IsBot };
        card.Rect = Box(transform, "Card " + (slot.Index + 1), Vector2.zero, new Vector2(CARD_WIDTH, CardHeight)).rectTransform;
        Image back = card.Rect.GetComponent<Image>();
        back.sprite = GameCard.Rounded();
        back.type = Image.Type.Sliced;
        back.color = DARK;

        if (portraits == null)
            portraits = new GameObject("Loading Portraits").transform; // off the canvas: its scale would shrink the ghost
        card.Portrait = SeatPortrait.Of(slot, card.Rect, portraits, new Vector2(12f, -10f), PORTRAIT);

        // The player's colour along the card's foot
        Image bar = Box(card.Rect, "Colour", new Vector2(14f, -(CardHeight - 10f)), new Vector2(CARD_WIDTH - 28f, 6f));
        bar.color = card.Portrait.Colour;

        float textLeft = 12f + PORTRAIT + 12f, textWidth = CARD_WIDTH - textLeft - BUTTON - 20f;
        float seatTop = SEAT_TOP + GROW_NAME * Grow, rowHeight = ROW_HEIGHT + GROW_ROW * Grow;
        card.Name = Words(card.Rect, "Name", 34f, 18f, Color.white, new Vector2(textLeft, -NAME_TOP), new Vector2(textWidth, 40f + GROW_NAME * Grow));
        card.Name.richText = false; // a Steam name is the player's own: never read as markup
        card.Name.text = Scoreboard.ShownName(slot.Index);
        card.Name.overflowMode = TextOverflowModes.Ellipsis;

        card.SeatLabel = Words(card.Rect, "Seat", 24f, 14f, GameCard.GOLD, new Vector2(textLeft, -seatTop), new Vector2(textWidth * SEAT_SHARE, rowHeight));
        card.SeatLabel.text = PlayerNames.Fallback(slot.Index);
        card.Device = Words(card.Rect, "Device", 24f, 14f, Color.white, new Vector2(textLeft + textWidth * SEAT_SHARE, -seatTop), new Vector2(textWidth * (1f - SEAT_SHARE), rowHeight));
        card.Device.alignment = TextAlignmentOptions.Right;
        LoadingTextFit.Apply(card.Device, 24f, LoadingTextFit.LABEL_FLOOR);
        bool keyboard = !slot.IsBot && OnKeyboard(slot);
        card.Device.gameObject.SetActive(slot.IsBot || keyboard);
        if (slot.IsBot || keyboard)
            LocalizedText.On(card.Device, slot.IsBot ? "loading.cpu" : "loading.keyboard");

        // Colourblind mode: the seat's shape and number
        card.BadgeObject = NewBadge(card.Rect, slot.Index);

        // The ready button (the device's own A) and, once pressed, the tick
        card.ButtonSlot = Box(card.Rect, "Ready Button", new Vector2(CARD_WIDTH - BUTTON - 14f, -18f), new Vector2(BUTTON, BUTTON)).gameObject;
        card.ButtonSlot.GetComponent<Image>().enabled = false;
        NewReadyButton(card.ButtonSlot.transform, slot);
        card.Tick = NewTick(card.Rect);
        return card;
    }

    static void NewReadyButton(Transform slot, PlayerSlot player)
    {
        Image button = ButtonPrompt.Button(slot, ButtonPrompt.Art(READY_BUTTON), BUTTON);
        if (button == null)
        {
            // No art to draw the press from: still a button where the press goes
            button = Box(slot, "Button", Vector2.zero, new Vector2(BUTTON, BUTTON));
            button.sprite = GameCard.Rounded();
            button.type = Image.Type.Sliced;
            button.color = GameCard.GOLD;
            return;
        }
        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = Vector2.zero;
        if (player.Input != null)
            button.GetComponent<ButtonGlyph>().Follow(player.Input);
    }

    // A check mark from two bars
    static GameObject NewTick(RectTransform card)
    {
        Image tick = Box(card, "Tick", new Vector2(CARD_WIDTH - BUTTON - 14f, -18f), new Vector2(BUTTON, BUTTON));
        tick.enabled = false;
        RectTransform rect = tick.rectTransform;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition += new Vector2(BUTTON * 0.5f, -BUTTON * 0.5f);
        Stroke(rect, "Short", new Vector2(-11f, -6f), new Vector2(9f, 22f), 45f);
        Stroke(rect, "Long", new Vector2(6f, 0f), new Vector2(9f, 40f), -45f);
        return tick.gameObject;
    }

    static void Stroke(RectTransform parent, string name, Vector2 at, Vector2 size, float angle)
    {
        Image bar = Box(parent, name, Vector2.zero, size);
        bar.color = GREEN;
        RectTransform rect = bar.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = at;
        rect.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    static GameObject NewBadge(RectTransform card, int seat)
    {
        const float SIZE = 30f;
        Image badge = Box(card, "Seat Badge", new Vector2(12f + PORTRAIT - SIZE * 0.6f, -(10f + PORTRAIT - SIZE * 0.6f)), new Vector2(SIZE, SIZE));
        badge.sprite = Colourblind.BadgeOf(seat);
        TMP_Text number = Words(badge.rectTransform, "Number", 20f, 20f, Colourblind.INK, Vector2.zero, new Vector2(SIZE, SIZE));
        number.enableAutoSizing = false;
        number.alignment = TextAlignmentOptions.Center;
        number.text = (seat + 1).ToString();
        badge.gameObject.SetActive(false);
        return badge.gameObject;
    }

    TMP_Text NewCount()
    {
        RectTransform rect = Box(transform, "Ready Count", new Vector2(0f, -(CardHeight + 2f)), new Vector2(((RectTransform)transform).rect.width, COUNT_HEIGHT)).rectTransform;
        rect.GetComponent<Image>().enabled = false;
        TMP_Text words = Words(rect, "Words", 26f, 16f, GameCard.GOLD, Vector2.zero, rect.sizeDelta);
        words.alignment = TextAlignmentOptions.Center;
        LoadingTextFit.Apply(words, 26f, LoadingTextFit.LABEL_FLOOR);
        return words;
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

    // Words that shrink to their box rather than spill (a name then ends in an ellipsis; a localized line, the device and the count, goes through LoadingTextFit)
    static TMP_Text Words(RectTransform parent, string name, float size, float smallest, Color colour, Vector2 at, Vector2 box)
    {
        TMP_Text text = GameCard.Words(parent, name, size, colour);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = at;
        rect.sizeDelta = box;
        text.alignment = TextAlignmentOptions.Left;
        text.enableWordWrapping = false;
        text.enableAutoSizing = true;
        text.fontSizeMin = smallest;
        text.fontSizeMax = size;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    void Remove(Card card)
    {
        card.Portrait.Free();
        Discard(card.Rect.gameObject);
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

    /// <summary>Every localized text on the strip: names are the players', the rest come from the strings</summary>
    internal IReadOnlyList<TMP_Text> Texts
    {
        get
        {
            List<TMP_Text> texts = new List<TMP_Text>();
            foreach (Card card in cards)
            {
                texts.Add(card.Name);
                texts.Add(card.SeatLabel);
                texts.Add(card.Device);
            }
            if (count != null)
                texts.Add(count);
            return texts;
        }
    }

    internal TMP_Text NameOf(int seat) => CardOf(seat).Name;
    internal TMP_Text SeatLabelOf(int seat) => CardOf(seat).SeatLabel;
    internal TMP_Text DeviceOf(int seat) => CardOf(seat).Device;
    internal TMP_Text CountText => count;

    /// <summary>The boxes the strip fills: every card and the ready-count row</summary>
    internal IEnumerable<RectTransform> Boxes
    {
        get
        {
            foreach (Card card in cards)
                yield return card.Rect;
            yield return (RectTransform)count.transform.parent;
        }
    }
    internal bool ButtonShown(int seat) => CardOf(seat).ButtonSlot.activeSelf;
    internal bool TickShown(int seat) => CardOf(seat).Tick.activeSelf;
    internal bool BadgeShown(int seat) => CardOf(seat).BadgeObject.activeSelf;
    internal SeatPortrait PortraitOf(int seat) => CardOf(seat).Portrait;
}
