using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The game's side of an online session:
/// - this machine's role (GameAuthority) and the scene flow (loads with the whole session: OnlineSceneFlow), with how
///   long each match load took here, in the log;
/// - this machine's player in the seat the host gave them;
/// - other machines' players as scooters in their seats;
/// - every scooter's pose and what it's doing (OnlineDriving);
/// - every order and score (OnlineOrders);
/// - every machine's player finishing the tutorial (OnlineTutorial);
/// - the results' rematch vote (OnlineRematch);
/// - the vote to skip a cutscene (OnlineCutsceneSkip);
/// - the end-of-match awards (OnlineAwards);
/// - the highlight reel's list (OnlineHighlights);
/// - each machine's round trip (OnlinePings);
/// - steals and clashes between players (OnlineSteals);
/// - where players who fall in the water rise (OnlineRespawns);
/// - every player's one-shots, and the host's clock's (OnlineCues);
/// - everyone's colour, hat, readiness and vote to start;
/// - the host's game states;
/// - the host's match clock (MatchClock);
/// - an open lobby starting by itself (AutoStartClock);
/// - why a session ended, in the controller hint bar. A match can't go on without its host: a machine in one goes back to
///   the menu.
/// Whatever starts a session for the game adds it: OnlinePlay (Steam) or the editor's Online menu. See docs/online.md
/// </summary>
public class OnlineGame : MonoBehaviour
{
    /// <summary>How long a message about online play shows (ControllerPrompts)</summary>
    public const float NOTICE_SECONDS = 5f;
    const float TAKE_OUT_WAIT = 3f; // how long a rematch's bots wait for the seats taken out to come free

    static OnlineGame playing; // the game whose session this machine plays online (none offline)

    /// <summary>The game this machine plays online: none offline (Dispatch's board reads its players)</summary>
    public static OnlineGame Playing { get { return playing; } }

    /// <summary>The rules the host has shared (HouseRules.Pack), or null before there's a match object to carry them</summary>
    public int? SharedRules => session != null && session.Match != null ? session.Match.Rules : (int?)null;

    /// <summary>Everyone in the session, whichever machine they are on</summary>
    public IReadOnlyList<OnlinePlayer> Players { get { return session.Players; } }

    /// <summary>
    /// Seconds until the open lobby starts by itself, 0 when no start is set (the host's, shared with every machine)
    /// </summary>
    public float AutoStartRemaining
    {
        get
        {
            OnlineMatch match = session == null ? null : session.Match;
            if (match == null || !session.IsRunning)
                return 0;

            return MatchRules.AutoStartRemaining(match.AutoStartAt, session.Network.ServerTime.Time);
        }
    }

    /// <summary>Whether the host has set an automatic start (a client can't tell whether the lobby is open to anyone otherwise)</summary>
    public bool AutoStartSet
    {
        get
        {
            OnlineMatch match = session == null ? null : session.Match;
            return match != null && session.IsRunning && match.AutoStartAt != 0;
        }
    }

    /// <summary>
    /// Whether the queue's shared start has passed (set, with no time left): every machine readies its players then, and A
    /// clocks in again rather than voting, so a player who backed out of the all-ready countdown can rejoin it
    /// </summary>
    public bool StartPassed { get { return AutoStartSet && AutoStartRemaining <= 0; } }

    /// <summary>Whether A votes to start here: in a queue whose start hasn't passed (the Clock In prompt reads the vote then)</summary>
    public bool Voting { get { return InQueue && !StartPassed; } }

    /// <summary>Whether the host's lobby is a matchmaking queue (open to anyone), on every machine</summary>
    public bool InQueue
    {
        get
        {
            OnlineMatch match = session == null ? null : session.Match;
            return match != null && session.IsRunning && match.Queue;
        }
    }

    /// <summary>How many seats people have taken in the session (CPU drivers aside): two players at one screen take two</summary>
    public int SeatsTaken
    {
        get
        {
            int taken = 0;
            for (int i = 0; i < session.Players.Count; i++) // read every frame: no enumerator to allocate
            {
                if (Seated(session.Players[i]))
                    taken++;
            }
            return taken;
        }
    }

    /// <summary>
    /// How many of the seated players have voted to start (a player who leaves takes their vote with them). Out of a queue
    /// none counts: a vote belongs to the queue it was cast in
    /// </summary>
    public int Votes
    {
        get
        {
            if (!InQueue)
                return 0;
            int votes = 0;
            for (int i = 0; i < session.Players.Count; i++)
            {
                OnlinePlayer player = session.Players[i];
                if (Seated(player) && player.Voted)
                    votes++;
            }
            return votes;
        }
    }

    /// <summary>
    /// Whether to nudge the players to vote: in a queue with a vote that could pass (2 seats or more), nobody new has joined
    /// for MatchRules.NUDGE_AFTER since the last arrival, the queue opening or the lobby coming back from a match, and no
    /// countdown runs
    /// </summary>
    public bool ShowNudge
    {
        get
        {
            OnlineMatch match = session == null ? null : session.Match;
            if (match == null || !session.IsRunning || !match.Queue)
                return false;

            return MatchRules.ShowNudge(match.LastArrivalAt, session.Network.ServerTime.Time, AutoStartSet, SeatsTaken);
        }
    }

    // A person in a seat (not a CPU driver, and seated by the host)
    static bool Seated(OnlinePlayer player)
    {
        return player != null && !player.IsBot && player.Seat >= 0 && player.Seat < Constants.MAX_PLAYERS;
    }

    /// <summary>Player select's colours and hats</summary>
    public CustomizationSelector Choices { get { return choices; } }

    // What this machine shows of another machine's player
    class RemotePlayer
    {
        public RemoteAvatar Avatar;
        public int Seat;
        public int Colour = -1;
        public int Hat = -1;
        public bool Ready;  // the readiness applied here (PlayerInstantiate.SetRemoteReady)
        public bool Forced; // host: made ready for the automatic start, whatever their own machine says
        public readonly RestyleWatch Restyle = new RestyleWatch(); // when their ghost shows off a new look: as their pop-up closes
    }

    OnlineSession session;
    OnlinePrefabs prefabs;
    OnlineSceneFlow sceneFlow;
    CustomizationSelector choices; // player select's colours and hats, from the local player's prefab
    string myName; // this machine's Steam name, cleaned (null until first shared, and again after the session ends)
    ulong myId;    // this machine's Steam ID (0 until first shared, or without Steam)
    readonly List<OnlinePlayer> localPlayers = new List<OnlinePlayer>(); // this machine's players (several can share its screen)
    readonly SeatAsker asker = new SeatAsker(); // the seats asked of the host for this machine's players without one
    PlayerInstantiate hooked;     // the player manager whose seats given back this hears
    readonly List<OnlinePlayer> waiting = new List<OnlinePlayer>(); // other machines' players, until their seat is free here
    readonly Dictionary<OnlinePlayer, RemotePlayer> remotes = new Dictionary<OnlinePlayer, RemotePlayer>();
    OnlineOrders orders;     // the host's orders and scores, on this machine
    OnlineSteals steals;     // the host's steals and clashes, on this machine
    OnlineRespawns respawns; // the host's respawn points, on this machine
    HostQueue hostMessages;  // client: the host's states, order changes, hits and respawn points, which wait while this machine's new scene comes up
    string pendingNotice;    // why the session ended, to say again once the menus are up
    bool wasInMenus = true; // the last state applied was in the menus (the host drops unready seats leaving them)
    readonly AutoStartClock autoStartClock = new AutoStartClock(); // host: when an open lobby starts by itself
    double countingTo;       // the automatic start this machine saw counting down (only a start seen counting readies)
    double readiedFor;       // the automatic start this machine's players were readied for
    double graceFor;         // host: the automatic start whose grace ran out (other machines' players made ready, or already counting down)
    double forcedFor;        // host: the automatic start other machines' players were made ready for
    readonly List<OnlinePlayer> botsToSeat = new List<OnlinePlayer>(); // host: CPU drivers spawned, until their seat is free here
    readonly HashSet<int> takenOutSeats = new HashSet<int>(); // host: the seats the results' vote took out of the rematch
    readonly HashSet<OnlinePlayer> seatedBots = new HashSet<OnlinePlayer>(); // host: CPU drivers with a scooter here

    /// <summary>
    /// Plays the game over a session (adds an OnlineGame to its object)
    /// </summary>
    public static OnlineGame Attach(OnlineSession session)
    {
        OnlineGame game = session.gameObject.AddComponent<OnlineGame>();
        game.Begin(session);
        return game;
    }

    /// <summary>
    /// Leaves the session this machine plays online (B in player select), whichever started it. Nothing offline. The
    /// host leaving ends the match for everyone
    /// </summary>
    public static void LeaveOnline()
    {
        if (playing != null)
            playing.session.Leave();
    }

    /// <summary>
    /// Whether a machine has left the match: none of its players remain (a seat it gave back, with others still here,
    /// isn't the machine leaving)
    /// </summary>
    /// <param name="ownersLeft">The machines of the players still in the session</param>
    /// <summary>
    /// The seats the host still has this machine's players in, though this machine gave them back: a give-back the
    /// host's rate limit dropped. They're given back again
    /// </summary>
    public static List<int> SeatsToGiveBack(IEnumerable<int> ownedSeats, ICollection<int> heldSeats)
    {
        List<int> back = new List<int>();
        foreach (int seat in ownedSeats)
        {
            if (!heldSeats.Contains(seat))
                back.Add(seat);
        }
        return back;
    }

    public static bool MachineGone(IEnumerable<ulong> ownersLeft, ulong machine)
    {
        foreach (ulong owner in ownersLeft)
        {
            if (owner == machine)
                return false;
        }
        return true;
    }

    /// <summary>
    /// The state a client shows for the host's: the host's own menus (options, credits) show as the title screen
    /// </summary>
    public static GameState ForClient(GameState hostState)
    {
        return hostState == GameState.Options || hostState == GameState.Credits ? GameState.Menu : hostState;
    }

    /// <summary>
    /// An item of player select's list by the index another machine sent, or null when this build's list has no such
    /// item
    /// </summary>
    public static T Pick<T>(IReadOnlyList<T> list, int index) where T : class
    {
        return list != null && index >= 0 && index < list.Count ? list[index] : null;
    }

    void Begin(OnlineSession onlineSession)
    {
        session = onlineSession;
        prefabs = OnlinePrefabs.Load();
        sceneFlow = new OnlineSceneFlow(SceneFlow.Current, SceneFlow.Loader, RealTime);
        sceneFlow.LoadTimed += LogLoad;
        sceneFlow.RematchStarted += TopUpBotsForRematch;
        RematchSync.TakenOut += NoteTakenOut;
        hostMessages = new HostQueue(IsChangingScene);
        sceneFlow.SceneChanged += hostMessages.Release;
        choices = prefabs.LocalPlayerPrefab.GetComponentInChildren<CustomizationSelector>(true);

        // Every frame, this machine's scooter goes out and the other machines' come in
        gameObject.AddComponent<OnlineDriving>().Begin(session);

        // The host's orders and scores, on every machine
        orders = gameObject.AddComponent<OnlineOrders>();
        orders.Begin(session);

        // The tutorial ends once every machine's player has finished it
        gameObject.AddComponent<OnlineTutorial>().Begin(session);

        // The results' rematch vote: the host holds it, every machine sees it
        gameObject.AddComponent<OnlineRematch>().Begin(session);

        // Skipping a cutscene: everyone's vote, counted on the host
        gameObject.AddComponent<OnlineCutsceneSkip>().Begin(session);

        // The end-of-match awards: picked on the host, shown on every machine
        gameObject.AddComponent<OnlineAwards>().Begin(session);

        // The highlight reel's list: made on the host, played on every machine at the same moment
        gameObject.AddComponent<OnlineHighlights>().Begin(session);

        // Each machine's round trip, measured on the host, for the pause menu
        gameObject.AddComponent<OnlinePings>().Begin(session);

        // Steals and clashes between machines' players: the host decides each one
        steals = gameObject.AddComponent<OnlineSteals>();
        steals.Begin(session);

        // Bumps between machines' scooters: the host passes each one on, and the bumped player's own machine pushes them
        gameObject.AddComponent<OnlineBumps>().Begin(session);

        // Where players who fall in the water rise: the host picks for everyone
        respawns = gameObject.AddComponent<OnlineRespawns>();
        respawns.Begin(session);

        // What a scooter does in a moment (a boost, a full horn…) plays on every machine
        gameObject.AddComponent<OnlineCues>().Begin(session);

        // Kings Crown, Infection, Hot Potato: the host's crown, catches and potato show on every machine
        gameObject.AddComponent<OnlineModes>().Begin(session);

        // The host decides achievements; each machine unlocks its own player's
        IAchievementStore achievements = SteamFeatures.Instance != null ? SteamFeatures.Instance.Achievements : new SteamAchievementStore();
        gameObject.AddComponent<OnlineAchievements>().Begin(session, achievements);

        session.RoleChanged += OnRoleChanged;
        session.Ended += ShowEnd;
        session.SeatRefused += OnSeatRefused;
        session.PlayerSpawned += OnPlayerSpawned;
        session.PlayerDespawned += OnPlayerDespawned;
        session.MatchSpawned += OnMatchSpawned;
        if (GameManager.Instance != null)
            GameManager.Instance.StateApplied += OnStateApplied;

        // A session that's running already
        foreach (OnlinePlayer player in session.Players)
            OnPlayerSpawned(player);
        if (session.Match != null)
            OnMatchSpawned(session.Match);
        if (session.Role != NetworkRole.Offline)
            OnRoleChanged(session.Role);
    }

    void OnDestroy()
    {
        if (session != null)
        {
            session.RoleChanged -= OnRoleChanged;
            session.Ended -= ShowEnd;
            session.SeatRefused -= OnSeatRefused;
            session.PlayerSpawned -= OnPlayerSpawned;
            session.PlayerDespawned -= OnPlayerDespawned;
            session.MatchSpawned -= OnMatchSpawned;
            if (session.Match != null)
            {
                session.Match.StateReceived -= FollowHost;
                session.Match.OrderReceived -= FollowHostOrder;
                session.Match.HitReceived -= FollowHostHit;
                session.Match.RespawnReceived -= FollowHostRespawn;
                session.Match.ReturnRequested -= DropAbandonedMatch;
            }
        }
        RematchSync.TakenOut -= NoteTakenOut;
        if (sceneFlow != null)
        {
            sceneFlow.RematchStarted -= TopUpBotsForRematch;
            sceneFlow.Unlink();
        }
        if (GameManager.Instance != null)
            GameManager.Instance.StateApplied -= OnStateApplied;
        HookPlayers(null);
        if (playing == this)
            playing = null;
    }

    // This machine's role and scene flow follow the session's
    void OnRoleChanged(NetworkRole role)
    {
        GameAuthority.Role = role;

        if (role != NetworkRole.Offline)
        {
            playing = this;
            SceneFlow.Current = sceneFlow;
            return;
        }

        if (playing == this)
            playing = null;
        SceneFlow.Current = null;
        sceneFlow.Unlink();
        hostMessages.Clear();
        // The host's seat lists belong to that session: a session that left before its rematch never cleared them
        takenOutSeats.Clear();
        botsToSeat.Clear();
        seatedBots.Clear();
        PlayerInstantiate players = PlayerInstantiate.Instance;
        // Player select doesn't count down to an offline match nobody chose: this machine's players unready first, which
        // also stops a countdown that's running. Removing the others then starts none
        if (players != null && GameManager.Instance != null && GameManager.Instance.MainState == GameState.PlayerSelect)
            players.UnreadyLocalPlayers();
        // A vote to start belongs to the session it was cast in
        if (players != null)
            ClearLocalVotes(players);
        foreach (RemotePlayer remote in remotes.Values)
        {
            if (players != null)
                players.RemoveRemotePlayer(remote.Seat);
        }
        remotes.Clear();
        RecheckTutorial();
        waiting.Clear();
        localPlayers.Clear();
        myName = null;
        myId = 0;
        asker.Reset();
        countingTo = readiedFor = graceFor = forcedFor = 0; // the next session's server time starts again
        autoStartClock.Reset();
        if (players != null)
            players.GoOffline();
    }

    // The session ended by itself (the host left, turned this player away, or couldn't be reached; on the host, its own
    // connection failed): the player hears why. A match can't go on without its host: a machine in one, or on its way
    // into one, goes back to the menu (the local loader's way, by now), where it hears why again
    void ShowEnd(string reason)
    {
        ControllerPrompts.Instance.ShowHint(reason, NOTICE_SECONDS);

        GameManager game = GameManager.Instance;
        if (game == null || LobbyRules.InTheMenus(game.MainState))
            return;

        pendingNotice = reason;
        ISceneFlow flow = SceneFlow.Current;
        if (flow != null)
            flow.ReturnToMenu();
    }

    void OnPlayerSpawned(OnlinePlayer player)
    {
        // Host: a CPU driver is the host's, but nobody sits at it: its scooter is built here (SeatHostBots)
        if (player.IsBot && player.IsOwner)
        {
            botsToSeat.Add(player);
            return;
        }

        // Host: a machine's first seat in this session is an arrival, which puts off the nudge to vote (AutoStartClock)
        if (session.Network != null && session.Network.IsServer)
            autoStartClock.Seated(session.MachineOf(player.OwnerClientId), session.Network.ServerTime.Time);

        if (player.IsOwner)
        {
            // A seat for one of this machine's players: it answers an ask (the machine's first seat answers none). One
            // nobody here will sit in any more goes back
            localPlayers.Add(player);
            asker.Answered();

            // One player per machine: the others here leave before the menu player is seated
            if (OnlineRules.OnePlayerPerMachine && PlayerInstantiate.Instance != null)
                PlayerInstantiate.Instance.DropExtraLocalPlayers();
            if (PlayerInstantiate.Instance != null && !PlayerInstantiate.Instance.GiveSeat(player.Seat))
                session.FreeSeat(player.Seat);
        }
        else
            waiting.Add(player);
    }

    void OnPlayerDespawned(OnlinePlayer player)
    {
        // A machine that leaves during a load isn't waited for: once none of its players remain
        if (MachineGone(OwnersInSession(), player.OwnerClientId))
            sceneFlow.MachineLeft(player.OwnerClientId);

        // One of this machine's players lost their seat: their vote goes with it
        if (localPlayers.Remove(player) && PlayerInstantiate.Instance != null)
        {
            PlayerSlot slot = player.Seat >= 0 && player.Seat < Constants.MAX_PLAYERS ? PlayerInstantiate.Instance.Roster[player.Seat] : null;
            if (slot != null && slot.IsLocal)
                ClearVote(slot);
            PlayerInstantiate.Instance.LoseSeat(player.Seat);
        }
        waiting.Remove(player);
        botsToSeat.Remove(player);
        if (seatedBots.Remove(player) && PlayerInstantiate.Instance != null)
            PlayerInstantiate.Instance.RemoveRemotePlayer(player.Seat);

        RemotePlayer remote;
        if (remotes.TryGetValue(player, out remote))
        {
            remotes.Remove(player);
            if (PlayerInstantiate.Instance != null)
                PlayerInstantiate.Instance.RemoveRemotePlayer(remote.Seat);
            RecheckTutorial();
        }
    }

    IEnumerable<ulong> OwnersInSession()
    {
        foreach (OnlinePlayer player in session.Players)
            yield return player.OwnerClientId;
    }

    // The host refused a seat for one of this machine's players (the match is full, or started): one waiting player is
    // turned away, and hears why
    void OnSeatRefused(string reason)
    {
        asker.Answered();
        if (PlayerInstantiate.Instance != null)
            PlayerInstantiate.Instance.TurnAwayUnseated(reason, 1);
    }

    // A player here gave their seat back (B in player select): the host frees it on every machine
    void OnSeatGivenUp(int seat)
    {
        session.FreeSeat(seat);
    }

    // Hears the player manager's seats given back (a scene's own copy can come and go)
    void HookPlayers(PlayerInstantiate players)
    {
        if (hooked == players)
            return;

        if (hooked != null)
            hooked.SeatGivenUp -= OnSeatGivenUp;
        hooked = players;
        if (hooked != null)
            hooked.SeatGivenUp += OnSeatGivenUp;
    }

    // Asks the host for a seat for each of this machine's players without one (in the menus, once the match exists)
    void AskForSeats(PlayerInstantiate players)
    {
        if (session.Match == null || !players.IsOnline || !session.IsRunning)
            return;

        // One player per machine: the seat the session gave this machine is its only one
        if (!OnlineRules.OnePlayerPerMachine)
        {
            for (int ask = asker.ToAsk(players.UnseatedLocalCount, Time.realtimeSinceStartup); ask > 0; ask--)
                session.AskSeat();
        }

        // Every couple of seconds, a seat given back that the host still holds goes back again
        if (Time.realtimeSinceStartup < nextGiveBackCheck)
            return;
        nextGiveBackCheck = Time.realtimeSinceStartup + GIVE_BACK_CHECK;
        ownedSeats.Clear();
        foreach (OnlinePlayer player in localPlayers)
        {
            if (player != null)
                ownedSeats.Add(player.Seat);
        }
        foreach (int seat in SeatsToGiveBack(ownedSeats, new HashSet<int>(players.OnlineSeats)))
            session.FreeSeat(seat);
    }

    const float GIVE_BACK_CHECK = 2f;
    float nextGiveBackCheck;
    readonly List<int> ownedSeats = new List<int>();

    // A player left (or this machine went offline): everyone left may have finished the tutorial
    static void RecheckTutorial()
    {
        if (TutorialManager.Instance != null)
            TutorialManager.Instance.RecheckAlumni();
    }

    void OnMatchSpawned(OnlineMatch match)
    {
        // The scene flow follows the host's loads (client) or the clients' reports (host)
        sceneFlow.Link(match, SessionMachines, session.Network.LocalClientId, LeaveSession);

        if (match.IsServer)
        {
            // Players who join later start from where the host is
            if (GameManager.Instance != null)
                match.SendState(GameManager.Instance.MainState);
            return;
        }

        match.StateReceived += FollowHost;
        match.OrderReceived += FollowHostOrder;
        match.HitReceived += FollowHostHit;
        match.RespawnReceived += FollowHostRespawn;
        match.ReturnRequested += DropAbandonedMatch;
        if (match.State != GameState.Default)
            FollowHost(match.State);
    }

    // Host: the machines in the session now, the host included
    IEnumerable<ulong> SessionMachines()
    {
        return session.Network.ConnectedClientsIds;
    }

    // Client: going back to the menu alone leaves the session
    void LeaveSession()
    {
        session.Leave();
    }

    // Host: each state the game switches to goes to the clients. Once the menus are up after a session that ended by
    // itself, the player hears why again
    void OnStateApplied(GameState state)
    {
        // Host, as the match starts: a seat granted that moment has a player who never readied. It goes now, before any
        // machine shows it in the match
        bool menus = LobbyRules.InTheMenus(state);
        if (wasInMenus && !menus && session.Match != null && session.Match.IsServer && PlayerInstantiate.Instance != null)
        {
            session.DropUnreadyExtras(PlayerInstantiate.Instance.IsReady);

            // The seats nobody took fill with CPU drivers, unless the match rules say not. A match from a public lobby (the
            // matchmaking queue) never does: a vote that starts it short-handed plays with just the people (BotFill.On)
            bool publicLobby = OrderManager.PublicLobby();
            HouseRules match = HouseRules.Current.ForMatch(publicLobby);
            bool botsOn = BotFill.On(session.FillsWithBots, match.Bots, publicLobby);
            session.AddBots(BotFill.Needed(session.PlayersIn, botsOn));

            // Every machine plays the host's mode and mutators (a client applies them as the match begins)
            session.Match.ShareRules(match);
        }
        else if (!wasInMenus && menus && session.Match != null && session.Match.IsServer)
            session.RemoveBots(); // back in the lobby: the seats are people's again

        // Every machine, as the match starts: this machine's players' votes to start are spent, so a rematch starts unvoted
        if (wasInMenus && !menus && PlayerInstantiate.Instance != null)
            ClearLocalVotes(PlayerInstantiate.Instance);
        wasInMenus = menus;

        // The match starts: a player here without a seat can't follow it (the host never counted them)
        if (!menus && PlayerInstantiate.Instance != null && PlayerInstantiate.Instance.IsOnline)
            PlayerInstantiate.Instance.TurnAwayUnseated(JoinRules.STARTED, Constants.MAX_PLAYERS);

        if (pendingNotice != null && LobbyRules.InTheMenus(state))
        {
            ControllerPrompts.Instance.ShowHint(pendingNotice, NOTICE_SECONDS);
            pendingNotice = null;
        }

        if (session.Match != null && session.Match.IsServer)
            session.Match.SendState(state);
    }

    // Host: the results' vote took a seat out of the rematch (its machine is on its way out)
    void NoteTakenOut(int seat)
    {
        takenOutSeats.Add(seat);
    }

    // Host: a rematch starts. A human who left or was taken out leaves empty seats, which CPU drivers fill as they did for
    // the first match (the bots already seated stay, so they never double up). Not in a public lobby (BotFill.On)
    void TopUpBotsForRematch()
    {
        HashSet<int> taken = new HashSet<int>(takenOutSeats);
        takenOutSeats.Clear();
        if (session != null && session.Match != null && session.Match.IsServer)
            StartCoroutine(TopUpBotsWhenSeatsLeave(taken));
    }

    // The seats taken out of the rematch come free as their machines leave (a moment): the bots wait for that, then fill up
    IEnumerator TopUpBotsWhenSeatsLeave(HashSet<int> taken)
    {
        float deadline = Time.realtimeSinceStartup + TAKE_OUT_WAIT;
        while (Time.realtimeSinceStartup < deadline && TakenOutStillSeated(taken))
            yield return null;

        if (session == null || session.Match == null || !session.Match.IsServer)
            yield break;

        bool publicLobby = OrderManager.PublicLobby();
        bool botsOn = BotFill.On(session.FillsWithBots, HouseRules.Current.ForMatch(publicLobby).Bots, publicLobby);
        session.AddBots(BotFill.Needed(session.PlayersIn, botsOn));
    }

    bool TakenOutStillSeated(HashSet<int> taken)
    {
        foreach (OnlinePlayer player in session.Players)
        {
            if (player.IsSpawned && !player.IsBot && taken.Contains(player.Seat))
                return true;
        }
        return false;
    }

    // Client: the host switched state. While this machine's new scene is still coming up, the state waits for it: its
    // objects (the spawns, the cutscene) must hear it. When the scene is up, what waited goes in order (HostQueue)
    void FollowHost(GameState hostState)
    {
        hostMessages.Add(() => ApplyHostState(hostState));
    }

    void ApplyHostState(GameState hostState)
    {
        if (hostState == GameState.Begin && session.Match != null)
            HouseRules.FollowHost(session.Match.Rules);
        if (GameManager.Instance != null)
            GameManager.Instance.ApplyGameState(ForClient(hostState));
    }

    // Client: the host changed an order. It shows here in the host's order with its states, so it waits with them for
    // this machine's new scene (the golden order comes with the golden round's)
    void FollowHostOrder(OrderChange change)
    {
        hostMessages.Add(() => orders.Show(change));
    }

    // Client: the host decided a steal or clash. This machine's player bounces in the host's order, after the steal's
    // order changes
    void FollowHostHit(PlayerHit hit)
    {
        hostMessages.Add(() => steals.Show(hit));
    }

    // Client: the host picked where a player rises. It goes in the host's order, after that player's orders drop
    void FollowHostRespawn(int seat, int point)
    {
        hostMessages.Add(() => respawns.Show(seat, point));
    }

    // Client: the host is taking everyone back to the menu. What still waits for this machine's scene (a slow machine's
    // match states, order changes…) belongs to the match being left: it would show the match starting on the way out.
    // What the host sends after this queues as usual
    void DropAbandonedMatch()
    {
        hostMessages.Clear();
    }

    bool IsChangingScene()
    {
        return sceneFlow.Changing;
    }

    // Match loads are timed in real time, which no pause or slow motion stretches
    static float RealTime()
    {
        return Time.realtimeSinceStartup;
    }

    // How long a match load took here: the log line to read on a slow PC (Player.log in a build)
    static void LogLoad(string report)
    {
        Debug.Log(report);
    }

    void Update()
    {
        sceneFlow.Tick(); // every frame of a load counts, so before anything here can return

        // In the lobby, the host's picks go out as they change, for everyone's card (ModeLobbyCard; only a change is sent)
        GameManager lobbyGame = GameManager.Instance;
        if (lobbyGame != null && LobbyRules.InTheMenus(lobbyGame.MainState) && session.Match != null && session.Match.IsServer)
            session.Match.ShareRules(HouseRules.Current.ForMatch(OrderManager.PublicLobby()));

        PlayerInstantiate players = PlayerInstantiate.Instance;
        HookPlayers(players);
        if (players == null)
            return;

        AskForSeats(players);
        // Before seating: the automatic start counts every seat first, so a seat that loses the vote never sits down
        // ready for a start that's no longer set (SeatWaitingPlayers)
        AutoStart(players);
        SeatWaitingPlayers(players);
        SeatHostBots(players);
        ShareLocalChoices(players);
        ShowRemoteChoices(players);
        ShareOrFollowClock();
    }

    // An open lobby (Fill) is a matchmaking queue: it starts by itself AUTO_START after it filled up or a vote to start
    // passed (AutoStartClock, MatchRules.QueueCounting). The host shares when (0 = it doesn't), whether the lobby is a
    // queue, and when a machine last joined it (the nudge to vote). Then every machine readies its own players as A does,
    // and FORCE_GRACE later the host makes every other machine's player ready, so Dispatch's all-ready start runs. A seat
    // taken after that sits down ready (SeatWaitingPlayers). Being made ready never touches a player's vote
    void AutoStart(PlayerInstantiate players)
    {
        OnlineMatch match = session.Match;
        if (match == null || !session.IsRunning)
            return;

        double now = session.Network.ServerTime.Time;
        bool inPlayerSelect = InPlayerSelect();

        if (match.IsServer)
        {
            // Leaving player select (the match starting) stops it
            bool filling = Filling();
            // A queue below two people has nothing to start (nobody else would be in the match): its start is dropped, as
            // when a vote is lost, so the next arrival or vote counts a fresh AUTO_START
            int seats = SeatsTaken;
            int votes = Votes;
            if (seats < BotFill.MIN_QUEUE_PEOPLE)
                seats = votes = 0;
            double at = autoStartClock.StartAt(inPlayerSelect && filling, seats, votes, now);
            match.SetAutoStart(at);
            match.SetQueue(filling, autoStartClock.LastArrivalAt);

            // Once per start: a countdown already running (everyone ready) is left alone, so a player backing out of it still can
            if (at != 0 && now >= at + MatchRules.FORCE_GRACE && graceFor != at)
            {
                graceFor = at;
                if (players.readyUpCountdown == null)
                {
                    forcedFor = at;
                    foreach (RemotePlayer remote in remotes.Values)
                    {
                        remote.Forced = true;
                        remote.Ready = true;
                        players.SetRemoteReady(remote.Seat, true);
                    }
                }
            }
        }

        // Whatever the host sends goes through AutoStartRemaining, which reads nonsense as no time left. Only a start this
        // machine saw counting down readies its players, so nonsense never does
        double shared = match.AutoStartAt;
        if (shared == 0)
            countingTo = readiedFor = graceFor = forcedFor = 0; // no start set: the next one is a fresh one for everything above
        if (MatchRules.AutoStartRemaining(shared, now) > 0)
        {
            countingTo = shared;
            return;
        }
        if (shared == 0 || countingTo != shared || readiedFor == shared || !inPlayerSelect)
            return;

        readiedFor = shared;
        foreach (PlayerSlot slot in players.Roster.LocalPlayers)
            slot.Input.GetComponent<PlayerUIHandler>().menuInteractions.ReadyAsA();
    }

    static bool InPlayerSelect()
    {
        return GameManager.Instance != null && GameManager.Instance.MainState == GameState.PlayerSelect;
    }

    // Host: whether its lobby is open to anyone (Fill in Online Play)
    bool Filling()
    {
        OnlinePlay play = OnlinePlay.Instance;
        return play != null && play.Session == session && play.Lobby != null && play.Lobby.Filling;
    }

    // Host: other machines' players were made ready for the automatic start that's still set. Their own not-ready, sent
    // before they heard of it, mustn't undo that
    bool ForcedReady()
    {
        OnlineMatch match = session.Match;
        return forcedFor != 0 && match != null && match.IsServer && match.AutoStartAt == forcedFor;
    }

    // Other machines' players take their seats here once they're free (this machine's player may be moving out of one).
    // Host: a seat taken once the automatic start has made the others ready (a 4th player, another seat asked for, or a
    // machine back in) joins that start, ready as it sits, and the countdown runs on. None of them can stop it
    void SeatWaitingPlayers(PlayerInstantiate players)
    {
        for (int i = waiting.Count - 1; i >= 0; i--)
        {
            OnlinePlayer player = waiting[i];
            int seat = player.Seat;
            if (seat < 0 || seat >= Constants.MAX_PLAYERS || players.Roster[seat] != null)
                continue;

            bool forced = ForcedReady();
            RemoteAvatar avatar = RemoteAvatar.Create(prefabs.RemoteAvatarPrefab, null);
            if (players.AddRemotePlayer(avatar.gameObject, seat, player.OwnerClientId, forced) == null)
            {
                Destroy(avatar.gameObject);
                continue;
            }

            OnlinePlayer owner = player; // their Steam ID may arrive after their scooter
            SteamIcon.Attach(avatar, () => owner != null ? owner.SteamId : 0, () => owner != null ? owner.Seat : -1);
            remotes[player] = new RemotePlayer { Avatar = avatar, Seat = seat, Forced = forced, Ready = forced };
            waiting.RemoveAt(i);
        }
    }

    // Host: each CPU driver gets a scooter here once its seat is free: a full scooter with a BotDriver at the wheel and no
    // view. Its colour and hat are ones nobody uses, and every machine sees it as it sees any other host-owned player
    void SeatHostBots(PlayerInstantiate players)
    {
        for (int i = botsToSeat.Count - 1; i >= 0; i--)
        {
            OnlinePlayer player = botsToSeat[i];
            if (player == null)
            {
                botsToSeat.RemoveAt(i);
                continue;
            }

            int seat = player.Seat;
            if (seat < 0 || seat >= Constants.MAX_PLAYERS || players.Roster[seat] != null)
                continue;

            // Built switched off, so nothing starts before its seat is set (AddBotPlayer switches it on)
            GameObject holder = new GameObject("CPU (being built)");
            holder.SetActive(false);
            GameObject avatar = Instantiate(prefabs.RemoteAvatarPrefab, holder.transform);
            PlayerSlot slot = players.AddBotPlayer(avatar, seat, player.OwnerClientId);
            Destroy(holder);
            if (slot == null)
            {
                Destroy(avatar);
                continue;
            }

            // The horn gauge stays off for an online CPU driver
            foreach (PhaseIndicator horns in avatar.GetComponentsInChildren<PhaseIndicator>(true))
                horns.enabled = false;
            // Nothing drives its boost ring then (the horns do): an online CPU driver has none
            foreach (BoostRing ring in avatar.GetComponentsInChildren<BoostRing>(true))
                ring.Hide();
            BallDriving driving = avatar.GetComponentInChildren<BallDriving>(true);
            BotDriver bot = driving.gameObject.AddComponent<BotDriver>();
            bot.OnlyInRound = true;
            // Dealt by the host as the session's first CPU driver sits down; the others only hear its name
            if (dealtBots == null || seatedBots.Count == 0)
                dealtBots = BotPersonality.NewDeal();
            bot.Kind = BotPersonality.ForRank(BotPersonality.RankOf(seat, BotSeats()), dealtBots);
            bot.Drive(driving);

            DressBot(player, avatar, bot.Kind);
            seatedBots.Add(player);
            botsToSeat.RemoveAt(i);
        }
    }

    BotKind[] dealtBots; // host: the session's CPU drivers' personalities by rank (BotPersonality.Deal)

    // Every CPU driver's seat, seated or waiting (bots take seats in the order they're added)
    IEnumerable<int> BotSeats()
    {
        foreach (OnlinePlayer bot in botsToSeat)
            if (bot != null)
                yield return bot.Seat;
        foreach (OnlinePlayer bot in seatedBots)
            if (bot != null)
                yield return bot.Seat;
    }

    // A CPU driver's colour and hat, from those no one in the session wears, and a name that fits its personality and
    // no one else has, shared like any player's
    void DressBot(OnlinePlayer bot, GameObject avatar, BotKind kind)
    {
        int colour = Unused(choices.Colours.Count, bot, p => p.Colour);
        int hat = Unused(choices.Hats.Count, bot, p => p.Hat);
        bot.Share(colour, hat, true);
        HashSet<string> taken = new HashSet<string>();
        foreach (OnlinePlayer player in session.Players)
        {
            if (player != bot)
                taken.Add(player.Name);
        }
        bot.ShareName(BotNames.Pick(kind, taken, Random.Range(0, int.MaxValue)));

        PlayerColorInformationSO colourLook = Pick(choices.Colours, colour);
        if (colourLook != null)
            ScooterLook.ShowColour(avatar, colourLook);
        PlayerHatInformationSO hatLook = Pick(choices.Hats, hat);
        if (hatLook != null)
            ScooterLook.ShowHat(avatar, hatLook);
    }

    // The first index of a list that no other player in the session has (the first one if all are used)
    int Unused(int count, OnlinePlayer except, System.Func<OnlinePlayer, int> pick)
    {
        for (int index = 0; index < count; index++)
        {
            bool used = false;
            foreach (OnlinePlayer player in session.Players)
            {
                if (player != except && pick(player) == index)
                    used = true;
            }
            if (!used)
                return index;
        }
        return 0;
    }

    // This machine's players' votes to start are taken back (ShareLocalChoices sends that on)
    static void ClearLocalVotes(PlayerInstantiate players)
    {
        foreach (PlayerSlot slot in players.Roster.LocalPlayers)
            ClearVote(slot);
    }

    // It also runs as the session ends, when a player's input may already be gone
    static void ClearVote(PlayerSlot local)
    {
        if (local == null || local.Input == null)
            return;
        PlayerUIHandler handler = local.Input.GetComponent<PlayerUIHandler>();
        if (handler != null && handler.menuInteractions != null)
            handler.menuInteractions.ClearVote();
    }

    // Whether this machine's Find is searching for a match
    static bool SearchingHere()
    {
        OnlinePlay play = OnlinePlay.Instance;
        return play != null && play.Match != null && play.Match.Searching;
    }

    // This machine's players' colour, hat, readiness, vote and name go to every machine. A vote belongs to the queue: once
    // the lobby isn't one (looking stopped, a search cancelled, Fill off) and nothing is searching, it's taken back here,
    // on every machine, so it neither lingers on a friends-only ticket nor counts the moment the lobby opens again
    void ShareLocalChoices(PlayerInstantiate players)
    {
        bool votesHold = InQueue || SearchingHere();

        // Asked of Steam once per session, not every frame
        if (myName == null)
        {
            myName = PlayerNames.Clean(SteamNames.Mine());
            myId = SteamNames.MyId();
        }

        foreach (OnlinePlayer localPlayer in localPlayers)
        {
            if (localPlayer == null || localPlayer.Seat < 0 || localPlayer.Seat >= Constants.MAX_PLAYERS)
                continue;

            PlayerSlot slot = players.Roster[localPlayer.Seat];
            if (slot == null || !slot.IsLocal)
                continue;

            PlayerUIHandler handler = slot.Input.GetComponent<PlayerUIHandler>();
            if (!votesHold && handler.menuInteractions != null && handler.menuInteractions.Voted)
                handler.menuInteractions.ClearVote();
            CustomizationSelector picked = handler.customizationSelector;
            localPlayer.Share(picked.ColourIndex, picked.HatIndex, players.IsReady(slot.Index));
            localPlayer.ShareCustomizing(handler.menuInteractions != null && handler.menuInteractions.DispatchCustomizing);
            localPlayer.ShareVote(handler.menuInteractions != null && handler.menuInteractions.Voted);
            localPlayer.ShareName(myName);
            localPlayer.ShareSteamId(myId);
        }
    }

    // Other machines' players' colour, hat and readiness show here as they change
    void ShowRemoteChoices(PlayerInstantiate players)
    {
        foreach (KeyValuePair<OnlinePlayer, RemotePlayer> pair in remotes)
        {
            OnlinePlayer player = pair.Key;
            RemotePlayer shown = pair.Value;

            // Their colour and hat show as they scroll; their ghost shows the new look off once, as their customize pop-up
            // closes with DONE, if it changed while it was open (PlayerEmotes, cosmetic)
            if (player.Colour != shown.Colour)
            {
                shown.Colour = player.Colour;
                PlayerColorInformationSO colour = Pick(choices.Colours, player.Colour);
                if (colour != null)
                    shown.Avatar.ShowColour(colour);
            }

            if (player.Hat != shown.Hat)
            {
                shown.Hat = player.Hat;
                PlayerHatInformationSO hat = Pick(choices.Hats, player.Hat);
                if (hat != null)
                    shown.Avatar.ShowHat(hat);
            }
            if (shown.Restyle.Closed(player.Customizing, player.Colour, player.Hat, player.Ready))
            {
                PlayerEmotes emotes = PlayerEmotes.Of(shown.Avatar != null ? shown.Avatar.gameObject : null);
                if (emotes != null)
                    emotes.Restyled();
            }

            // A player made ready for the automatic start stays ready while it's set, whatever their machine sent before it
            // heard. Once it isn't (the vote lost, Fill off), their own readiness counts again. From the match
            // starting until player select, readiness stays as it was
            if (shown.Forced && !ForcedReady() && InPlayerSelect())
                shown.Forced = false;
            bool ready = shown.Forced || player.Ready;
            if (ready != shown.Ready)
            {
                shown.Ready = ready;
                players.SetRemoteReady(shown.Seat, ready);
            }
        }
    }

    // The match clock: the host shares it as an end time in server time while its waves run; a client shows it
    void ShareOrFollowClock()
    {
        OnlineMatch match = session.Match;
        OrderManager orders = OrderManager.Instance;
        if (match == null || !session.IsRunning)
            return;

        // No waves (in the menu, after a match): the host shares a stopped clock, so a client never follows an old one
        if (orders == null)
        {
            if (match.IsServer && (match.ClockStarted || match.FinalOrder))
                match.ShareClock(0, false, false);
            return;
        }

        double now = session.Network.ServerTime.Time;
        if (match.IsServer)
        {
            bool moved = orders.GameStarted && MatchClock.NeedsRepublish(match.ClockEnd, now, orders.GameTimer);
            if (moved || match.ClockStarted != orders.GameStarted || match.FinalOrder != orders.FinalOrderActive)
                match.ShareClock(MatchClock.EndTime(now, orders.GameTimer), orders.GameStarted, orders.FinalOrderActive);
        }
        else
            orders.FollowHostClock(MatchClock.Remaining(match.ClockEnd, now), match.ClockStarted, match.FinalOrder);
    }
}
