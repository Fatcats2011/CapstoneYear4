using System.Collections.Generic;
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

    /// <summary>The Find prompt's name in the prompt row</summary>
    public const string FIND_PROMPT = "Find Prompt";

    /// <summary>The A / Space prompt's name in the prompt row: CLOCK IN, or the vote to start in a matchmaking queue</summary>
    public const string CLOCK_IN_PROMPT = "CLOCK IN";

    /// <summary>Whether the board is up (OnlinePlay hides its hint bar then)</summary>
    public static bool Showing { get; private set; }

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
    int findHintsState = -1; // the tickets' F as last set: 0 hidden, 1 shown (-1: not yet)
    TMP_Text clockInLabel; // the A / Space prompt's word, found in the prompt row
    bool clockInLookedUp; // clockInLabel has been looked for (once)
    const string CLOCK_IN_LABEL = "Prompts/" + CLOCK_IN_PROMPT + "/Label";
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
        Hook();
    }

    void OnDestroy()
    {
        if (hooked != null)
        {
            hooked.CountdownBegan -= OnCountdownBegan;
            hooked.CountdownStopped -= OnCountdownStopped;
        }
        if (showing)
            Showing = false;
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
            ShowFindHints(host && !looking);
            ShowRulesPrompt(host);
            bool voting = game != null && game.Voting; // CLOCK IN again once the queue's start has passed
            ShowClockIn(voting, voting && LocalVoted(), game == null ? 0 : game.Votes, game == null ? 0 : game.SeatsTaken);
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
        if (backdrop != null && backdrop.activeSelf == roomUp)
            backdrop.SetActive(!roomUp);
    }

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
            TMP_Text label = findPrompt.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
                label.text = MatchRules.FindPrompt(looking);
        }
        if (findPrompt.activeSelf != shown)
            findPrompt.SetActive(shown);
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
    /// F / LB under every free ticket's HIRING: shown while this machine hosts and isn't looking for players yet (pressing
    /// it starts). Set only when it changes
    /// </summary>
    internal void ShowFindHints(bool shown)
    {
        int state = shown ? 1 : 0;
        if (state == findHintsState || tickets == null)
            return;

        findHintsState = state;
        foreach (TicketView ticket in tickets)
        {
            if (ticket != null)
                ticket.ShowFindHint(shown);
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

    // The matchmaking line, set only when it changes. A client can't see whether the host's lobby is open, so it shows the
    // host's countdown when there is one
    /// <summary>
    /// Start (M on a keyboard): MATCH RULES, in the prompt row, while this machine hosts (only the host changes them)
    /// </summary>
    float promptsLaidOut = -1f;

    // The prompt row sizes each prompt by its own content, and a prompt's button art changes width with the device (a key
    // is wider than a pad button: after a match the last device can differ). The row lays out before its prompts resize,
    // so once their sizes change it lays out again, or LEAVE and MATCH RULES overlap (playtest, 2026-11-20)
    void RelayoutPrompts()
    {
        RectTransform row = root != null ? root.transform.Find("Prompts") as RectTransform : null;
        if (row == null)
            return;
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

    void SetShowing(bool on)
    {
        showing = on;
        Showing = on;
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

    /// <summary>The "all orders dispatched" banner over the countdown: on or off (on twice leaves one)</summary>
    public void SetBanner(bool on)
    {
        if (banner != null && banner.activeSelf != on)
            banner.SetActive(on);
    }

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
