using System;
using System.Collections.Generic;

namespace DoA.Tests
{
    /// <summary>
    /// Two (or more) machines matchmaking over one fake Steam, frame by frame, with the game's own OnlineLobby and
    /// Matchmaker on each. Steam answers late (Latency), and a lobby's new state (public, tags, members, gone) reaches
    /// searches only IndexDelay after it changed, as Steam's lobby list lags the lobby. Sessions follow OnlinePlay and
    /// OnlineSession: a left session stops at the end of the frame, a join asked for meanwhile waits for it, and a join
    /// reaches its host ConnectDelay later, let in only while that host hosts and has the joiner in its lobby
    /// (OnlineLobby.LetsIn). Every player is every other's Steam friend (they can enter friends-only lobbies by id)
    /// </summary>
    public class SteamSim
    {
        public const string BUILD = "1.0/sim";

        public double Now;
        public double Frame = 1.0 / 30.0;
        /// <summary>How long Steam takes to answer a create, an enter or a search</summary>
        public double Latency = 0.3;
        /// <summary>How long a lobby's new state takes to show in searches</summary>
        public double IndexDelay = 1.0;
        /// <summary>How long a join takes to reach its host (Steam's relay)</summary>
        public double ConnectDelay = 0.5;
        /// <summary>
        /// Whether a host turns a join away once it holds Constants.MAX_PLAYERS seats, with JoinRules.FULL, as
        /// OnlineSession.Approve does (false: no cap, as before; added for MatchmakingCrowdTests)
        /// </summary>
        public bool SeatCap;

        public readonly List<SimMachine> Machines = new List<SimMachine>();
        readonly Dictionary<ulong, SimLobby> lobbies = new Dictionary<ulong, SimLobby>();
        readonly List<(double at, int order, Action act)> due = new List<(double at, int order, Action act)>();
        int order;
        ulong nextLobby = 1000;

        public class Shown
        {
            public bool Public;
            public bool Joinable;
            public int Members;
            public int Max;
            public Dictionary<string, string> Data;
        }

        public class SimLobby
        {
            public ulong Id;
            public ulong Owner;
            public int Max;
            public bool Public;
            public bool Joinable = true;
            public readonly List<ulong> Members = new List<ulong>();
            public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
            public bool Gone;
            /// <summary>What searches see (null: not listed yet, or gone)</summary>
            public Shown Listed;
        }

        public SimMachine Add(ulong steamId)
        {
            SimMachine machine = new SimMachine(this, steamId);
            Machines.Add(machine);
            return machine;
        }

        public SimMachine MachineOf(ulong steamId)
        {
            return Machines.Find(m => m.Me == steamId);
        }

        /// <summary>Timing tests: every lobby Steam still has</summary>
        public IEnumerable<SimLobby> AllLobbies { get { foreach (SimLobby l in lobbies.Values) if (!l.Gone) yield return l; } }

        public SimLobby Lobby(ulong id)
        {
            SimLobby lobby;
            return lobbies.TryGetValue(id, out lobby) && !lobby.Gone ? lobby : null;
        }

        public void After(double delay, Action act)
        {
            due.Add((Now + delay, order++, act));
        }

        /// <summary>Runs every machine's frames until the time given, or until done says stop</summary>
        public void RunUntil(double until, Func<bool> done = null)
        {
            while (Now < until)
            {
                Now += Frame;
                RunDue();
                foreach (SimMachine machine in Machines.ToArray())
                    machine.Update();
                foreach (SimMachine machine in Machines.ToArray())
                    machine.Session.EndOfFrame();
                if (done != null && done())
                    return;
            }
        }

        void RunDue()
        {
            while (true)
            {
                int next = -1;
                for (int i = 0; i < due.Count; i++)
                {
                    if (due[i].at <= Now && (next < 0 || due[i].at < due[next].at
                        || (due[i].at == due[next].at && due[i].order < due[next].order)))
                        next = i;
                }
                if (next < 0)
                    return;
                Action act = due[next].act;
                due.RemoveAt(next);
                act();
            }
        }

        // Steam's lobby list catches up with a lobby IndexDelay after each change
        void Changed(SimLobby lobby)
        {
            Shown shown = lobby.Gone ? null : new Shown
            {
                Public = lobby.Public, Joinable = lobby.Joinable, Members = lobby.Members.Count, Max = lobby.Max,
                Data = new Dictionary<string, string>(lobby.Data)
            };
            After(IndexDelay, () => lobby.Listed = shown);
        }

        internal ulong Create(ulong owner, int max)
        {
            SimLobby lobby = new SimLobby { Id = nextLobby++, Owner = owner, Max = max };
            lobby.Members.Add(owner);
            lobbies[lobby.Id] = lobby;
            Changed(lobby);
            return lobby.Id;
        }

        /// <summary>Lobbies that ban a Steam user: their enters are refused (Banned)</summary>
        public readonly HashSet<(ulong lobby, ulong who)> Bans = new HashSet<(ulong lobby, ulong who)>();

        internal bool Enter(ulong id, ulong who)
        {
            return Enter(id, who, out LobbyRefusal _);
        }

        // As Steam's answer to an enter: why it was refused (a closed lobby: its host's match has started)
        internal bool Enter(ulong id, ulong who, out LobbyRefusal why)
        {
            SimLobby lobby = Lobby(id);
            why = lobby == null ? LobbyRefusal.Gone : Bans.Contains((id, who)) ? LobbyRefusal.Banned
                : !lobby.Joinable ? LobbyRefusal.Closed : lobby.Members.Count >= lobby.Max ? LobbyRefusal.Full
                : LobbyRefusal.Unknown;
            if (why != LobbyRefusal.Unknown)
                return false;
            if (!lobby.Members.Contains(who))
                lobby.Members.Add(who);
            Changed(lobby);
            return true;
        }

        internal void Leave(ulong id, ulong who)
        {
            SimLobby lobby = Lobby(id);
            if (lobby == null || !lobby.Members.Remove(who))
                return;
            if (lobby.Members.Count == 0)
                lobby.Gone = true;
            else if (lobby.Owner == who)
                lobby.Owner = lobby.Members[0];
            Changed(lobby);
        }

        internal void Set(ulong id, ulong who, Action<SimLobby> change)
        {
            SimLobby lobby = Lobby(id);
            if (lobby == null || lobby.Owner != who)
                return;
            change(lobby);
            Changed(lobby);
        }

        // As SteamLobbyService.Search's filters: this game, open to anyone, a free seat in the tag and in the lobby
        internal List<(ulong id, Dictionary<string, string> data, int members)> Search(int seats)
        {
            List<(ulong id, Dictionary<string, string> data, int members)> found = new List<(ulong id, Dictionary<string, string> data, int members)>();
            foreach (SimLobby lobby in lobbies.Values)
            {
                Shown s = lobby.Listed;
                if (s == null || !s.Public || !s.Joinable || s.Max - s.Members < seats)
                    continue;
                string game, mm, open;
                s.Data.TryGetValue(LobbyRules.GAME_KEY, out game);
                s.Data.TryGetValue(MatchRules.MM_KEY, out mm);
                s.Data.TryGetValue(MatchRules.OPEN_KEY, out open);
                int free;
                if (game != LobbyRules.GAME || mm != MatchRules.MM_ON || !int.TryParse(open, out free) || free < seats)
                    continue;
                found.Add((lobby.Id, new Dictionary<string, string>(s.Data), s.Members));
            }
            return found;
        }
    }

    /// <summary>One machine's view of the simulated Steam: what SteamLobbyService does over Steamworks</summary>
    public class SimLobbyService : ILobbyService
    {
        readonly SteamSim sim;
        // Lobbies this machine isn't in: the tags its last search saw (Steam keeps them until the next search)
        readonly Dictionary<ulong, Dictionary<string, string>> seen = new Dictionary<ulong, Dictionary<string, string>>();
        // ...and their member counts
        readonly Dictionary<ulong, int> seenMembers = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, LobbyRefusal> refusals = new Dictionary<ulong, LobbyRefusal>();
        int lastSearch;

        public SimLobbyService(SteamSim sim, ulong me)
        {
            this.sim = sim;
            Me = me;
        }

        /// <summary>Timing tests: Steam is not running (Available false)</summary>
        public bool Down;
        /// <summary>Timing tests: how long this machine's creates, enters and searches take (null: SteamSim.Latency)</summary>
        public double? CreateLatency, JoinLatency, SearchLatency;
        /// <summary>Timing tests: the next calls Steam never answers</summary>
        public int SilentCreates, SilentJoins, SilentSearches;
        /// <summary>Timing tests: the next creates are answered with no lobby (failed)</summary>
        public int FailCreates;
        /// <summary>Timing tests: every enter of these lobbies is answered twice, this much apart (a repeated answer)</summary>
        public double? RepeatJoinAnswerAfter;

        public bool Available { get { return !Down; } }
        public ulong Me { get; private set; }
        public string MyLocation { get { return ""; } }
        public int PingTo(string location) { return -1; }

        public event Action<ulong> Created;
        public event Action<ulong, bool> Entered;
        public event Action<ulong> JoinRequested;
        public event Action<int, ulong[]> Found;

        public int Creates;
        public int Searches;

        public void Create(int maxMembers)
        {
            Creates++;
            if (SilentCreates > 0)
            {
                SilentCreates--;
                return;
            }
            bool fail = FailCreates > 0;
            if (fail)
                FailCreates--;
            sim.After(CreateLatency ?? sim.Latency, () => Created?.Invoke(fail ? 0 : sim.Create(Me, maxMembers)));
        }

        /// <summary>Every lobby this machine asked to enter, in order</summary>
        public readonly List<ulong> Entering = new List<ulong>();

        public void Join(ulong lobby)
        {
            Entering.Add(lobby);
            if (SilentJoins > 0)
            {
                SilentJoins--;
                return;
            }
            sim.After(JoinLatency ?? sim.Latency, () => Answer(lobby));
            if (RepeatJoinAnswerAfter != null)
                sim.After((JoinLatency ?? sim.Latency) + RepeatJoinAnswerAfter.Value, () => Answer(lobby));
        }

        void Answer(ulong lobby)
        {
            LobbyRefusal why;
            bool entered = sim.Enter(lobby, Me, out why);
            refusals[lobby] = why;
            Entered?.Invoke(lobby, entered);
        }

        public void Leave(ulong lobby)
        {
            sim.Leave(lobby, Me);
        }

        public void SetData(ulong lobby, string key, string value)
        {
            sim.Set(lobby, Me, l => l.Data[key] = value);
        }

        bool InIt(ulong lobby, out SteamSim.SimLobby live)
        {
            live = sim.Lobby(lobby);
            return live != null && live.Members.Contains(Me);
        }

        public string GetData(ulong lobby, string key)
        {
            SteamSim.SimLobby live;
            Dictionary<string, string> data;
            string value;
            if (InIt(lobby, out live))
                return live.Data.TryGetValue(key, out value) ? value : "";
            return seen.TryGetValue(lobby, out data) && data.TryGetValue(key, out value) ? value : "";
        }

        public ulong Owner(ulong lobby)
        {
            SteamSim.SimLobby live;
            return InIt(lobby, out live) ? live.Owner : 0;
        }

        public void SetJoinable(ulong lobby, bool joinable)
        {
            sim.Set(lobby, Me, l => l.Joinable = joinable);
        }

        public void SetPublic(ulong lobby, bool open)
        {
            sim.Set(lobby, Me, l => l.Public = open);
        }

        public int Search(string build, int seatsNeeded)
        {
            Searches++;
            int search = ++lastSearch;
            if (SilentSearches > 0)
            {
                SilentSearches--;
                return search;
            }
            sim.After(SearchLatency ?? sim.Latency, () =>
            {
                List<(ulong id, Dictionary<string, string> data, int members)> found = sim.Search(seatsNeeded);
                seen.Clear();
                seenMembers.Clear();
                ulong[] ids = new ulong[found.Count];
                for (int i = 0; i < found.Count; i++)
                {
                    ids[i] = found[i].id;
                    seen[found[i].id] = found[i].data;
                    seenMembers[found[i].id] = found[i].members;
                }
                Found?.Invoke(search, ids);
            });
            return search;
        }

        public bool IsMember(ulong lobby, ulong steamId)
        {
            SteamSim.SimLobby live = sim.Lobby(lobby);
            return live != null && live.Members.Contains(steamId);
        }

        // Live for a lobby this machine is in, as the last search saw it otherwise (as Steam)
        public int MemberCount(ulong lobby)
        {
            SteamSim.SimLobby live;
            int count;
            if (InIt(lobby, out live))
                return live.Members.Count;
            return seenMembers.TryGetValue(lobby, out count) ? count : 0;
        }

        public LobbyRefusal WhyNotEntered(ulong lobby)
        {
            LobbyRefusal why;
            return refusals.TryGetValue(lobby, out why) ? why : LobbyRefusal.Unknown;
        }

        /// <summary>Every player is every other's Steam friend (see SteamSim), unless a test names strangers</summary>
        public readonly HashSet<ulong> Strangers = new HashSet<ulong>();

        public bool IsFriend(ulong steamId)
        {
            return !Strangers.Contains(steamId);
        }

        public bool Invite(ulong lobby) { return true; }

        public void RaiseJoinRequested(ulong lobby) { JoinRequested?.Invoke(lobby); }
    }

    /// <summary>
    /// One machine's session, as OnlinePlay's ISessionControl over OnlineSession: Leave stops it at the end of the frame
    /// (Stopping), a join asked for meanwhile starts once it has, and a join reaches its host ConnectDelay later
    /// </summary>
    public class SimSession : ISessionControl
    {
        readonly SteamSim sim;
        readonly SimMachine machine;

        bool running;     // OnlineSession.IsRunning
        bool stopping;    // OnlineSession.Stopping: left, stops at the end of the frame
        bool joinWaiting; // OnlinePlay's join held for the stop
        ulong joinWaitingFor;
        bool connecting;
        int attempt;      // the join under way (a late answer to an older one is dropped)
        public NetworkRole Role { get; private set; }
        public SimMachine HostMachine { get; private set; }
        public readonly List<SimMachine> Clients = new List<SimMachine>();

        /// <summary>The next joins this many fail (Steam's relay couldn't connect)</summary>
        public int FailJoins;
        public readonly List<double> HostedAt = new List<double>();
        public int Joins;
        /// <summary>Timing tests: a left session takes this long to stop (0: the end of the frame)</summary>
        public double StopTakes;
        /// <summary>Timing tests: the next joins are never answered (the relay hangs)</summary>
        public int HangJoins;
        /// <summary>Timing tests: how long a join takes to reach its host (null: SteamSim.ConnectDelay)</summary>
        public double? ConnectTakes;
        double stopsAt;

        public SimSession(SteamSim sim, SimMachine machine)
        {
            this.sim = sim;
            this.machine = machine;
        }

        public event Action<NetworkRole> RoleChanged;
        public event Action<string> Ended;

        public bool IsRunning { get { return joinWaiting || running; } }
        public bool Stopping { get { return stopping && !joinWaiting; } }

        void SetRole(NetworkRole role)
        {
            bool changed = role != Role;
            Role = role;
            if (changed)
                RoleChanged?.Invoke(role);
        }

        public bool Host()
        {
            if (running)
                return false;
            running = true;
            HostedAt.Add(sim.Now);
            machine.Log("hosting");
            SetRole(NetworkRole.Host);
            return true;
        }

        public bool Join(ulong hostId)
        {
            if (stopping)
            {
                joinWaiting = true;
                joinWaitingFor = hostId;
                return true;
            }
            return StartJoin(hostId);
        }

        bool StartJoin(ulong hostId)
        {
            if (running)
                return false;
            running = true;
            connecting = true;
            Joins++;
            machine.Log("joining");
            int mine = ++attempt;
            if (HangJoins > 0)
            {
                HangJoins--;
                return true;
            }
            sim.After(ConnectTakes ?? sim.ConnectDelay, () => Reach(mine, hostId));
            return true;
        }

        // The join reaches its host: let in only while it hosts, with this machine in its lobby
        void Reach(int mine, ulong hostId)
        {
            if (mine != attempt || !connecting)
                return;
            connecting = false;
            SimMachine host = sim.MachineOf(hostId);
            bool fail = FailJoins > 0;
            if (fail)
                FailJoins--;
            if (fail || host == null || host.Session.Role != NetworkRole.Host || host.Session.stopping
                || !host.Lobby.LetsIn(machine.Me))
            {
                End("unreachable");
                return;
            }
            // Optional (SteamSim.SeatCap): the host's Approve turns a fifth seat away
            if (sim.SeatCap && host.Session.Clients.Count + 1 >= Constants.MAX_PLAYERS)
            {
                End(JoinRules.FULL);
                return;
            }
            HostMachine = host;
            host.Clients.Add(machine);
            machine.Log("joined");
            SetRole(NetworkRole.Client);
        }

        // The session stops by itself (OnlineSession.End): Offline, then why
        void End(string reason)
        {
            running = false;
            connecting = false;
            Drop();
            SetRole(NetworkRole.Offline);
            machine.Log("ended: " + reason);
            OnlineSession.RaiseEach(Ended, reason);
        }

        void Drop()
        {
            if (HostMachine != null)
                HostMachine.Clients.Remove(machine);
            HostMachine = null;
            foreach (SimMachine client in Clients.ToArray())
                client.Session.HostGone();
            Clients.Clear();
        }

        /// <summary>Timing tests: the session ends by itself now, as a lost connection does (Ended says why)</summary>
        public void Break(string reason)
        {
            if (running && !stopping)
                End(reason);
        }

        void HostGone()
        {
            HostMachine = null;
            End("host left");
        }

        public void Leave()
        {
            joinWaiting = false;
            if (!running)
                return;
            stopping = true;
            stopsAt = sim.Now + StopTakes;
            connecting = false;
            SetRole(NetworkRole.Offline);
        }

        /// <summary>Netcode finishes stopping a left session at the end of the frame</summary>
        public void EndOfFrame()
        {
            if (!stopping || sim.Now < stopsAt)
                return;
            stopping = false;
            running = false;
            Drop();
        }

        /// <summary>OnlinePlay.Update's first step: a switch's join, once the session it left has stopped</summary>
        public void StartWaitingJoin()
        {
            if (joinWaiting && !running)
            {
                joinWaiting = false;
                if (!StartJoin(joinWaitingFor))
                    OnlineSession.RaiseEach(Ended, OnlineLobby.JOIN_FAILED);
            }
        }

        public List<SimMachine> ClientsOf { get { return Clients; } }
    }

    /// <summary>A player's game: OnlineLobby and Matchmaker over the simulated Steam, run as OnlinePlay runs them</summary>
    public class SimMachine
    {
        public readonly ulong Me;
        public readonly SimLobbyService Lobbies;
        public readonly SimSession Session;
        public readonly OnlineLobby Lobby;
        public readonly Matchmaker Match;
        public readonly List<string> Notices = new List<string>();
        public readonly List<string> Events = new List<string>();
        /// <summary>Timing tests: whether the game is in its menus (Matchmaker's inMenus)</summary>
        public bool InMenus = true;
        readonly SteamSim sim;
        public List<SimMachine> Clients { get { return Session.Clients; } }

        public SimMachine(SteamSim sim, ulong me)
        {
            this.sim = sim;
            Me = me;
            Lobbies = new SimLobbyService(sim, me);
            Session = new SimSession(sim, this);
            Lobby = new OnlineLobby(Lobbies, Session, SteamSim.BUILD, () => sim.Now, OtherMachines);
            Lobby.ShowState(GameState.PlayerSelect);
            Match = new Matchmaker(Lobbies, Lobby, SteamSim.BUILD, () => sim.Now, OtherMachines, () => InMenus);
            Lobby.Notice += n => Notices.Add(n);
            Match.Notice += n => Notices.Add(n);
        }

        int OtherMachines()
        {
            return Session.Role == NetworkRole.Host ? Session.Clients.Count : 0;
        }

        public void Log(string what)
        {
            Events.Add(sim.Now.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + Me + " " + what);
        }

        /// <summary>Online Play: hosts a friends-only lobby (Dispatch)</summary>
        public void StartOnline()
        {
            Lobby.Host(invite: false);
        }

        /// <summary>F in Dispatch (DispatchMenu.Press): Find, or Stop Looking while searching or open</summary>
        public void PressF()
        {
            if (Match.Searching || Lobby.Filling)
            {
                Match.Cancel();
                Lobby.SetFill(false);
                return;
            }
            Match.Find();
        }

        /// <summary>OnlinePlay.Update: a held join, the open seats, a held host, then Find's frame</summary>
        public void Update()
        {
            Session.StartWaitingJoin();
            if (Lobby.IsHost && Session.Role == NetworkRole.Host)
                Lobby.ShowOpenSeats(Constants.MAX_PLAYERS - 1 - Session.Clients.Count);
            Lobby.Tick();
            Match.Tick();
        }

        /// <summary>Whether these two play in one session, in one lobby</summary>
        public static bool Together(SimMachine a, SimMachine b)
        {
            return (a.Session.HostMachine == b && a.Session.Role == NetworkRole.Client && b.Lobby.IsHost
                    && a.Lobby.Current == b.Lobby.Current)
                || (b.Session.HostMachine == a && b.Session.Role == NetworkRole.Client && a.Lobby.IsHost
                    && a.Lobby.Current == b.Lobby.Current);
        }
    }
}
