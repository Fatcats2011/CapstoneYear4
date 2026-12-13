using System;

/// <summary>
/// Playing with friends through lobbies (Steam's in the game):
/// - Host: makes a friends-only lobby for four, tags it with the game and build, hosts the session in it, and opens the
///   invite dialog.
/// - Answer: enters a friend's lobby, checks its tags, and joins its owner's session (a switch under way is dropped).
///   A host alone in its own lobby moves into the friend's as Switch does; a host with others in its lobby is told to
///   leave it first.
/// - Switch (Find, Matchmaker): a host alone in its lobby moves into another open lobby, keeping its own until the new
///   one is entered and its tags pass, and, read live once entered, it is still open with the seats needed.
/// - Lead and Follow (Matchmaker, a party's move): an open lobby's host enters another open lobby that fits its party
///   and, if it still does, tags its own lobby with a move (MatchRules.MOVE_KEY); its friends' machines follow it in
///   (Follow), and the host goes last (FinishLead), or stays if a friend couldn't follow (AbortLead).
/// - The lobby follows the session: it's left whenever the session stops (a host's open lobby back to friends only
///   first), and a lobby that answers after the player moved on is left at once. The host's lobby is joinable only
///   while the game is in its menus.
/// Plain C# over ILobbyService and ISessionControl, so it's tested without Steam. OnlinePlay runs it. See docs/online.md
/// </summary>
public class OnlineLobby
{
    // What a switch is for: it decides what's checked once the lobby is entered, and what happens then
    enum SwitchKind { Find, Answer, Lead, Follow }

    public static string NO_STEAM => Loc.Get("online.nosteam");
    public static string LOBBY_FAILED => Loc.Get("online.lobbyfailed");
    public static string HOST_FAILED => Loc.Get("online.hostfailed");
    public static string JOIN_FAILED => Loc.Get("online.joinfailed");
    public static string INVITE_FROM_STEAM => Loc.Get("online.invitefromsteam");

    readonly ILobbyService lobbies;
    readonly ISessionControl session;
    readonly string build;
    readonly Func<double> clock;
    readonly Func<int> otherMachines;

    /// <summary>Why a lobby switch failed</summary>
    public enum SwitchFailure
    {
        /// <summary>The lobby couldn't be entered</summary>
        CouldNotEnter,
        /// <summary>Its tags aren't this game and build, or someone joined this host first</summary>
        Refused,
        /// <summary>Its host turned this machine away: another took the last seat first</summary>
        NoSeat,
        /// <summary>Its host's session couldn't be joined</summary>
        JoinFailed
    }

    JoinChurn churn;   // this hosting session's reconnect counts (null while not hosting)

    bool creating;   // a lobby is being made to host in
    bool inviteOnCreate = true;   // the lobby being made opens the invite dialog
    bool fillOnCreate;   // the lobby being made opens to anyone
    ulong joining;   // the lobby being entered (0 = none)
    int openSeats = -1;   // the free seats last shown (-1 = none yet)
    ulong switchEntering;   // the lobby being entered to switch to (0 = none)
    ulong switchingTo;   // the lobby switched to, until its host lets this machine in (0 = none)
    ulong answerSwitch;   // a friend's lobby a lone host is switching into to answer their invite (0 = none)
    SwitchKind switchKind;   // what the switch under way is for
    int switchSeats = 1;   // the seats a Find or Lead switch needs free in the lobby it enters
    ulong scouting;   // a Lead's lobby, entered and fit, while this host's friends follow (0 = none)
    bool moving;   // this host's lobby carries a move tag (its party is following it into another lobby)
    bool hostWaiting;   // Host was asked while the last session was still stopping: it hosts once it has (Tick)
    System.Collections.Generic.HashSet<ulong> letIn = new System.Collections.Generic.HashSet<ulong>();   // Steam IDs this host let in

    /// <summary>The lobby this machine is in (0 = none)</summary>
    public ulong Current { get; private set; }

    public bool IsHost { get; private set; }

    string shownLocation = "";
    double locationAt;

    /// <summary>
    /// Host, every frame: tags the lobby with where this host is once Steam knows (its ping location can take a few
    /// seconds after launch), and refreshes it now and then (MatchRules.LOCATION_EVERY), never sending the same again
    /// </summary>
    public void ShowLocation()
    {
        if (!IsHost || Current == 0)
            return;
        if (shownLocation != "" && clock() - locationAt < MatchRules.LOCATION_EVERY)
            return;
        string location = lobbies.MyLocation;
        if (location == "" || location == shownLocation)
            return;
        shownLocation = location;
        locationAt = clock();
        lobbies.SetData(Current, MatchRules.LOCATION_KEY, location);
    }

    /// <summary>Whether the host's lobby is open to anyone (Fill). Friends only otherwise</summary>
    public bool Filling { get; private set; }

    /// <summary>Whether a lobby is being made to host in, or waits for the last session to stop to be made</summary>
    public bool Making { get { return creating || hostWaiting; } }

    /// <summary>The free seats the host's lobby shows (ShowOpenSeats; -1 = none shown yet)</summary>
    public int OpenSeats { get { return openSeats; } }

    /// <summary>
    /// Whether the host's lobby has anyone else in it: a machine connected to its session, or a Steam member still
    /// connecting (playtest, 2026-12-12: a Find moved a host away from a friend who had entered its lobby and was still
    /// connecting). False on a client or without a lobby
    /// </summary>
    public bool HasCompany
    {
        get { return IsHost && Current != 0 && (otherMachines() > 0 || lobbies.MemberCount(Current) > 1); }
    }

    /// <summary>
    /// A client's view of its host's move: the lobby its host is taking the party into (the move tag on its lobby), or 0
    /// </summary>
    public ulong MoveTarget
    {
        get { return IsHost || Current == 0 ? 0 : MatchRules.ParseMove(lobbies.GetData(Current, MatchRules.MOVE_KEY)); }
    }

    /// <summary>The lobby a switch is joining the host of, its own lobby already left (0 = none)</summary>
    public ulong JoiningSwitch { get { return switchingTo; } }

    /// <summary>Whether a Lead's lobby is entered and fits, and this host's lobby tells its friends to follow</summary>
    public bool Leading { get { return scouting != 0; } }

    /// <summary>
    /// A Lead's lobby was entered and still fits the party: this host's lobby now tells its friends to follow (the move
    /// tag), and the host waits for them before it goes (FinishLead) or stays (AbortLead)
    /// </summary>
    public event Action<ulong> Scouted;

    /// <summary>Fill turned on or off, with the new state</summary>
    public event Action<bool> FillChanged;

    /// <summary>A message for the player. Session ends aren't told here: the online game shows those</summary>
    public event Action<string> Notice;

    /// <summary>
    /// Hosting failed, with the reason (also told through Notice): no Steam, no lobby, or the session wouldn't start. Not
    /// raised when the player moved on before the lobby was made (OnlinePlay takes the player back to the title screen)
    /// </summary>
    public event Action<string> HostFailed;

    /// <summary>A switch failed, with the lobby and why. Before the old lobby was left it's kept, still hosted</summary>
    public event Action<ulong, SwitchFailure> SwitchFailed;

    /// <summary>A switch is done: the new lobby's host let this machine in</summary>
    public event Action<ulong> Switched;

    /// <summary>A friend's invite is being answered: it wins over Find, which stops (a switch is dropped)</summary>
    public event Action Answering;

    /// <summary>
    /// An invite answered failed and left the player offline with no lobby: a lone host's move into the friend's lobby
    /// failed after its own lobby and session were left, or a join answered while no lobby was hosted yet failed. The
    /// player was told why (Notice)
    /// </summary>
    public event Action AnswerSwitchFailed;

    /// <summary>
    /// Whether a lone host is moving into a friend's lobby to answer their invite. Between the two sessions it's offline,
    /// so Dispatch stays up meanwhile (OnlinePlay.GettingOnline)
    /// </summary>
    public bool AnsweringBySwitch { get { return answerSwitch != 0; } }

    // A switch is under way: entering the new lobby, joining its host, or leading friends into it
    bool Switching { get { return switchEntering != 0 || switchingTo != 0 || scouting != 0; } }

    /// <param name="build">This build's tag (LobbyRules.BuildTag): the host's lobby carries it, and a friend's lobby must match it</param>
    /// <param name="clock">Seconds, for JoinChurn (null = realtime since startup); tests pass a fake</param>
    /// <param name="otherMachines">How many machines besides the host's are in the hosted session (null = none)</param>
    public OnlineLobby(ILobbyService lobbies, ISessionControl session, string build, Func<double> clock = null,
        Func<int> otherMachines = null)
    {
        this.lobbies = lobbies;
        this.session = session;
        this.build = build;
        this.clock = clock ?? (() => UnityEngine.Time.realtimeSinceStartupAsDouble);
        this.otherMachines = otherMachines ?? (() => 0);

        lobbies.Created += OnCreated;
        lobbies.Entered += OnEntered;
        session.RoleChanged += OnRoleChanged;
        session.Ended += OnEnded;
    }

    /// <summary>
    /// Stops listening to the lobby service and the session (OnlinePlay replaced this flow with another)
    /// </summary>
    public void Detach()
    {
        lobbies.Created -= OnCreated;
        lobbies.Entered -= OnEntered;
        session.RoleChanged -= OnRoleChanged;
        session.Ended -= OnEnded;
    }

    /// <summary>
    /// Makes a lobby and hosts the session in it, then opens the invite dialog. Nothing while one is being made, or while
    /// this machine is in a lobby or a session already. Returns whether a lobby is being made, or was made and hosts
    /// (false when nothing started, or it failed at once)
    /// </summary>
    /// <param name="invite">Whether to open the invite dialog once hosting</param>
    /// <param name="fill">Whether to open the lobby to anyone once hosting (SetFill)</param>
    public bool Host(bool invite = true, bool fill = false)
    {
        if (creating || hostWaiting || Current != 0)
            return false;

        if (session.IsRunning)
        {
            if (!session.Stopping)
                return false;

            // The session just left is still stopping (B, then Online Play again at once): the lobby is made once it has
            // (Tick), rather than nothing at all (playtest, 2026-12-12: Dispatch stayed up with no lobby, for good)
            hostWaiting = true;
            inviteOnCreate = invite;
            fillOnCreate = fill;
            return true;
        }

        if (!lobbies.Available)
        {
            FailHost(NO_STEAM);
            return false;
        }

        // Set first: the lobby may be made before Create returns
        creating = true;
        inviteOnCreate = invite;
        fillOnCreate = fill;
        lobbies.Create(MatchRules.LOBBY_MEMBERS);
        return creating || IsHost;
    }

    /// <summary>
    /// Every frame (OnlinePlay.Update): a lobby asked for while the last session was still stopping is made once it has
    /// </summary>
    public void Tick()
    {
        if (hostWaiting && !session.IsRunning)
        {
            hostWaiting = false;
            Host(inviteOnCreate, fillOnCreate);
        }
    }

    /// <summary>
    /// Drops a lobby still being made, or waiting to be (Find's hosting again given up): one made late is left
    /// </summary>
    public void DropHosting()
    {
        creating = false;
        hostWaiting = false;
    }

    /// <summary>
    /// Opens the host's lobby to anyone (on) or back to friends only (off). The only place a lobby is made public.
    /// Nothing on a client or without a lobby. A full lobby (no free seat) stays out of searches until a seat frees
    /// (ShowOpenSeats), and so does one whose party is moving
    /// </summary>
    public void SetFill(bool on)
    {
        if (!IsHost || Current == 0)
            return;

        if (on)
        {
            lobbies.SetPublic(Current, true);
            if (openSeats < 0)
                openSeats = Constants.MAX_PLAYERS - 1;
            lobbies.SetData(Current, MatchRules.MM_KEY, openSeats != 0 && !moving ? MatchRules.MM_ON : "");
            lobbies.SetData(Current, MatchRules.OPEN_KEY, openSeats.ToString());
        }
        else
        {
            lobbies.SetPublic(Current, false);
            lobbies.SetData(Current, MatchRules.MM_KEY, "");
        }

        if (Filling != on)
        {
            Filling = on;
            FillChanged?.Invoke(on);
        }
    }

    /// <summary>
    /// The free seats (0 to 4) a searching stranger sees on the host's lobby. Host only; written only when it changed
    /// </summary>
    public void ShowOpenSeats(int free)
    {
        if (!IsHost || Current == 0)
            return;

        free = Math.Max(0, Math.Min(Constants.MAX_PLAYERS, free));
        if (free == openSeats)
            return;

        bool wasFull = openSeats == 0;
        openSeats = free;
        lobbies.SetData(Current, MatchRules.OPEN_KEY, free.ToString());

        // A full open lobby leaves the search results to lobbies with room (Steam returns 50 at most), and comes back when
        // a seat frees (playtest, 2026-12-12)
        if (Filling && !moving && wasFull != (free == 0))
            lobbies.SetData(Current, MatchRules.MM_KEY, free == 0 ? "" : MatchRules.MM_ON);
    }

    /// <summary>
    /// A lobby to join (a friend's invite). busy is why this machine can't join now (LobbyRules.Busy), or null. The
    /// latest request wins, over a lobby switch or a lobby being made too: Find stops (Answering), the switch is dropped
    /// first, and a lobby made late is left. A host alone in its own lobby moves into the friend's as Find does (Switch):
    /// its own is kept until the friend's is entered and its tags pass, and a failure is told. A host with others in its
    /// lobby is told to leave it first (playtest, 2026-12-11)
    /// </summary>
    public void Answer(ulong lobby, string busy)
    {
        // The lobby it's in, or already entering, to join or to switch to (a double "Join Game": a second answer would
        // leave it)
        if (lobby == 0 || lobby == Current || lobby == joining || lobby == switchEntering)
            return;

        if (busy != null)
        {
            Tell(busy);
            return;
        }

        // Nobody is dropped by an invite, a friend still connecting neither: the host leaves its lobby itself first
        if (HasCompany)
        {
            Tell(LobbyRules.LEAVE_LOBBY_FIRST);
            return;
        }

        // A switch between sessions (this machine is offline, so not busy): its lobbies and session are left. A lobby
        // still being made to host in (Online Play, or Find's after B) is left when it comes
        Answering?.Invoke();
        CancelSwitch();
        creating = false;
        hostWaiting = false;

        // Hosting alone (still, once Find was dropped): into the friend's lobby the way Find moves. Set first: the lobby
        // may answer before Join returns
        if (IsHost && Current != 0)
        {
            answerSwitch = lobby;
            if (!Switch(lobby))
            {
                answerSwitch = 0;
                Tell(JOIN_FAILED);
            }
            return;
        }

        // Set first: the lobby may answer before Join returns
        joining = lobby;
        lobbies.Join(lobby);
    }

    /// <summary>
    /// Moves into another lobby (Find): enters it while keeping this host's own, and once its tags pass, leaves the own
    /// lobby and session and joins its owner's. Only for a host alone in its session, or a player with no lobby and no
    /// session (a switch that failed after leaving, trying the next lobby). SwitchFailed says why one failed, Switched
    /// when it's done. False (and nothing happens) when it isn't allowed now
    /// </summary>
    /// <param name="seats">The seats this machine's players need free there (Find's; an invite's switch checks none)</param>
    public bool Switch(ulong lobby, int seats = 1)
    {
        if (lobby == 0 || lobby == Current || Switching || creating || hostWaiting || joining != 0)
            return false;

        bool aloneHosting = IsHost && Current != 0 && !HasCompany;
        bool nowhere = Current == 0 && !session.IsRunning;
        if (!aloneHosting && !nowhere)
            return false;

        StartSwitch(lobby, lobby == answerSwitch ? SwitchKind.Answer : SwitchKind.Find, seats);
        return true;
    }

    /// <summary>
    /// A party's move (Matchmaker): this open lobby's host enters another open lobby, keeping its own lobby and session.
    /// Once entered, and only if it's still open with the party's seats free and its own party isn't moving, this host's
    /// lobby tags the move for its friends (Scouted). Fails as Switch does (SwitchFailed). False (and nothing happens)
    /// when this machine isn't an open lobby's host, or a switch is under way
    /// </summary>
    public bool Lead(ulong lobby, int seats)
    {
        if (lobby == 0 || lobby == Current || Switching || creating || hostWaiting || joining != 0 || !IsHost
            || Current == 0 || !Filling)
            return false;

        StartSwitch(lobby, SwitchKind.Lead, seats);
        return true;
    }

    /// <summary>
    /// A friend's machine follows its host's move (MoveTarget): enters the lobby, then leaves its own lobby and session
    /// for that lobby's host. Fails as Switch does. False (and nothing happens) on a host, without a lobby and session, or
    /// while a switch is under way
    /// </summary>
    public bool Follow(ulong lobby)
    {
        if (lobby == 0 || lobby == Current || Switching || creating || hostWaiting || joining != 0 || IsHost
            || Current == 0 || !session.IsRunning)
            return false;

        StartSwitch(lobby, SwitchKind.Follow, 0);
        return true;
    }

    /// <summary>
    /// A Lead's last step, once the friends have gone: this host leaves its own lobby and session and joins the new
    /// lobby's host, as a Find's switch does (Switched or SwitchFailed follows). False when nothing was scouted
    /// </summary>
    public bool FinishLead()
    {
        if (scouting == 0)
            return false;

        ulong lobby = scouting;
        scouting = 0;
        moving = false;
        MoveInto(lobby);
        return true;
    }

    /// <summary>
    /// Drops a Lead: the lobby scouted is left, and this host's lobby stops telling its friends to move (and is found
    /// again, if open). Friends who already moved stay where they went
    /// </summary>
    public void AbortLead()
    {
        if (scouting != 0)
        {
            lobbies.Leave(scouting);
            scouting = 0;
        }

        if (moving)
        {
            moving = false;
            if (IsHost && Current != 0)
            {
                lobbies.SetData(Current, MatchRules.MOVE_KEY, "");
                if (Filling && openSeats != 0)
                    lobbies.SetData(Current, MatchRules.MM_KEY, MatchRules.MM_ON);
            }
        }
    }

    // Set first: the lobby may answer before Join returns
    void StartSwitch(ulong lobby, SwitchKind kind, int seats)
    {
        switchKind = kind;
        switchSeats = seats;
        switchEntering = lobby;
        lobbies.Join(lobby);
    }

    /// <summary>
    /// Drops a switch (Find cancelled): a lobby that hasn't answered yet is left when it answers. Once the old lobby was
    /// left, the new lobby and the session joining its host are left too, and this machine is offline with no lobby
    /// </summary>
    public void CancelSwitch()
    {
        switchEntering = 0;
        answerSwitch = 0;
        AbortLead();
        if (switchingTo == 0)
            return;

        switchingTo = 0;
        LeaveLobby();
        if (session.IsRunning)
            session.Leave();
    }

    /// <summary>
    /// Gives up on the lobby a switch is entering, which Steam hasn't answered (Find's timeout): SwitchFailed says it
    /// couldn't be entered, and a late answer is left. False (and nothing happens) when that lobby isn't being entered
    /// </summary>
    public bool GiveUpEntering(ulong lobby)
    {
        if (lobby == 0 || lobby != switchEntering)
            return false;

        switchEntering = 0;
        FailSwitch(lobby, SwitchFailure.CouldNotEnter);
        return true;
    }

    /// <summary>
    /// Gives up on joining the host of the lobby a switch moved into, which hasn't let this machine in (Find's timeout,
    /// playtest, 2026-12-12: a join that never answered kept the player between sessions for good): the join and that
    /// lobby are left, and SwitchFailed says the join failed. False (and nothing happens) when that join isn't under way
    /// </summary>
    public bool GiveUpJoining(ulong lobby)
    {
        if (lobby == 0 || lobby != switchingTo)
            return false;

        session.Leave();
        // Leaving may already have ended the switch (Offline)
        if (switchingTo == lobby)
            EndSwitch(SwitchFailure.JoinFailed);
        return true;
    }

    /// <summary>
    /// The invite dialog for the lobby this machine is in (nothing without one). Without Steam's overlay the player is
    /// pointed to Steam's friends list
    /// </summary>
    public void Invite()
    {
        if (Current == 0)
            return;

        if (!lobbies.Invite(Current))
            Tell(INVITE_FROM_STEAM);
    }

    /// <summary>
    /// The game's state, every time it changes. A lobby still being made is for player select, and a join is for the
    /// menus: once the player moves on they're dropped. The host's lobby takes friends only in the menus
    /// </summary>
    public void ShowState(GameState state)
    {
        if (state != GameState.PlayerSelect)
        {
            creating = false;
            hostWaiting = false;
            // An invite answered by switching stops with the player leaving Dispatch (playtest, 2026-12-12: B to the title
            // screen during it still took them into the friend's session)
            if (answerSwitch != 0)
                CancelSwitch();
        }
        if (!LobbyRules.InTheMenus(state))
        {
            joining = 0;
            // A switch's lobby answering later is left; Find hears it failed
            ulong entering = switchEntering;
            switchEntering = 0;
            if (entering != 0)
                FailSwitch(entering, SwitchFailure.CouldNotEnter);
        }

        if (IsHost && Current != 0)
            lobbies.SetJoinable(Current, LobbyRules.InTheMenus(state));
    }

    void OnCreated(ulong lobby)
    {
        bool wanted = creating;
        creating = false;

        if (lobby == 0)
        {
            if (wanted)
                FailHost(LOBBY_FAILED);
            return;
        }

        // The player moved on while it was being made
        if (!wanted)
        {
            lobbies.Leave(lobby);
            return;
        }

        lobbies.SetData(lobby, LobbyRules.GAME_KEY, LobbyRules.GAME);
        lobbies.SetData(lobby, LobbyRules.BUILD_KEY, build);
        // Searchers can't ask Steam who owns a lobby they haven't joined, so the host says so
        lobbies.SetData(lobby, MatchRules.OWNER_KEY, lobbies.Me.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // Where this host is, so a searcher can prefer a lobby near it (MatchRules.ByDistance). Steam may not know yet:
        // ShowLocation tags it once it does
        shownLocation = lobbies.MyLocation;
        locationAt = clock();
        lobbies.SetData(lobby, MatchRules.LOCATION_KEY, shownLocation);
        Current = lobby;
        IsHost = true;
        Filling = false;
        openSeats = -1;
        moving = false;
        churn = new JoinChurn(clock);
        letIn.Clear();

        if (!session.Host())
        {
            LeaveLobby();
            FailHost(HOST_FAILED);
            return;
        }

        if (fillOnCreate)
            SetFill(true);
        if (inviteOnCreate)
            Invite();
    }

    void OnEntered(ulong lobby, bool entered)
    {
        if (lobby == switchEntering)
        {
            switchEntering = 0;
            SwitchEntered(lobby, entered);
            return;
        }

        bool wanted = lobby == joining;
        if (wanted)
            joining = 0;

        if (!entered)
        {
            if (wanted)
                FailJoin(EnterFailure(lobbies.WhyNotEntered(lobby)));
            return;
        }

        // Another request came after it, or the player moved on. Not the lobby this machine is in, or moving into: Steam
        // answering one enter twice, or an abandoned enter of the same lobby answering late (playtest, 2026-12-12: that
        // left the lobby just switched into)
        if (!wanted)
        {
            if (lobby != Current && lobby != switchingTo && lobby != scouting)
                lobbies.Leave(lobby);
            return;
        }

        string refusal = LobbyRules.Refusal(lobbies.GetData(lobby, LobbyRules.GAME_KEY),
            lobbies.GetData(lobby, LobbyRules.BUILD_KEY), build);
        if (refusal != null)
        {
            lobbies.Leave(lobby);
            FailJoin(refusal);
            return;
        }

        Current = lobby;
        IsHost = false;

        if (!session.Join(lobbies.Owner(lobby)))
        {
            LeaveLobby();
            FailJoin(JOIN_FAILED);
        }
    }

    // A friend's lobby couldn't be joined: the player hears why, and one left with no lobby (answered from Dispatch while
    // its lobby was still being made) goes back to the title screen as a failed Online Play does (AnswerSwitchFailed)
    void FailJoin(string reason)
    {
        Tell(reason);
        if (Current == 0 && !IsHost)
            AnswerSwitchFailed?.Invoke();
    }

    /// <summary>
    /// The player left Dispatch before getting online (B, offline): a join, switch or lobby under way is dropped, and a
    /// lobby entered and a session still connecting are left (playtest, 2026-12-12: an invite's join went on after B, into
    /// the friend's session from the title screen). Nothing for a host
    /// </summary>
    public void Abandon()
    {
        CancelSwitch();
        creating = false;
        hostWaiting = false;
        // Its answer is left when it comes
        joining = 0;
        if (IsHost)
            return;

        LeaveLobby();
        if (session.IsRunning)
            session.Leave();
    }

    // A switch's lobby answered: the old lobby and session are left only once the new lobby is in and its tags pass
    void SwitchEntered(ulong lobby, bool entered)
    {
        SwitchKind kind = switchKind;
        if (!entered)
        {
            lobbies.Leave(lobby);
            FailSwitch(lobby, SwitchFailure.CouldNotEnter,
                kind == SwitchKind.Answer ? EnterFailure(lobbies.WhyNotEntered(lobby)) : null);
            return;
        }

        // Another build or game, or someone joined (or is joining) this lone host meanwhile (nobody is dragged out)
        string refusal = LobbyRules.Refusal(lobbies.GetData(lobby, LobbyRules.GAME_KEY),
            lobbies.GetData(lobby, LobbyRules.BUILD_KEY), build);
        if (refusal == null && (kind == SwitchKind.Find || kind == SwitchKind.Answer) && HasCompany)
            refusal = LobbyRules.LEAVE_LOBBY_FIRST;
        if (refusal != null)
        {
            lobbies.Leave(lobby);
            FailSwitch(lobby, SwitchFailure.Refused, refusal);
            return;
        }

        // A found lobby, read live now it's entered (Steam's list lags): still open, with the seats, and not moving away
        if (kind == SwitchKind.Find || kind == SwitchKind.Lead)
        {
            SwitchFailure? unfit = Unfit(lobby);
            if (unfit != null)
            {
                lobbies.Leave(lobby);
                FailSwitch(lobby, unfit.Value);
                return;
            }
        }

        // A party's move: the friends follow first, and the host goes once they have (FinishLead)
        if (kind == SwitchKind.Lead)
        {
            scouting = lobby;
            moving = true;
            lobbies.SetData(Current, MatchRules.MOVE_KEY, lobby.ToString(System.Globalization.CultureInfo.InvariantCulture));
            lobbies.SetData(Current, MatchRules.MM_KEY, "");
            Scouted?.Invoke(lobby);
            return;
        }

        MoveInto(lobby);
    }

    // Why a found lobby, entered, won't take this machine's players now (null: it will). Its host stopping looking shows
    // as its matchmaking tag gone (playtest, 2026-12-12: a stranger still sat down in a lobby that had just gone friends
    // only); a lobby full, or whose party is moving away, as no seat
    SwitchFailure? Unfit(ulong lobby)
    {
        if (MatchRules.ParseMove(lobbies.GetData(lobby, MatchRules.MOVE_KEY)) != 0)
            return SwitchFailure.NoSeat;

        int free = MatchRules.FreeSeatsNow(lobbies.GetData(lobby, MatchRules.OPEN_KEY), lobbies.MemberCount(lobby));
        if (!MatchRules.IsOpen(lobbies.GetData(lobby, MatchRules.MM_KEY)))
            return free == 0 ? SwitchFailure.NoSeat : SwitchFailure.Refused;
        if (free < switchSeats)
            return SwitchFailure.NoSeat;
        return null;
    }

    // The old lobby is left before the old session, so its going offline leaves nothing more. From here an end of the
    // session (or Offline) with Current == switchingTo is the new host's join failing
    void MoveInto(ulong lobby)
    {
        switchingTo = lobby;
        LeaveLobby();
        session.Leave();
        Current = lobby;
        IsHost = false;

        if (!session.Join(lobbies.Owner(lobby)))
            EndSwitch(SwitchFailure.JoinFailed);
    }

    // The switched-to lobby's session didn't work out: its lobby is left too
    void EndSwitch(SwitchFailure why)
    {
        ulong lobby = switchingTo;
        switchingTo = 0;
        LeaveLobby();
        FailSwitch(lobby, why);
    }

    // reason: what an invite's switch tells the player, when it knows better than the failure alone (another build)
    void FailSwitch(ulong lobby, SwitchFailure why, string reason = null)
    {
        // An invite answered by switching: the player hears why, and once their own lobby is gone OnlinePlay takes them
        // back to the title screen, as a failed Online Play does. Find's own switches are Find's to tell
        if (lobby != 0 && lobby == answerSwitch)
        {
            answerSwitch = 0;
            Tell(reason ?? AnswerFailure(why));
            if (Current == 0)
                AnswerSwitchFailed?.Invoke();
        }

        SwitchFailed?.Invoke(lobby, why);
    }

    /// <summary>
    /// What the player hears when a friend's lobby couldn't be entered: its match has started (Steam says it's closed), it's
    /// full, or the join failed (playtest, 2026-12-12: an invite into a started match said it may have ended)
    /// </summary>
    public static string EnterFailure(LobbyRefusal why)
    {
        switch (why)
        {
            case LobbyRefusal.Closed:
                return JoinRules.STARTED;
            case LobbyRefusal.Full:
                return JoinRules.FULL;
            default:
                return JOIN_FAILED;
        }
    }

    /// <summary>What the player hears when moving into a friend's lobby to answer an invite failed</summary>
    public static string AnswerFailure(SwitchFailure why)
    {
        switch (why)
        {
            case SwitchFailure.NoSeat:
                return JoinRules.FULL;
            case SwitchFailure.Refused:
                return LobbyRules.LEAVE_LOBBY_FIRST;
            default:
                return JOIN_FAILED;
        }
    }

    void OnRoleChanged(NetworkRole role)
    {
        if (switchingTo != 0 && Current == switchingTo)
        {
            if (role == NetworkRole.Client)
            {
                ulong lobby = switchingTo;
                switchingTo = 0;
                if (lobby == answerSwitch)
                    answerSwitch = 0;
                Switched?.Invoke(lobby);
            }
            else if (role == NetworkRole.Offline)
                EndSwitch(SwitchFailure.JoinFailed);
            return;
        }

        if (role == NetworkRole.Offline)
            LeaveLobby();
    }

    // A joiner who was never let in gets no Offline, only the reason. The host's "full" while switching means another
    // took the last seat first
    void OnEnded(string reason)
    {
        if (switchingTo != 0 && Current == switchingTo)
        {
            EndSwitch(reason == JoinRules.FULL ? SwitchFailure.NoSeat : SwitchFailure.JoinFailed);
            return;
        }

        LeaveLobby();
    }

    // A host's open lobby goes back to friends only before it's left: Steam may hand it to a member who stays
    void LeaveLobby()
    {
        if (Current == 0)
            return;

        bool wasFilling = IsHost && Filling;
        if (wasFilling)
        {
            lobbies.SetPublic(Current, false);
            lobbies.SetData(Current, MatchRules.MM_KEY, "");
        }

        lobbies.Leave(Current);
        Current = 0;
        IsHost = false;
        Filling = false;

        // Raised once the lobby is gone: Find tells this from the host turning Fill off
        if (wasFilling)
            FillChanged?.Invoke(false);
    }

    /// <summary>
    /// Whether a Steam user may connect to this machine's session: only while it hosts a lobby, and only that lobby's
    /// members (SteamPeerRules). A stranger who knows the host's Steam ID is closed before Netcode sees them. Called once
    /// per accepted connection, and a Steam ID that keeps reconnecting is refused for the session (JoinChurn). While the
    /// lobby isn't open to anyone, a member who isn't a Steam friend is let in only if it was let in before in this
    /// hosting session (a stranger who entered while it was open and is reconnecting) (playtest, 2026-12-12)
    /// </summary>
    public bool LetsIn(ulong steamId)
    {
        if (!IsHost || !SteamPeerRules.Accepts(steamId, Current, lobbies) || churn == null)
            return false;

        // A stranger only while the lobby is open to anyone: one whose stale search still entered it after the host
        // stopped looking is turned away (playtest, 2026-12-12). Anyone already let in this session may come back
        if (!Filling && !letIn.Contains(steamId) && !lobbies.IsFriend(steamId))
            return false;

        if (!churn.Allow(steamId))
            return false;
        letIn.Add(steamId);
        return true;
    }

    void Tell(string message)
    {
        Notice?.Invoke(message);
    }

    void FailHost(string reason)
    {
        Tell(reason);
        HostFailed?.Invoke(reason);
    }
}
