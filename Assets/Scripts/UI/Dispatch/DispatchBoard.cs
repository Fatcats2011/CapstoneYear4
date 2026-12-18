using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Dispatch board: online player select shown as four tickets (one per seat), a ready counter (votes to start in a
/// matchmaking queue), the prompt row and, once everyone is ready, a banner over the countdown. Shows only while online in player select, and through a lobby switch's moment
/// offline (Matchmaker.Switching); Local Play's player select is untouched. The scene wires the fields. See
/// docs/online.md
/// </summary>
public class DispatchBoard : MonoBehaviour
{
    [SerializeField] GameObject root;
    [SerializeField] GameObject backdrop; // optional: covers what's behind the board until the room's scene is up
    [SerializeField] GameObject roomCamera; // optional: the camera on the Dispatch room, on only while the board is up
    [SerializeField] TicketView[] tickets; // by seat
    [SerializeField] TMP_Text readyLine;
    [SerializeField] GameObject banner;
    [SerializeField] RectTransform[] avatarFrames; // by seat: each player's Steam profile picture, under their podium
    [SerializeField] RawImage[] avatarPictures;    // by seat: the picture inside each frame
    [Tooltip("The old builder-made customize pop-up, if the scene still has one: kept hidden (CustomizeCard replaced it)")]
    [SerializeField] GameObject customizePanel;
    [SerializeField] TMP_Text matchmakingLine; // optional: searching, open to anyone (with the seconds to a start), friends only
    [Tooltip("F / LB's prompt in the prompt row: FIND PLAYERS or STOP LOOKING (host only). Built there when missing")]
    [SerializeField] GameObject findPrompt;
    [Tooltip("Each ticket sits over its seat's anchor on the room's board (DispatchRoom, its own scene) while the room is up")]
    [SerializeField] bool ticketsFollowRoom = true;

    /// <summary>How much of the gap between two seats' anchors a ticket's width takes</summary>
    public const float TICKET_FILL = 0.8f;

    /// <summary>How far below its anchor (canvas units) a profile picture's top edge hangs</summary>
    public const float AVATAR_DROP = 14f;

    /// <summary>How far above its seat a free seat's FIND PLAYERS sits (where a seated ghost would be), as a share of the
    /// gap between two seats</summary>
    public const float SEAT_FIND_RISE = 0.3f;

    /// <summary>The F / LB button's size (canvas units) over a free seat</summary>
    public const float SEAT_FIND_SIZE = 146f;

    /// <summary>The keyboard's F key there, next to a pad's LB (the key art reads bigger)</summary>
    public const float SEAT_FIND_KEY = 0.72f;

    /// <summary>The size of the words FIND PLAYERS under it</summary>
    public const float SEAT_FIND_WORD = 30f;

    /// <summary>The name of each seat's FIND (then its seat number)</summary>
    public const string SEAT_FIND = "Seat Find";

    /// <summary>The Find prompt's name in the prompt row</summary>
    public const string FIND_PROMPT = "Find Prompt";

    /// <summary>The word HOLD before a held prompt's button (FIND PLAYERS, CLOCK IN, VOTE START), as the cutscene skip's
    /// HOLD [A] TO SKIP</summary>
    public const string HOLD_WORD = "Hold Word";

    /// <summary>The A / Space prompt's name in the prompt row: CLOCK IN, or the vote to start in a matchmaking queue</summary>
    public const string CLOCK_IN_PROMPT = "CLOCK IN";

    /// <summary>The X, Y and B prompts' names in the prompt row (the builder names them by their words)</summary>
    public const string CUSTOMIZE_PROMPT = "CUSTOMIZE", INVITE_PROMPT = "INVITE", LEAVE_PROMPT = "LEAVE";

    /// <summary>How much a prompt grows for a moment when its button is pressed</summary>
    public const float PRESS_PUNCH = 0.22f;

    static DispatchBoard current; // the board in the scene, for Pressed

    /// <summary>Whether the board is up (OnlinePlay hides its hint bar then)</summary>
    public static bool Showing { get; private set; }

    /// <summary>The board is up and its room can be seen: the room's camera is on and the backdrop has gone</summary>
    public static bool Revealed { get; private set; }

    /// <summary>How many times the matchmaking line has been rebuilt (tests: an unchanged second builds nothing)</summary>
    internal int StatusBuilds { get; private set; }

    bool showing;
    PlayerSelectCanvas hooked;
    readonly TicketState[] buffer = new TicketState[Constants.MAX_PLAYERS]; // the tickets as they are now, rebuilt each frame
    readonly TicketState[] shown = new TicketState[Constants.MAX_PLAYERS];  // the tickets as last applied
    bool applied;
    string statusShown; // the matchmaking line as last set
    bool statusKeyed; // the inputs below have been applied since the board came up
    bool statusFilling, statusSearching, statusNudge; // the inputs the matchmaking line was last built from
    int statusSeconds, statusSeats;
    GameObject rulesPrompt; // Start: MATCH RULES, at the end of the prompt row (host only), built the first time it shows
    int findPromptState = -1; // the Find prompt as last set: 0 hidden, 1 FIND PLAYERS, 2 STOP LOOKING (-1: not yet)
    int findHintsState = -1; // the seats' FIND as last set: a bit per free seat showing it (-1: not yet)
    GameObject[] seatFinds; // by seat: F / LB and FIND over its podium, built the first time one shows
    TMP_Text clockInLabel; // the A / Space prompt's word, found in the prompt row
    bool clockInLookedUp; // clockInLabel has been looked for (once)
    const string CLOCK_IN_LABEL = "Prompts/" + CLOCK_IN_PROMPT + "/Label";
    TMP_Text leaveLabel; // the B prompt's word, found in the prompt row
    bool leaveLookedUp;  // leaveLabel has been looked for (once)
    int leaveState = -1; // the B prompt as last set: 0 LEAVE, 1 UNREADY (-1: not yet)
    const string LEAVE_LABEL = "Prompts/" + LEAVE_PROMPT + "/Label";
    bool clockInKeyed, clockInQueue, clockInVoted; // the inputs it was last set from
    int clockInVotes, clockInSeats;
    bool shownInQueue; // the ready counter as last set counted votes
    DispatchRoomLoader roomLoader;
    RectTransform[] ticketRects;
    CustomizeCard customizeCard; // X's pop-up, built the first time it opens

    /// <summary>X's pop-up (null until it first opens)</summary>
    internal CustomizeCard Customize { get { return customizeCard; } }

    /// <summary>How the room's scene loads (Unity's, additive; tests set a fake before the board first shows)</summary>
    internal IRoomScenes RoomScenes { get; set; }

    DispatchRoomLoader RoomLoader
    {
        get
        {
            if (roomLoader == null)
                roomLoader = new DispatchRoomLoader(RoomScenes ?? new UnityRoomScenes(), UnityRoomScenes.Leaving);
            return roomLoader;
        }
    }

    void Start()
    {
        current = this;
        Hook();
        Loc.Changed += Relabel;
    }

    // The language changed: the words set only when they change are set again, and the podiums' HOLD FIND PLAYERS
    void Relabel()
    {
        findPromptState = -1;
        leaveState = -1;
        clockInKeyed = false;
        statusKeyed = false;
        if (seatFinds == null)
            return;
        foreach (GameObject seat in seatFinds)
        {
            TMP_Text word = seat != null ? seat.GetComponentInChildren<TMP_Text>(true) : null;
            if (word != null)
                word.text = SeatFindWords();
        }
    }

    // A podium's words: HOLD FIND PLAYERS
    static string SeatFindWords()
    {
        return Loc.Get("cutscene.hold") + " " + MatchRules.FindPrompt(false);
    }

    /// <summary>
    /// A button was pressed in Dispatch: its prompt (by name, in the prompt row) jumps for a moment, so every press shows
    /// it landed (playtest, 2026-12-12). done: a held prompt (FIND PLAYERS, A's ready or vote) was held to the end, its
    /// rings flash out. Nothing while the board is down
    /// </summary>
    public static void Pressed(string prompt, bool done = false)
    {
        DispatchBoard board = current;
        if (board == null || !board.showing || board.root == null)
            return;

        Transform row = board.root.transform.Find("Prompts");
        Transform shown = row != null ? row.Find(prompt) : null;
        if (prompt == FIND_PROMPT && shown == null && board.findPrompt != null)
            shown = board.findPrompt.transform;
        if (!done)
        {
            Punch(shown);
            return;
        }
        Pop(shown);
        if (prompt == FIND_PROMPT && board.seatFinds != null)
        {
            foreach (GameObject seat in board.seatFinds)
                Pop(seat == null ? null : seat.transform);
        }
    }

    static void Punch(Transform prompt)
    {
        if (prompt == null || !prompt.gameObject.activeInHierarchy)
            return;
        prompt.DOKill(true);
        prompt.localScale = Vector3.one;
        prompt.DOPunchScale(Vector3.one * PRESS_PUNCH, 0.2f, 6, 0.6f).SetUpdate(true);
    }

    static void Pop(Transform prompt)
    {
        if (prompt == null || !prompt.gameObject.activeInHierarchy)
            return;
        HoldRing ring = RingOf(prompt);
        if (ring != null)
            ring.Pop();
    }

    // The hold ring on a prompt's button (its "Button" child), made the first time
    static HoldRing RingOf(Transform prompt)
    {
        Transform button = prompt == null ? null : prompt.Find("Button");
        return button == null ? null : HoldRing.Attach(button as RectTransform);
    }

    /// <summary>
    /// A's hold to ready or vote, drawn on the CLOCK IN prompt: progress is this machine's players' furthest hold
    /// </summary>
    void ShowReadyHold(float progress)
    {
        Transform row = root != null ? root.transform.Find("Prompts") : null;
        Transform prompt = row != null ? row.Find(CLOCK_IN_PROMPT) : null;
        if (prompt != null && prompt.gameObject.activeInHierarchy)
            ShowHold(prompt, progress, Time.unscaledDeltaTime);
    }

    /// <summary>
    /// FIND PLAYERS' hold, drawn on the row's Find prompt and each seat's: progress is this machine's players' furthest
    /// hold (LocalHold)
    /// </summary>
    void ShowFindHold(float progress)
    {
        float seconds = Time.unscaledDeltaTime;
        if (findPrompt != null && findPrompt.activeInHierarchy)
            ShowHold(findPrompt.transform, progress, seconds);
        if (seatFinds == null)
            return;
        foreach (GameObject seat in seatFinds)
        {
            if (seat != null && seat.activeInHierarchy)
                ShowHold(seat.transform, progress, seconds);
        }
    }

    static void ShowHold(Transform prompt, float progress, float seconds)
    {
        Transform button = prompt.Find("Button");
        if (button == null)
            return;
        HoldRing ring = button.GetComponent<HoldRing>();
        if (ring == null)
        {
            if (progress <= 0f)
                return; // made the first time it's held
            ring = HoldRing.Attach(button as RectTransform);
        }
        ring.Show(progress, seconds);
    }

    // How far this machine's players are through holding FIND PLAYERS (ready false) or A (ready): the furthest. The slots
    // by index, no iterator
    static float LocalHold(bool ready)
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null)
            return 0f;
        float furthest = 0f;
        for (int i = 0; i < Constants.MAX_PLAYERS; i++)
        {
            PlayerSlot slot = players.Roster[i];
            if (slot == null || !slot.IsLocal)
                continue;
            PlayerUIHandler handler = slot.Input == null ? null : slot.Input.GetComponent<PlayerUIHandler>();
            if (handler != null && handler.menuInteractions != null)
                furthest = Mathf.Max(furthest, ready ? handler.menuInteractions.ReadyHoldProgress
                    : handler.menuInteractions.FindHoldProgress);
        }
        return furthest;
    }

    void OnDestroy()
    {
        Loc.Changed -= Relabel;
        if (current == this)
            current = null;
        if (hooked != null)
        {
            hooked.CountdownBegan -= OnCountdownBegan;
            hooked.CountdownStopped -= OnCountdownStopped;
        }
        if (showing)
        {
            Showing = false;
            Revealed = false;
        }
    }

    void Update()
    {
        if (hooked == null)
            Hook();

        CheckShowing();
        if (!showing)
            return;

        OnlinePlay play = OnlinePlay.Instance;
        bool switching = play != null && play.Match != null && play.Match.Switching;
        DispatchRoom room = DispatchRoom.Current;
        ShowBackdrop(room != null && room.RoomCamera != null && room.RoomCamera.enabled);
        SetRevealed(room != null && room.RoomCamera != null && room.RoomCamera.enabled && (backdrop == null || !backdrop.activeSelf));

        OnlineGame game = OnlineGame.Playing;
        bool inQueue = game != null && game.InQueue;
        Gather();
        Apply(buffer, inQueue);
        ShowAvatars(buffer, SteamAvatars.Get);
        FollowRoom();
        ShowCustomizingView();
        RelayoutPrompts();

        // Between sessions in a lobby switch the prompt and line stay as they were: the player's Find still shows it's
        // searching, and a quiet search again is never shown
        if (!switching)
        {
            bool host = play != null && play.Lobby != null && play.Lobby.IsHost;
            bool looking = (play != null && play.Match != null && play.Match.Searching) || (host && play.Lobby.Filling);
            ShowFindPrompt(host, looking);
            ShowFindHints(host && !looking && room != null && room.RoomCamera != null, buffer);
            ShowFindHold(host && !looking ? LocalHold(false) : 0f);
            ShowReadyHold(LocalHold(true));
            ShowRulesPrompt(host);
            bool voting = game != null && game.Voting; // CLOCK IN again once the queue's start has passed
            bool voted = voting && LocalVoted();
            ShowClockIn(voting, voted, game == null ? 0 : game.Votes, game == null ? 0 : game.SeatsTaken);
            ShowLeave(LocalReadyOrVoted());
            // HOLD before what's held: FIND PLAYERS (not STOP LOOKING), CLOCK IN and VOTE START (not UNVOTE, a tap)
            if (findPrompt != null && findPrompt.activeSelf)
                ShowHoldWord(findPrompt.transform, !looking);
            Transform prompts = root != null ? root.transform.Find("Prompts") : null;
            ShowHoldWord(prompts != null ? prompts.Find(CLOCK_IN_PROMPT) : null, !voted);
            ShowMatchmaking();
        }
        else if (play.Match.Searching)
            ShowMatchmaking();
    }

    // Again after every Update: Multiplayer picked this frame shows the board before the frame is drawn
    void LateUpdate()
    {
        CheckShowing();
    }

    void CheckShowing()
    {
        GameManager game = GameManager.Instance;
        OnlinePlay play = OnlinePlay.Instance;
        bool switching = play != null && play.Match != null && play.Match.Switching;
        bool getting = play != null && play.GettingOnline;
        bool show = ShowsFor(GameAuthority.IsOnline, switching, getting, game == null ? GameState.Default : game.MainState);
        if (show != showing)
            SetShowing(show);
    }

    /// <summary>
    /// Whether the board is up: in player select, online, while Multiplayer's lobby is being made (OnlinePlay.GettingOnline),
    /// or between sessions in a lobby switch (Matchmaker.Switching, which lasts until B's lobby hosts again), so Local
    /// Play's player select never shows through for those moments
    /// </summary>
    public static bool ShowsFor(bool online, bool switching, bool gettingOnline, GameState state)
    {
        return (online || switching || gettingOnline) && state == GameState.PlayerSelect;
    }

    /// <summary>The backdrop covers what's behind the board until the room's scene (and its camera) is up</summary>
    public void ShowBackdrop(bool roomUp)
    {
        if (backdrop == null)
            return;

        Image cover = backdrop.GetComponent<Image>();
        if (!roomUp)
        {
            // Covering again: whatever fade was running stops
            if (cover != null && backdropFading)
            {
                cover.DOKill();
                Color c = cover.color;
                c.a = 1f;
                cover.color = c;
                backdropFading = false;
            }
            if (!backdrop.activeSelf)
                backdrop.SetActive(true);
            return;
        }

        if (!backdrop.activeSelf || backdropFading)
            return;
        if (cover == null || !Application.isPlaying)
        {
            backdrop.SetActive(false);
            return;
        }
        // The room comes up through the backdrop in one calm fade, not a cut (playtest, 2026-12-12: the lobby flashed)
        backdropFading = true;
        cover.DOFade(0f, BACKDROP_FADE).SetUpdate(true).SetLink(backdrop).OnComplete(() =>
        {
            backdropFading = false;
            if (backdrop != null)
            {
                backdrop.SetActive(false);
                Color c = cover.color;
                c.a = 1f;
                cover.color = c;
            }
        });
    }

    /// <summary>How long the backdrop takes to fade away once the room is up (seconds)</summary>
    public const float BACKDROP_FADE = 0.3f;
    bool backdropFading;

    /// <summary>
    /// The Find prompt (F / LB): what pressing it does (MatchRules.FindPrompt), shown on the host only, friends-only
    /// lobbies too (F there starts looking); a client's press does nothing. An older scene without one gets it built at
    /// the end of the prompt row (MATCH RULES is built after it). Set only when it changes
    /// </summary>
    internal void ShowFindPrompt(bool shown, bool looking)
    {
        int state = !shown ? 0 : looking ? 2 : 1;
        if (state == findPromptState)
            return;

        if (findPrompt == null)
        {
            if (!shown)
                return;
            findPrompt = BuildFindPrompt();
            if (findPrompt == null)
                return;
        }

        findPromptState = state;
        if (shown)
        {
            TMP_Text label = PromptWord(findPrompt.transform);
            if (label != null)
                label.text = MatchRules.FindPrompt(looking);
        }
        if (findPrompt.activeSelf != shown)
            findPrompt.SetActive(shown);
    }

    // A prompt's word (its Label; an older scene's, the first word that isn't HOLD)
    static TMP_Text PromptWord(Transform prompt)
    {
        Transform label = prompt.Find("Label");
        TMP_Text word = label != null ? label.GetComponent<TMP_Text>() : null;
        if (word != null)
            return word;
        foreach (TMP_Text each in prompt.GetComponentsInChildren<TMP_Text>(true))
        {
            if (each.name != HOLD_WORD)
                return each;
        }
        return null;
    }

    /// <summary>
    /// The word HOLD before a prompt's button, in its word's font and size: shown while the prompt is held, not tapped.
    /// Made the first time it shows
    /// </summary>
    internal static void ShowHoldWord(Transform prompt, bool on)
    {
        if (prompt == null)
            return;
        Transform hold = prompt.Find(HOLD_WORD);
        if (hold == null)
        {
            if (!on)
                return;
            TMP_Text like = PromptWord(prompt);
            TextMeshProUGUI word = new GameObject(HOLD_WORD, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            word.gameObject.layer = prompt.gameObject.layer;
            word.transform.SetParent(prompt, false);
            word.transform.SetSiblingIndex(0);
            if (like != null)
            {
                word.font = like.font;
                word.fontSize = like.fontSize;
                word.color = like.color;
            }
            word.alignment = TextAlignmentOptions.Left;
            word.enableWordWrapping = false;
            word.raycastTarget = false;
            LocalizedText.On(word, "cutscene.hold");
            hold = word.transform;
        }
        if (hold.gameObject.activeSelf != on)
            hold.gameObject.SetActive(on);
    }

    GameObject BuildFindPrompt()
    {
        Transform row = root != null ? root.transform.Find("Prompts") : null;
        if (row == null)
            return null;

        GameObject prompt = ButtonPrompt.Build(row, FIND_PROMPT, ButtonPrompt.Art(ButtonPrompt.LEFT_SHOULDER),
            readyLine != null ? readyLine.font : null, 56, 36);
        if (rulesPrompt != null)
            prompt.transform.SetSiblingIndex(rulesPrompt.transform.GetSiblingIndex());
        return prompt;
    }

    /// <summary>
    /// F / LB with FIND, large, over every free seat's podium: shown while this machine hosts and isn't looking for
    /// players yet (pressing it starts), and the room is up to place it. Built the first time one shows; set only when
    /// it changes
    /// </summary>
    internal void ShowFindHints(bool shown, TicketState[] states)
    {
        int state = 0;
        if (shown && states != null)
        {
            for (int i = 0; i < states.Length && i < Constants.MAX_PLAYERS; i++)
            {
                if (!states[i].Taken)
                    state |= 1 << i;
            }
        }
        if (state == findHintsState)
            return;

        if (seatFinds == null)
        {
            if (state == 0)
                return;
            seatFinds = BuildSeatFinds();
            if (seatFinds == null)
                return;
            // Over its seat before it's first drawn
            DispatchRoom room = DispatchRoom.Current;
            if (room != null && room.RoomCamera != null)
                PlaceSeatFinds(room.RoomCamera, room.Seats, seatFinds);
        }

        findHintsState = state;
        for (int i = 0; i < seatFinds.Length; i++)
        {
            bool on = (state & (1 << i)) != 0;
            if (seatFinds[i] != null && seatFinds[i].activeSelf != on)
                seatFinds[i].SetActive(on);
        }
    }

    // Each seat's F / LB (SEAT_FIND_SIZE) with FIND under it, hidden, with the tickets (behind the banner and the
    // prompts); null when the button art is missing
    GameObject[] BuildSeatFinds()
    {
        ButtonArtSet.Glyph art = ButtonPrompt.Art(ButtonPrompt.LEFT_SHOULDER);
        if (art.xbox == null)
            return null;

        Transform area = tickets != null && tickets.Length > 0 && tickets[0] != null ? tickets[0].transform.parent : null;
        if (area == null)
            area = root != null ? root.transform : transform;

        GameObject[] finds = new GameObject[Constants.MAX_PLAYERS];
        for (int i = 0; i < finds.Length; i++)
        {
            GameObject find = new GameObject(SEAT_FIND + " " + (i + 1), typeof(RectTransform));
            find.layer = area.gameObject.layer;
            find.transform.SetParent(area, false);
            RectTransform rect = (RectTransform)find.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(SEAT_FIND_SIZE, SEAT_FIND_SIZE);

            Image button = ButtonPrompt.Button(find.transform, art, SEAT_FIND_SIZE);
            ButtonGlyph glyph = button.GetComponent<ButtonGlyph>();
            glyph.keyboardScale = SEAT_FIND_KEY;
            glyph.Show(LastDevice.Current);

            TextMeshProUGUI word = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            word.gameObject.layer = find.layer;
            word.transform.SetParent(find.transform, false);
            if (readyLine != null)
                word.font = readyLine.font;
            word.fontSize = SEAT_FIND_WORD;
            word.color = Color.white;
            word.alignment = TextAlignmentOptions.Center;
            word.enableWordWrapping = false;
            word.raycastTarget = false;
            word.text = SeatFindWords();
            RectTransform under = word.rectTransform;
            under.anchorMin = under.anchorMax = new Vector2(0.5f, 0);
            under.pivot = new Vector2(0.5f, 1);
            under.sizeDelta = new Vector2(SEAT_FIND_SIZE * 3, SEAT_FIND_WORD * 1.2f);
            under.anchoredPosition = Vector2.zero;

            find.SetActive(false);
            finds[i] = find;
        }
        return finds;
    }

    /// <summary>
    /// Puts each seat's FIND (centre-anchored in its parent) SEAT_FIND_RISE of the gap between seats above its seat, as
    /// the camera sees it. A seat that's missing or behind the camera leaves its FIND where it is
    /// </summary>
    internal static void PlaceSeatFinds(Camera cam, GameObject[] seats, GameObject[] finds)
    {
        if (seats == null || seats.Length < 2 || seats[0] == null || seats[1] == null)
            return;

        Vector3 rise = Vector3.up * Vector3.Distance(seats[0].transform.position, seats[1].transform.position) * SEAT_FIND_RISE;
        for (int i = 0; i < finds.Length && i < seats.Length; i++)
        {
            RectTransform rect = finds[i] == null ? null : finds[i].transform as RectTransform;
            RectTransform area = rect == null ? null : rect.parent as RectTransform;
            if (area == null || seats[i] == null)
                continue;

            Vector3 viewport = cam.WorldToViewportPoint(seats[i].transform.position + rise);
            if (!DispatchRules.InView(viewport))
                continue;

            rect.anchoredPosition = DispatchRules.ViewportToCanvas(viewport, area.rect.size);
        }
    }

    /// <summary>
    /// The A / Space prompt's word: in a matchmaking queue whose start hasn't passed (inQueue: OnlineGame.Voting), the vote
    /// to start (MatchRules.VotePrompt, with this machine's vote and the count so far); CLOCK IN otherwise. Set only when it
    /// changes
    /// </summary>
    internal void ShowClockIn(bool inQueue, bool voted, int votes, int seats)
    {
        if (clockInKeyed && inQueue == clockInQueue
            && (!inQueue || (voted == clockInVoted && votes == clockInVotes && seats == clockInSeats)))
            return;

        if (clockInLabel == null)
        {
            if (clockInLookedUp)
                return; // the scene has none: not looked for again every frame
            clockInLookedUp = true;
            Transform word = root != null ? root.transform.Find(CLOCK_IN_LABEL) : null;
            clockInLabel = word != null ? word.GetComponent<TMP_Text>() : null;
            if (clockInLabel == null)
                return;
        }

        clockInKeyed = true;
        clockInQueue = inQueue;
        clockInVoted = voted;
        clockInVotes = votes;
        clockInSeats = seats;
        clockInLabel.text = inQueue ? MatchRules.VotePrompt(voted, votes, seats) : Loc.Get("dispatch.clockin");
    }

    /// <summary>
    /// The B prompt's word: UNREADY while this machine's player is clocked in or has voted to start (B takes it back
    /// rather than leaving), LEAVE otherwise. Set only when it changes
    /// </summary>
    internal void ShowLeave(bool unready)
    {
        int state = unready ? 1 : 0;
        if (state == leaveState)
            return;

        if (leaveLabel == null)
        {
            if (leaveLookedUp)
                return;
            leaveLookedUp = true;
            Transform word = root != null ? root.transform.Find(LEAVE_LABEL) : null;
            leaveLabel = word != null ? word.GetComponent<TMP_Text>() : null;
            if (leaveLabel == null)
                return;
        }

        leaveState = state;
        leaveLabel.text = Loc.Get(unready ? "dispatch.unready" : "dispatch.leave");
    }

    // Whether this machine's first local player is ready or has voted to start (the slots by index, no iterator)
    static bool LocalReadyOrVoted()
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null)
            return false;
        for (int i = 0; i < Constants.MAX_PLAYERS; i++)
        {
            PlayerSlot slot = players.Roster[i];
            if (slot == null || !slot.IsLocal)
                continue;
            PlayerUIHandler handler = slot.Input == null ? null : slot.Input.GetComponent<PlayerUIHandler>();
            MenuInteractions menu = handler == null ? null : handler.menuInteractions;
            return menu != null && (menu.Voted || menu.ReadiedUp);
        }
        return false;
    }

    // Whether this machine's player has voted to start. With two or more at one screen, the prompt shows the first's.
    // Read every frame in a queue: the slots by index, no iterator to allocate
    static bool LocalVoted()
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null)
            return false;
        for (int i = 0; i < Constants.MAX_PLAYERS; i++)
        {
            PlayerSlot slot = players.Roster[i];
            if (slot == null || !slot.IsLocal)
                continue;
            PlayerUIHandler handler = slot.Input == null ? null : slot.Input.GetComponent<PlayerUIHandler>();
            return handler != null && handler.menuInteractions != null && handler.menuInteractions.Voted;
        }
        return false;
    }

    float promptsLaidOut = -1f;
    int promptsCentred = -1; // the prompt row's child count when it was last made to centre itself

    /// <summary>The gap kept clear at each side of the screen by the bottom prompt row (canvas units)</summary>
    public const float PROMPT_MARGIN = 40f;
    /// <summary>The gap between two prompts in the bottom row, and between a prompt's button and its word</summary>
    public const float PROMPT_SPACING = 64f, PROMPT_GAP = 12f;
    const float PROMPT_BUTTON = 56f;

    /// <summary>
    /// Makes the bottom prompt row centre itself on the screen whatever its prompts' widths: it reads each prompt's own
    /// width (button art and word) and takes just that much room, centred on its anchor. A row of a fixed width that only
    /// placed its prompts centred them while they fitted inside it; wider (the host's FIND PLAYERS and MATCH RULES, a
    /// wide button, a longer language) they started at its left edge and ran off to the right (playtest, 2026-12-01).
    /// Older scenes' rows are put right by the board at runtime; the builder makes them this way
    /// </summary>
    internal static void CentrePromptRow(RectTransform row)
    {
        HorizontalLayoutGroup line = row.GetComponent<HorizontalLayoutGroup>();
        if (line != null)
        {
            line.childAlignment = TextAnchor.MiddleCenter;
            line.childControlWidth = true;
            line.childForceExpandWidth = false;
            line.spacing = PROMPT_SPACING;
        }
        ContentSizeFitter fit = row.GetComponent<ContentSizeFitter>();
        if (fit == null)
            fit = row.gameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        row.pivot = new Vector2(0.5f, row.pivot.y);
        // The row sizes its prompts now: a prompt's own fitter would fight it
        foreach (Transform prompt in row)
        {
            ContentSizeFitter own = prompt.GetComponent<ContentSizeFitter>();
            if (own != null)
                own.enabled = false;
            LayOutPrompt(prompt as RectTransform);
        }
    }

    /// <summary>
    /// A prompt saved by an older builder is a fixed-width box with its word stretched across it and no layout of its
    /// own, so a row that sizes its prompts read it as 0 wide and piled every prompt on one spot (playtest,
    /// 2026-12-03). Such a prompt gets the builder's layout: its button, then its word, side by side, as wide as they are
    /// </summary>
    internal static void LayOutPrompt(RectTransform prompt)
    {
        if (prompt == null || prompt.GetComponent<HorizontalLayoutGroup>() != null)
            return;
        HorizontalLayoutGroup line = prompt.gameObject.AddComponent<HorizontalLayoutGroup>();
        line.spacing = PROMPT_GAP;
        line.childAlignment = TextAnchor.MiddleLeft;
        line.childControlWidth = line.childControlHeight = true;
        line.childForceExpandWidth = line.childForceExpandHeight = false;
        foreach (Transform part in prompt)
        {
            if (part.GetComponent<Image>() != null && part.GetComponent<LayoutElement>() == null)
            {
                // The button keeps its height; ButtonGlyph widens it to its art's shape (a key is wider than a button)
                LayoutElement size = part.gameObject.AddComponent<LayoutElement>();
                float height = ((RectTransform)part).rect.height > 0f ? ((RectTransform)part).rect.height : PROMPT_BUTTON;
                size.preferredHeight = height;
                size.preferredWidth = height;
                ButtonGlyph glyph = part.GetComponent<ButtonGlyph>();
                if (glyph != null)
                    glyph.Refresh();
            }
            TMP_Text word = part.GetComponent<TMP_Text>();
            if (word != null)
            {
                word.enableWordWrapping = false;
                word.alignment = TextAlignmentOptions.Left;
            }
        }
    }

    // The prompt row centres itself (CentrePromptRow, again whenever a prompt is added to it), and shrinks to fit across
    // the screen when its prompts are wider than it (DispatchRules.PromptRowScale). A prompt's button art changes width
    // with the device (a key is wider than a pad button: after a match the last device can differ): once the prompts'
    // widths change the row lays out again at once, or LEAVE and MATCH RULES overlap for a frame (playtest, 2026-11-20)
    void RelayoutPrompts()
    {
        RectTransform row = root != null ? root.transform.Find("Prompts") as RectTransform : null;
        if (row == null)
            return;
        if (row.childCount != promptsCentred)
        {
            promptsCentred = row.childCount;
            CentrePromptRow(row);
        }
        float scale = DispatchRules.PromptRowScale(row.rect.width, ((RectTransform)root.transform).rect.width, PROMPT_MARGIN);
        if (!Mathf.Approximately(row.localScale.x, scale))
            row.localScale = new Vector3(scale, scale, 1f);
        float widths = 0f;
        for (int i = 0; i < row.childCount; i++)
        {
            RectTransform prompt = row.GetChild(i) as RectTransform;
            if (prompt != null && prompt.gameObject.activeSelf)
                widths += prompt.rect.width + 1000f * (i + 1);
        }
        if (Mathf.Approximately(widths, promptsLaidOut))
            return;
        promptsLaidOut = widths;
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(row);
    }

    /// <summary>
    /// Start (M on a keyboard): MATCH RULES, in the prompt row, while this machine hosts (only the host changes them)
    /// </summary>
    void ShowRulesPrompt(bool host)
    {
        if (rulesPrompt == null)
        {
            Transform row = root != null ? root.transform.Find("Prompts") : null;
            if (row == null)
                return;
            rulesPrompt = RulesPrompt.Build(row, readyLine != null ? readyLine.font : null, 56, 36);
        }
        if (rulesPrompt.activeSelf != host)
            rulesPrompt.SetActive(host);
    }

    // The matchmaking line, set only when it changes. A client can't see whether the host's lobby is open, so it shows the
    // host's countdown when there is one
    void ShowMatchmaking()
    {
        if (matchmakingLine == null)
            return;

        OnlinePlay play = OnlinePlay.Instance;
        OnlineGame game = OnlineGame.Playing;
        bool host = play != null && play.Lobby != null && play.Lobby.IsHost;
        bool filling = host ? play.Lobby.Filling : game != null && game.InQueue;
        bool searching = play != null && play.Match != null && play.Match.Searching;
        float remaining = game == null ? 0 : game.AutoStartRemaining;
        ShowMatchmaking(filling, searching, remaining, game == null ? 0 : game.SeatsTaken, game != null && game.ShowNudge);
    }

    /// <summary>
    /// Sets the matchmaking line from its inputs. The line is rebuilt (MatchRules.StatusLine allocates) only when filling,
    /// searching, the whole seconds shown (the ceiling of the time left), the seats taken or the nudge change, not every
    /// frame of a countdown
    /// </summary>
    internal void ShowMatchmaking(bool filling, bool searching, float remaining, int seatsTaken, bool nudge)
    {
        if (matchmakingLine == null)
            return;

        int seconds = remaining > 0 ? (int)System.Math.Ceiling(remaining) : 0;
        if (statusKeyed && filling == statusFilling && searching == statusSearching && seconds == statusSeconds
            && seatsTaken == statusSeats && nudge == statusNudge)
            return;

        statusKeyed = true;
        statusFilling = filling;
        statusSearching = searching;
        statusSeconds = seconds;
        statusSeats = seatsTaken;
        statusNudge = nudge;
        StatusBuilds++;
        string line = MatchRules.StatusLine(filling, searching, remaining, seatsTaken, nudge);
        if (line == statusShown)
            return;

        statusShown = line;
        matchmakingLine.text = line;
    }

    // Player select's canvas comes and goes with its scene
    void Hook()
    {
        PlayerSelectCanvas canvas = PlayerSelectCanvas.Instance;
        if (canvas == null)
            return;

        hooked = canvas;
        canvas.CountdownBegan += OnCountdownBegan;
        canvas.CountdownStopped += OnCountdownStopped;
    }

    bool entrance; // the board opened from the title screen: its tickets light up once the room can be seen

    // The room has just come into view after the lobby opened from the title screen: every held seat's ticket lights up,
    // as a join's does (it showed them while the backdrop still covered the room). Not after a match
    void SetRevealed(bool on)
    {
        if (on == Revealed)
            return;
        Revealed = on;
        if (!on || !entrance || tickets == null)
            return;
        entrance = false;
        for (int i = 0; i < tickets.Length && i < shown.Length; i++)
        {
            if (tickets[i] != null && shown[i].Taken)
                tickets[i].Flash();
        }
    }

    void SetShowing(bool on)
    {
        showing = on;
        Showing = on;
        if (!on)
            Revealed = false;
        GameManager manager = GameManager.Instance;
        entrance = on && manager != null && LobbyEntranceRules.Enters(manager.PreviousState, manager.MainState);
        applied = false;
        if (on)
            System.Array.Clear(shown, 0, shown.Length); // a re-show flashes like the first
        if (root != null)
            root.SetActive(on);
        if (roomCamera != null)
            roomCamera.SetActive(on);

        // The room's scene comes and goes with the board, and its camera with it when the scene was already open
        RoomLoader.SetWanted(on);
        if (DispatchRoom.Current != null)
            DispatchRoom.Current.ShowCamera(on);

        if (PlayerSelectCanvas.Instance != null)
        {
            PlayerSelectCanvas.Instance.SetJoinPromptsHidden(on);
            PlayerSelectCanvas.Instance.SetPlayerViews(on, -1);
            PlayerSelectCanvas.Instance.SetDispatchHidden(on);
        }

        if (!on)
        {
            ShowCustomize(null, null, null);
            ShowLocalSliders(true);
            SetBanner(false);
            statusShown = null;
            statusKeyed = false;
            // Hidden with the board; set again once the board is up
            findPromptState = -1;
            findHintsState = -1;
            clockInKeyed = false;
            if (findPrompt != null)
                findPrompt.SetActive(false);
        }

        // The sliders follow Dispatch's rule while it is up, and come back when it is down
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null)
            return;

        foreach (PlayerSlot slot in players.Roster.Players)
        {
            PlayerUIHandler handler = slot.Input == null ? null : slot.Input.GetComponent<PlayerUIHandler>();
            if (handler != null && handler.menuInteractions != null)
                handler.menuInteractions.RefreshDispatchSliders();
        }
    }

    // The online players' tickets into the buffer (the rules of DispatchRules.Tickets, without its allocations)
    void Gather()
    {
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = new TicketState { Seat = i };

        OnlineGame game = OnlineGame.Playing;
        if (game == null)
            return;

        IReadOnlyList<OnlinePlayer> players = game.Players;
        for (int i = 0; i < players.Count; i++)
        {
            OnlinePlayer p = players[i];
            if (p.Seat < 0 || p.Seat >= buffer.Length)
                continue;

            buffer[p.Seat] = new TicketState
            {
                Seat = p.Seat,
                Taken = true,
                Name = PlayerNames.Shown(p.Name, p.Seat),
                Colour = p.Colour,
                Hat = p.Hat,
                Ready = p.Ready,
                Mine = p.IsOwner,
                SteamId = p.SteamId,
                Voted = p.Voted,
            };
        }
    }

    /// <summary>
    /// Shows the tickets and the ready counter (votes to start, in a matchmaking queue). Out of a queue a ticket never shows
    /// a vote. A ticket that changed since the last call flashes (a seat emptying doesn't). Nothing changed: nothing is
    /// touched
    /// </summary>
    public void Apply(TicketState[] states, bool inQueue = false)
    {
        CustomizationSelector choices = OnlineGame.Playing == null ? null : OnlineGame.Playing.Choices;
        PlayerInstantiate players = PlayerInstantiate.Instance;
        bool changed = !applied || inQueue != shownInQueue;

        for (int i = 0; i < tickets.Length && i < states.Length; i++)
        {
            TicketState s = Shown(states[i], inQueue);
            if (applied && s == shown[i])
                continue;

            changed = true;
            if (tickets[i] == null)
                continue;

            CompanyInformation company = players == null ? null : players.CompanyForSlot(i);
            PlayerColorInformationSO colour = choices == null ? null : OnlineGame.Pick(choices.Colours, s.Colour);
            PlayerHatInformationSO hat = choices == null ? null : OnlineGame.Pick(choices.Hats, s.Hat);
            tickets[i].Show(s, company, colour, hat);

            if (DispatchRules.Flashes(shown[i], s))
                tickets[i].Flash();
        }

        if (!changed)
            return;

        for (int i = 0; i < shown.Length && i < states.Length; i++)
            shown[i] = Shown(states[i], inQueue);
        applied = true;
        shownInQueue = inQueue;

        if (readyLine != null)
            readyLine.text = DispatchRules.ReadyLine(states, inQueue);
    }

    // A ticket as it shows: a vote only in a queue (one left from a closed queue never reads WANTS TO START)
    static TicketState Shown(TicketState state, bool inQueue)
    {
        if (!inQueue)
            state.Voted = false;
        return state;
    }

    // Each ticket over its seat's anchor on the room's board, once the room is loaded
    void FollowRoom()
    {
        DispatchRoom room = DispatchRoom.Current;
        if (!ticketsFollowRoom || room == null || room.RoomCamera == null || tickets == null)
            return;

        if (ticketRects == null)
        {
            ticketRects = new RectTransform[tickets.Length];
            for (int i = 0; i < tickets.Length; i++)
                ticketRects[i] = tickets[i] == null ? null : tickets[i].transform as RectTransform;
        }
        PlaceTickets(room.RoomCamera, room.TicketAnchors, ticketRects);
        if (seatFinds != null)
            PlaceSeatFinds(room.RoomCamera, room.Seats, seatFinds);
        if (avatarFrames != null)
            PlaceAvatars(room.RoomCamera, room.AvatarAnchors, avatarFrames);
    }

    /// <summary>
    /// Each seated player's profile picture, once Steam has it (a free seat, a player without Steam, or a picture still
    /// loading shows none)
    /// </summary>
    internal void ShowAvatars(TicketState[] states, System.Func<ulong, Texture> picture)
    {
        if (avatarFrames == null || avatarPictures == null)
            return;

        for (int i = 0; i < avatarFrames.Length && i < avatarPictures.Length && i < states.Length; i++)
        {
            if (avatarFrames[i] == null || avatarPictures[i] == null)
                continue;

            Texture shown = states[i].Taken && states[i].SteamId != 0 ? picture(states[i].SteamId) : null;
            if (avatarPictures[i].texture != shown)
                avatarPictures[i].texture = shown;
            if (avatarFrames[i].gameObject.activeSelf != (shown != null))
                avatarFrames[i].gameObject.SetActive(shown != null);
        }
    }

    /// <summary>
    /// Hangs each picture frame (by its top edge) just below its anchor as the camera sees it, centred under it. An anchor
    /// that's missing or behind the camera leaves its frame where it is
    /// </summary>
    internal void PlaceAvatars(Camera cam, Transform[] anchors, RectTransform[] frames)
    {
        if (anchors == null)
            return;

        for (int i = 0; i < frames.Length && i < anchors.Length; i++)
        {
            RectTransform frame = frames[i];
            RectTransform area = frame == null ? null : frame.parent as RectTransform;
            if (area == null || anchors[i] == null)
                continue;

            Vector3 viewport = cam.WorldToViewportPoint(anchors[i].position);
            if (!DispatchRules.InView(viewport))
                continue;

            frame.pivot = new Vector2(0.5f, 1);
            frame.anchoredPosition = DispatchRules.ViewportToCanvas(viewport, area.rect.size) - new Vector2(0, AVATAR_DROP);
        }
    }

    /// <summary>
    /// Puts each ticket (centre-anchored in its parent) over its anchor as the camera sees it, sized to TICKET_FILL of the
    /// gap between neighbouring anchors. An anchor that's missing or behind the camera leaves its ticket where it is
    /// </summary>
    internal void PlaceTickets(Camera cam, Transform[] anchors, RectTransform[] rects)
    {
        if (anchors == null)
            return;

        float gap = float.MaxValue;
        bool hasLast = false;
        float lastX = 0;
        for (int i = 0; i < rects.Length && i < anchors.Length; i++)
        {
            RectTransform rect = rects[i];
            RectTransform area = rect == null ? null : rect.parent as RectTransform;
            if (area == null || anchors[i] == null)
                continue;

            Vector3 viewport = cam.WorldToViewportPoint(anchors[i].position);
            if (!DispatchRules.InView(viewport))
                continue;

            rect.anchoredPosition = DispatchRules.ViewportToCanvas(viewport, area.rect.size);
            if (hasLast)
                gap = Mathf.Min(gap, Mathf.Abs(rect.anchoredPosition.x - lastX));
            lastX = rect.anchoredPosition.x;
            hasLast = true;
        }

        if (gap == float.MaxValue || gap <= 0)
            return;
        foreach (RectTransform rect in rects)
        {
            if (rect != null && rect.rect.width > 0)
                rect.localScale = Vector3.one * (gap * TICKET_FILL / rect.rect.width);
        }
    }

    /// <summary>
    /// X's pop-up (CustomizeCard): open on a player's preview, cropped to their ghost, and their choices; device is
    /// theirs, for DONE's button. A null preview or choices closes it. The old builder-made pop-up stays hidden
    /// </summary>
    public void ShowCustomize(Texture preview, CustomizationSelector choices, UnityEngine.InputSystem.InputDevice device)
    {
        if (customizePanel != null && customizePanel.activeSelf)
            customizePanel.SetActive(false);

        bool open = preview != null && choices != null;
        if (customizeCard == null)
        {
            if (!open)
                return;
            customizeCard = CustomizeCard.Build(root != null ? root.transform : transform);
        }
        Transform card = customizeCard.transform;
        if (open && card.parent != null && card.GetSiblingIndex() != card.parent.childCount - 1)
            card.SetAsLastSibling(); // over the rest of the board (a prompt built later included)
        customizeCard.Show(preview, choices, device);
    }

    // A player here with the sliders open (X): their ghost and choices pop up over the board (the quarter-screen panels
    // stay hidden, the board would cover them). The sliders themselves never show on Dispatch: the pop-up shows the choices
    void ShowCustomizingView()
    {
        PlayerSelectCanvas canvas = PlayerSelectCanvas.Instance;
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (canvas == null || players == null)
            return;

        ShowLocalSliders(false);
        PlayerSlot customizing = null;
        PlayerUIHandler customizingHandler = null;
        foreach (PlayerSlot slot in players.Roster.LocalPlayers)
        {
            PlayerUIHandler handler = slot.Input == null ? null : slot.Input.GetComponent<PlayerUIHandler>();
            if (handler != null && handler.menuInteractions != null && handler.menuInteractions.DispatchCustomizing)
            {
                customizing = slot;
                customizingHandler = handler;
                break;
            }
        }
        canvas.SetPlayerViews(true, -1);
        if (customizing == null)
        {
            ShowCustomize(null, null, null);
            return;
        }
        ShowCustomize(canvas.ViewPicture(customizing.Index), customizingHandler.customizationSelector,
            customizing.Input.devices.Count > 0 ? customizing.Input.devices[0] : null);
    }

    // Every local player's sliders shown or hidden (they still work): hidden while the board is up
    static void ShowLocalSliders(bool shown)
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null)
            return;
        foreach (PlayerSlot slot in players.Roster.LocalPlayers)
        {
            PlayerUIHandler handler = slot.Input == null ? null : slot.Input.GetComponent<PlayerUIHandler>();
            if (handler != null && handler.customizationSelector != null)
                handler.customizationSelector.SetSlidersShown(shown);
        }
    }

    /// <summary>The ALL DRIVERS READY banner over the countdown: on or off (on twice leaves one)</summary>
    public void SetBanner(bool on)
    {
        if (banner == null)
            return;
        if (on && !bannerKeyed)
        {
            // Its words follow the key in every language, whatever words the scene was built with (an older build typed
            // ALL ORDERS DISPATCHED)
            bannerKeyed = true;
            TMP_Text words = banner.GetComponentInChildren<TMP_Text>(true);
            if (words != null)
                LocalizedText.On(words, "dispatch.alldispatched");
        }
        if (banner.activeSelf != on)
            banner.SetActive(on);
    }

    bool bannerKeyed; // the banner's words follow their key

    /// <summary>The countdown to the match began</summary>
    public void OnCountdownBegan()
    {
        SetBanner(true);
    }

    /// <summary>The countdown was called off (someone unreadied, or joined)</summary>
    public void OnCountdownStopped()
    {
        SetBanner(false);
    }
}
