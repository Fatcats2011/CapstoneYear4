using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The host's match, on every machine:
/// - The host's game state. The host sends each state it switches to, in order, and keeps the latest for players who
///   join later. States go one by one because the game sometimes switches twice in a frame (the opening cutscene hands
///   over to the main loop at once), and a shared value would only send the second.
/// - The scene flow's messages (IMatchLink). The host asks every client to load a match scene, show it, or go back to
///   the menu, and each client says when it has a scene loaded (OnlineSceneFlow).
/// - The host's match clock (MatchClock).
/// - When the host's open lobby starts by itself (MatchRules.AutoStartRemaining), whether it's a queue, and when a
///   machine last joined it (the nudge to vote).
/// - The host's order changes, clients' drop requests and the golden order's value (OnlineOrders).
/// - Clients' tutorial reports and cutout requests (OnlineTutorial).
/// - Steals, clashes and respawn points: clients' requests and the host's answers (OnlineSteals, OnlineRespawns).
/// - One-shots: players' (clients report theirs, and the host sends every one to every client) and the host's clock's
///   (OnlineCues).
/// - Achievements: the host sends each one another player earned to every client (OnlineAchievements).
/// </summary>
public class OnlineMatch : NetworkBehaviour, IMatchLink
{
    readonly NetworkVariable<GameState> state = new NetworkVariable<GameState>(GameState.Default);
    readonly NetworkVariable<double> clockEnd = new NetworkVariable<double>(0);
    readonly NetworkVariable<bool> clockStarted = new NetworkVariable<bool>(false);
    readonly NetworkVariable<bool> finalOrder = new NetworkVariable<bool>(false);
    readonly NetworkVariable<double> autoStartAt = new NetworkVariable<double>(0);
    readonly NetworkVariable<bool> queue = new NetworkVariable<bool>(false);
    readonly NetworkVariable<double> lastArrivalAt = new NetworkVariable<double>(double.NaN);
    readonly NetworkVariable<int> goldenValue = new NetworkVariable<int>((int)Constants.OrderValue.Golden);
    readonly NetworkVariable<int> rules = new NetworkVariable<int>(HouseRules.Normal.Pack());
    // A timed mode's state (ModeSnapshot); clients show it when the version moves on (OnlineModes)
    readonly NetworkVariable<int> modeSeats = new NetworkVariable<int>(0);
    readonly NetworkVariable<Vector3> modeCrownSpot = new NetworkVariable<Vector3>(Vector3.zero);
    readonly NetworkVariable<Vector2> modeFuse = new NetworkVariable<Vector2>(Vector2.zero);
    readonly NetworkVariable<int> modeVersion = new NetworkVariable<int>(0);

    OnlineSession session;

    /// <summary>The host's latest state (Default until it sends one, or if it sent one the game doesn't have)</summary>
    public GameState State { get { return NetChecks.Defined(state.Value) ? state.Value : GameState.Default; } }

    /// <summary>When the host's match clock runs out, in Netcode's server time (MatchClock)</summary>
    public double ClockEnd { get { return clockEnd.Value; } }

    /// <summary>
    /// When the host's open lobby starts by itself, in Netcode's server time (0 = it doesn't). Another machine's host could
    /// send anything: read it only through MatchRules.AutoStartRemaining
    /// </summary>
    public double AutoStartAt { get { return autoStartAt.Value; } }

    /// <summary>Whether the host's lobby is open to anyone: a matchmaking queue, where players vote to start</summary>
    public bool Queue { get { return queue.Value; } }

    /// <summary>
    /// When a machine last sat down for the first time on the host, or its queue opened, in Netcode's server time (NaN =
    /// nobody yet), for the nudge to vote (MatchRules.ShowNudge)
    /// </summary>
    public double LastArrivalAt { get { return lastArrivalAt.Value; } }

    /// <summary>Whether the host's waves have started</summary>
    public bool ClockStarted { get { return clockStarted.Value; } }

    /// <summary>Whether the host is in the golden round</summary>
    public bool FinalOrder { get { return finalOrder.Value; } }

    /// <summary>What the golden order is worth on the host: it grows while the golden round goes on</summary>
    public int GoldenValue { get { return goldenValue.Value; } }

    /// <summary>The match rules the host plays by, packed (HouseRules.Pack): the mode and the mutators every machine applies</summary>
    public int Rules { get { return rules.Value; } }

    /// <summary>Clients: each change the host made to an order, in order with its states</summary>
    public event Action<OrderChange> OrderReceived;

    /// <summary>Host: a client asks it to drop what its player holds (the client's id, the player's seat, spot1, spot2, spinOut)</summary>
    public event Action<ulong, int, Vector3, Vector3, bool> DropAsked;

    /// <summary>Host: a client's player finished the tutorial (the client's id, the player's seat)</summary>
    public event Action<ulong, int> MachineLearnt;

    /// <summary>Host: a client's player voted on the rematch (the client's id, the player's seat, Rematch or taken back)</summary>
    public event Action<ulong, int, bool> VoteReceived;

    /// <summary>Clients: the host's rematch board</summary>
    public event Action<RematchBoard> BoardReceived;

    /// <summary>Host: a client's player voted to skip the cutscene (the client's id, the player's seat)</summary>
    public event Action<ulong, int> SkipVoteReceived;

    /// <summary>Clients: the host's cutscene skip board</summary>
    public event Action<SkipBoard> SkipBoardReceived;

    /// <summary>Clients: the host's end-of-match awards</summary>
    public event Action<AwardBoard> AwardsReceived;

    /// <summary>Clients: the host's highlight reel list</summary>
    public event Action<ReelList> ReelReceived;

    /// <summary>Clients: the host's round trips (every PingRules.EVERY seconds)</summary>
    public event Action<PingBoard> PingsReceived;

    /// <summary>Host: a client's player boosted into a cutout (the client's id, the seat of the cutout's lane)</summary>
    public event Action<ulong, int> CutoutAsked;

    /// <summary>Host: a client's player, boosting, hit another (the client's id, the attacker's seat, the victim's seat)</summary>
    public event Action<ulong, int, int> StealAsked;

    /// <summary>Clients: a steal or clash the host decided</summary>
    public event Action<PlayerHit> HitReceived;

    /// <summary>Host: a client says its player (the bumper's seat) bumped another (the victim's seat) at a speed</summary>
    public event Action<ulong, int, int, float> BumpAsked;

    /// <summary>Client: the host passed on a bump (each machine pushes only its own player)</summary>
    public event Action<PlayerBump> BumpReceived;

    /// <summary>Host, Hot Potato: a client says its player (the first seat) touched another (the second seat), boosting or not</summary>
    public event Action<ulong, int, int> PotatoTouchAsked;

    /// <summary>Host: a machine asks for another seat (another of its players joined player select)</summary>
    public event Action<ulong> SeatAsked;

    /// <summary>Host: a machine gives a seat back (one of its players left player select)</summary>
    public event Action<ulong, int> SeatFreed;

    /// <summary>Client: the host refused this machine's ask for a seat, with why (JoinRules.FULL or STARTED)</summary>
    public event Action<string> SeatRefused;

    /// <summary>Host: a client's player fell in the water (the client's id, their seat, where they were last on the ground)</summary>
    public event Action<ulong, int, Vector3> RespawnAsked;

    /// <summary>Clients: where the host says a player rises (their seat, the respawn point's index)</summary>
    public event Action<int, int> RespawnReceived;

    /// <summary>Host: a client's player made a one-shot (the client's id, the player's seat, the cue)</summary>
    public event Action<ulong, int, ScooterCue> CueReported;

    /// <summary>Clients: a player's one-shot, from the host (their seat, the cue)</summary>
    public event Action<int, ScooterCue> CueReceived;

    /// <summary>Clients: the host's match clock rang</summary>
    public event Action<ClockCue> ClockRang;

    /// <summary>Clients: the player in a seat earned an achievement, as the host decided (their seat, the achievement)</summary>
    public event Action<int, Achievement> AchievementReceived;

    /// <summary>Clients: each state the host switches to, in order</summary>
    public event Action<GameState> StateReceived;

    /// <summary>Clients: the host wants a match scene loaded, held behind the loading screen</summary>
    public event Action<MatchScene> LoadRequested;

    /// <summary>Clients: every machine has the scene loaded: show it</summary>
    public event Action<MatchScene> ShowRequested;

    /// <summary>Clients: the host is taking everyone back to the menu</summary>
    public event Action ReturnRequested;

    /// <summary>Clients: the host starts a rematch (the match's load follows)</summary>
    public event Action RematchRequested;

    /// <summary>Host: a client has a scene loaded (its Netcode client id)</summary>
    public event Action<ulong, MatchScene> MachineLoaded;

    /// <summary>Why a machine that floods the host with requests is disconnected</summary>
    public static string KICK_REASON => Loc.Get("online.kicked");

    RateGate gate; // host: how many requests each machine may send
    readonly HashSet<ulong> kicked = new HashSet<ulong>(); // host: disconnected for flooding

    public override void OnNetworkSpawn()
    {
        session = NetworkManager.GetComponent<OnlineSession>();
        DontDestroyOnLoad(gameObject);

        if (IsServer)
        {
            gate = new RateGate(RealTime);
            NetworkManager.OnClientDisconnectCallback += ForgetSender;
        }

        if (session != null)
            session.SetMatch(this);
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager != null)
            NetworkManager.OnClientDisconnectCallback -= ForgetSender;

        if (session != null)
            session.ClearMatch(this);
    }

    static double RealTime()
    {
        return Time.realtimeSinceStartupAsDouble;
    }

    // A kicked machine stays kicked: Netcode raises the disconnect at once, while its requests already received this
    // frame are still being handled, and it never reuses a client id
    void ForgetSender(ulong clientId)
    {
        gate?.Forget(clientId);
    }

    // Host: whether a client's request is let through (RateGate). A machine that keeps flooding is disconnected
    bool Allowed(ulong sender, RpcKind kind)
    {
        if (gate == null || sender == NetworkManager.ServerClientId)
            return true;

        // A machine being disconnected gets nothing more: its requests already on the way are dropped
        if (kicked.Contains(sender))
            return false;

        if (gate.Allow(sender, kind, session != null ? session.SeatsHeldBy(sender) : 1))
            return true;

        if (gate.ShouldKick(sender) && session != null)
        {
            kicked.Add(sender);
            session.Kick(sender, HostNotice.Encode("online.kicked")); // read in their own language
        }
        return false;
    }

    /// <summary>
    /// Host: tells every client the host switched to a state. Does nothing on a client
    /// </summary>
    public void SendState(GameState newState)
    {
        if (!IsServer)
            return;

        state.Value = newState;
        StateClientRpc(newState);
    }

    /// <summary>
    /// Host: shares its match clock (only what changed goes out). Does nothing on a client
    /// </summary>
    public void ShareClock(double end, bool started, bool final)
    {
        if (!IsServer)
            return;

        if (clockEnd.Value != end)
            clockEnd.Value = end;
        if (clockStarted.Value != started)
            clockStarted.Value = started;
        if (finalOrder.Value != final)
            finalOrder.Value = final;
    }

    /// <summary>
    /// Host: shares when its open lobby starts by itself (0 = it doesn't; only a change goes out). Does nothing on a client
    /// </summary>
    internal void SetAutoStart(double at)
    {
        if (IsServer && !autoStartAt.Value.Equals(at))
            autoStartAt.Value = at;
    }

    /// <summary>
    /// Host: shares whether its lobby is a queue (open to anyone) and when a machine last sat down for the first time
    /// (only a change goes out). Does nothing on a client
    /// </summary>
    internal void SetQueue(bool on, double lastArrival)
    {
        if (!IsServer)
            return;

        if (queue.Value != on)
            queue.Value = on;
        if (!lastArrivalAt.Value.Equals(lastArrival))
            lastArrivalAt.Value = lastArrival;
    }

    /// <summary>Host: asks every client to load a match scene. Does nothing on a client</summary>
    public void RequestLoad(MatchScene scene)
    {
        if (IsServer)
            LoadClientRpc(scene);
    }

    /// <summary>Host: asks every client to show the scene it loaded. Does nothing on a client</summary>
    public void RequestShow(MatchScene scene)
    {
        if (IsServer)
            ShowClientRpc(scene);
    }

    /// <summary>Host: takes every client back to the menu. Does nothing on a client</summary>
    public void RequestReturn()
    {
        if (IsServer)
            ReturnClientRpc();
    }

    /// <summary>Client: its player in a seat voted Rematch (true) or took it back (false). Does nothing on the host</summary>
    public void SendVote(int seat, bool rematch)
    {
        if (!IsServer)
            VoteServerRpc(seat, rematch);
    }

    /// <summary>Client: its player in a seat voted to skip the cutscene. Does nothing on the host</summary>
    public void SendSkipVote(int seat)
    {
        if (!IsServer)
            SkipServerRpc(seat);
    }

    /// <summary>Host: shows every client the cutscene skip vote. Does nothing on a client</summary>
    public void ShareSkipBoard(SkipBoard board)
    {
        if (IsServer)
            SkipBoardClientRpc(board);
    }

    /// <summary>Host: shows every client the end-of-match awards. Does nothing on a client</summary>
    public void ShareAwards(AwardBoard board)
    {
        if (IsServer)
            AwardsClientRpc(board);
    }

    /// <summary>Host: shows every client the highlight reel to play. Does nothing on a client</summary>
    public void ShareReel(ReelList list)
    {
        if (IsServer)
            ReelClientRpc(list);
    }

    /// <summary>Host: shows every client each machine's round trip. Does nothing on a client</summary>
    public void SharePings(PingBoard board)
    {
        if (IsServer)
            PingsClientRpc(board);
    }

    /// <summary>Host: shows every client the rematch vote. Does nothing on a client</summary>
    public void ShareBoard(RematchBoard board)
    {
        if (IsServer)
            BoardClientRpc(board);
    }

    /// <summary>Host: tells every client a rematch starts, before the match's load. Does nothing on a client</summary>
    public void RequestRematch()
    {
        if (IsServer)
            RematchClientRpc();
    }

    /// <summary>Client: tells the host it has a scene loaded. Does nothing on the host, which counts itself</summary>
    public void ReportLoaded(MatchScene scene)
    {
        if (!IsServer)
            LoadedServerRpc(scene);
    }

    /// <summary>Host: tells every client about a change it made to an order. Does nothing on a client</summary>
    public void SendOrder(OrderChange change)
    {
        if (IsServer)
            OrderClientRpc(change);
    }

    /// <summary>
    /// Client: asks the host to drop what its player in a seat holds, onto these spots. Does nothing on the host, which
    /// drops its own at once
    /// </summary>
    public void AskDrop(int seat, Vector3 spot1, Vector3 spot2, bool spinOut)
    {
        if (!IsServer)
            DropServerRpc(seat, spot1, spot2, spinOut);
    }

    /// <summary>Client: tells the host its player in a seat finished the tutorial. Does nothing on the host, which counts its own</summary>
    public void ReportLearnt(int seat)
    {
        if (!IsServer)
            LearntServerRpc(seat);
    }

    /// <summary>
    /// Client: asks the host for the order of the cutout its player boosted into (the seat of the cutout's lane). Does
    /// nothing on the host, whose player steals at once
    /// </summary>
    public void AskCutout(int seat)
    {
        if (!IsServer)
            CutoutServerRpc(seat);
    }

    /// <summary>
    /// Client: asks the host about its player (the attacker's seat) boosting into another (the victim's seat). Does
    /// nothing on the host, which judges its own player's at once
    /// </summary>
    public void AskSteal(int attacker, int victim)
    {
        if (!IsServer)
            StealServerRpc(attacker, victim);
    }

    /// <summary>
    /// Client: tells the host its player (the bumper's seat) bumped another machine's player (the victim's seat) at a
    /// speed. Does nothing on the host, which judges its own player's bumps at once
    /// </summary>
    public void AskBump(int bumper, int victim, float speed)
    {
        if (!IsServer)
            BumpServerRpc(bumper, victim, speed);
    }

    /// <summary>
    /// Client, Hot Potato: tells the host its player (the first seat) touched another player (the second seat). The
    /// host's snapshot shows any pass (OnlineModes). Does nothing on the host, which judges its own players' at once
    /// </summary>
    public void AskPotatoTouch(int seat, int other)
    {
        if (!IsServer)
            PotatoTouchServerRpc(seat, other);
    }

    /// <summary>Client: asks the host for a seat for another player on this machine. Does nothing on the host</summary>
    public void AskSeat()
    {
        if (!IsServer)
            SeatServerRpc();
    }

    /// <summary>Client: gives one of this machine's seats back. Does nothing on the host</summary>
    public void FreeSeat(int seat)
    {
        if (!IsServer)
            FreeSeatServerRpc(seat);
    }

    /// <summary>Host: tells one machine its ask for a seat was refused: the match is full, or it started</summary>
    public void RefuseSeat(ulong machine, bool full)
    {
        if (IsServer)
            SeatRefusedClientRpc(full, new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { machine } } });
    }

    /// <summary>Host: tells every client about a bump it let through. Does nothing on a client</summary>
    public void SendBump(PlayerBump bump)
    {
        if (IsServer)
            BumpClientRpc(bump);
    }

    /// <summary>Host: tells every client about a steal or clash it decided. Does nothing on a client</summary>
    public void SendHit(PlayerHit hit)
    {
        if (IsServer)
            HitClientRpc(hit);
    }

    /// <summary>
    /// Client: asks the host where its player in a seat rises (they fell in the water, last on the ground there). Does
    /// nothing on the host, which picks its own player's point at once
    /// </summary>
    public void AskRespawn(int seat, Vector3 lastGrounded)
    {
        if (!IsServer)
            RespawnServerRpc(seat, lastGrounded);
    }

    /// <summary>Host: tells every client where the player in a seat rises (a respawn point's index). Does nothing on a client</summary>
    public void SendRespawn(int seat, int point)
    {
        if (IsServer)
            RespawnClientRpc(seat, point);
    }

    /// <summary>
    /// Client: tells the host its player in a seat made a one-shot. Does nothing on the host, which sends its own player's
    /// at once
    /// </summary>
    public void ReportCue(int seat, ScooterCue cue)
    {
        if (!IsServer)
            CueServerRpc(seat, cue);
    }

    /// <summary>Host: tells every client the player in a seat made a one-shot. Does nothing on a client</summary>
    public void SendCue(int seat, ScooterCue cue)
    {
        if (IsServer)
            CueClientRpc(seat, cue);
    }

    /// <summary>Host: tells every client its match clock rang. Does nothing on a client</summary>
    public void RingClock(ClockCue cue)
    {
        if (IsServer)
            ClockClientRpc(cue);
    }

    /// <summary>Host: tells every client the player in a seat earned an achievement. Does nothing on a client</summary>
    public void SendAchievement(int seat, Achievement achievement)
    {
        if (IsServer)
            AchievementClientRpc(seat, achievement);
    }

    /// <summary>Host: shares what the golden order is worth (only a change goes out). Does nothing on a client</summary>
    public void ShareGoldenValue(int value)
    {
        if (IsServer && goldenValue.Value != value)
            goldenValue.Value = value;
    }

    /// <summary>How many times the host has shared a timed mode's state: a client shows ModeShared when this moves on</summary>
    public int ModeVersion { get { return modeVersion.Value; } }

    /// <summary>The host's timed-mode state, checked (ModeSnapshot.Unpack: another machine could send anything)</summary>
    public ModeSnapshot ModeShared { get { return ModeSnapshot.Unpack(modeSeats.Value, modeCrownSpot.Value, modeFuse.Value.x, modeFuse.Value.y); } }

    /// <summary>Host: shares a timed mode's state (who holds what, who's caught or out, the fuse). Does nothing on a client</summary>
    public void ShareMode(ModeSnapshot snapshot)
    {
        if (!IsServer)
            return;
        modeSeats.Value = snapshot.PackSeats();
        modeCrownSpot.Value = snapshot.CrownSpot;
        modeFuse.Value = new Vector2(snapshot.FuseLeft, snapshot.FuseLength);
        modeVersion.Value++;
    }

    /// <summary>Host: shares the match rules (only a change goes out). Does nothing on a client</summary>
    public void ShareRules(HouseRules match)
    {
        int packed = match.Pack();
        if (IsServer && rules.Value != packed)
            rules.Value = packed;
    }

    // The host is a client too: it skips its own messages below, as it acted on them already

    [ClientRpc]
    void StateClientRpc(GameState newState)
    {
        // Clients check what the host sends before the game sees it (NetChecks): another machine could send anything
        if (IsServer || !NetChecks.Defined(newState))
            return;

        StateReceived?.Invoke(newState);
    }

    [ClientRpc]
    void LoadClientRpc(MatchScene scene)
    {
        if (!IsServer && NetChecks.Defined(scene))
            LoadRequested?.Invoke(scene);
    }

    [ClientRpc]
    void ShowClientRpc(MatchScene scene)
    {
        if (!IsServer && NetChecks.Defined(scene))
            ShowRequested?.Invoke(scene);
    }

    [ClientRpc]
    void ReturnClientRpc()
    {
        if (!IsServer)
            ReturnRequested?.Invoke();
    }

    [ClientRpc]
    void RematchClientRpc()
    {
        if (!IsServer)
            RematchRequested?.Invoke();
    }

    [ClientRpc]
    void OrderClientRpc(OrderChange change)
    {
        if (!IsServer && NetChecks.Sane(change))
            OrderReceived?.Invoke(change);
    }

    [ClientRpc]
    void HitClientRpc(PlayerHit hit)
    {
        if (!IsServer && NetChecks.Defined(hit.Kind))
            HitReceived?.Invoke(hit);
    }

    [ClientRpc]
    void SeatRefusedClientRpc(bool full, ClientRpcParams rpc = default)
    {
        // Only two fixed texts: nothing from another machine is shown
        if (!IsServer)
            SeatRefused?.Invoke(full ? JoinRules.FULL : JoinRules.STARTED);
    }

    [ClientRpc]
    void BumpClientRpc(PlayerBump bump)
    {
        // Another machine's host could send any numbers: a push that isn't one, or a seat that isn't one, is ignored
        if (!IsServer && NetChecks.Finite(bump.Push) && bump.Push >= 0f && bump.Bumper >= 0 && bump.Bumper < Constants.MAX_PLAYERS
            && bump.Victim >= 0 && bump.Victim < Constants.MAX_PLAYERS)
            BumpReceived?.Invoke(bump);
    }

    [ClientRpc]
    void RespawnClientRpc(int seat, int point)
    {
        if (!IsServer)
            RespawnReceived?.Invoke(seat, point);
    }

    [ClientRpc]
    void CueClientRpc(int seat, ScooterCue cue)
    {
        if (!IsServer && NetChecks.Defined(cue.Kind))
            CueReceived?.Invoke(seat, cue);
    }

    [ClientRpc]
    void ClockClientRpc(ClockCue cue)
    {
        if (!IsServer && NetChecks.Defined(cue))
            ClockRang?.Invoke(cue);
    }

    [ClientRpc]
    void AchievementClientRpc(int seat, Achievement achievement)
    {
        if (!IsServer && NetChecks.Defined(achievement))
            AchievementReceived?.Invoke(seat, achievement);
    }

    [ServerRpc(RequireOwnership = false)]
    void LoadedServerRpc(MatchScene scene, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Loaded))
            return;

        MachineLoaded?.Invoke(rpc.Receive.SenderClientId, scene);
    }

    [ServerRpc(RequireOwnership = false)]
    void DropServerRpc(int seat, Vector3 spot1, Vector3 spot2, bool spinOut, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Drop))
            return;

        DropAsked?.Invoke(rpc.Receive.SenderClientId, seat, spot1, spot2, spinOut);
    }

    [ServerRpc(RequireOwnership = false)]
    void VoteServerRpc(int seat, bool rematch, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Vote))
            return;

        VoteReceived?.Invoke(rpc.Receive.SenderClientId, seat, rematch);
    }

    [ServerRpc(RequireOwnership = false)]
    void SkipServerRpc(int seat, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Skip))
            return;

        SkipVoteReceived?.Invoke(rpc.Receive.SenderClientId, seat);
    }

    [ClientRpc]
    void SkipBoardClientRpc(SkipBoard board)
    {
        if (!IsServer && NetChecks.Sane(board))
            SkipBoardReceived?.Invoke(board);
    }

    [ClientRpc]
    void PingsClientRpc(PingBoard board)
    {
        if (!IsServer && NetChecks.Sane(board))
            PingsReceived?.Invoke(board);
    }

    [ClientRpc]
    void AwardsClientRpc(AwardBoard board)
    {
        if (!IsServer && NetChecks.Sane(board))
            AwardsReceived?.Invoke(board);
    }

    // The list is the only argument: a rejected read leaves the reader mid-message
    [ClientRpc]
    void ReelClientRpc(ReelList list)
    {
        if (!IsServer && NetChecks.Sane(list))
            ReelReceived?.Invoke(list);
    }

    [ClientRpc]
    void BoardClientRpc(RematchBoard board)
    {
        if (!IsServer && NetChecks.Sane(board))
            BoardReceived?.Invoke(board);
    }

    [ServerRpc(RequireOwnership = false)]
    void LearntServerRpc(int seat, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Learnt))
            return;

        MachineLearnt?.Invoke(rpc.Receive.SenderClientId, seat);
    }

    [ServerRpc(RequireOwnership = false)]
    void CutoutServerRpc(int seat, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Cutout))
            return;

        CutoutAsked?.Invoke(rpc.Receive.SenderClientId, seat);
    }

    [ServerRpc(RequireOwnership = false)]
    void StealServerRpc(int attacker, int victim, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Steal))
            return;

        StealAsked?.Invoke(rpc.Receive.SenderClientId, attacker, victim);
    }

    [ServerRpc(RequireOwnership = false)]
    void SeatServerRpc(ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Seat))
            return;

        SeatAsked?.Invoke(rpc.Receive.SenderClientId);
    }

    [ServerRpc(RequireOwnership = false)]
    void FreeSeatServerRpc(int seat, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Seat))
            return;

        SeatFreed?.Invoke(rpc.Receive.SenderClientId, seat);
    }

    // Touches share the bumps' allowance: an honest game sends a few a second at most
    [ServerRpc(RequireOwnership = false)]
    void PotatoTouchServerRpc(int seat, int other, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Bump))
            return;

        PotatoTouchAsked?.Invoke(rpc.Receive.SenderClientId, seat, other);
    }

    [ServerRpc(RequireOwnership = false)]
    void BumpServerRpc(int bumper, int victim, float speed, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Bump))
            return;

        BumpAsked?.Invoke(rpc.Receive.SenderClientId, bumper, victim, speed);
    }

    [ServerRpc(RequireOwnership = false)]
    void RespawnServerRpc(int seat, Vector3 lastGrounded, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Respawn))
            return;

        RespawnAsked?.Invoke(rpc.Receive.SenderClientId, seat, lastGrounded);
    }

    [ServerRpc(RequireOwnership = false)]
    void CueServerRpc(int seat, ScooterCue cue, ServerRpcParams rpc = default)
    {
        if (!Allowed(rpc.Receive.SenderClientId, RpcKind.Cue))
            return;

        CueReported?.Invoke(rpc.Receive.SenderClientId, seat, cue);
    }
}
