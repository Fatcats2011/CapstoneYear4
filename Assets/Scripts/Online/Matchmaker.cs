using System;
using System.Collections.Generic;

/// <summary>
/// Find (a host in Dispatch looking for a match; with friends in the lobby, or one still connecting, it just opens the
/// lobby to anyone, and what follows is a lone host's):
/// - searches Steam's public lobbies of this build with a free seat (one search at a time, SEARCH_GAP apart: a press
///   within the gap waits for it, shown as searching), and moves into the fullest (OnlineLobby.Switch). A lobby that
///   fails is passed for the next: a host with no free seat left doesn't count against the MAX_TRIES, anything else
///   does, and no more than MAX_ATTEMPTS are moved into in all. A lobby that failed is skipped by later searches for
///   FORGET_FAILED (for the session when it banned this player);
/// - with none left, the player's lobby opens to anyone (Fill), hosted again if it was left on the way (Dispatch stays up
///   meanwhile; given up after SEARCH_TIMEOUT, RehostFailed), and the player hears whether it did;
/// - a friend joining while it searches cancels it, and so does the player (B, Fill turned off, a friend's invite
///   answered) or leaving the menus, at any step. B once the player's lobby was left hosts it again as it was
///   (BackBetweenSessions; given up after SEARCH_TIMEOUT, RehostFailed), or, for a quiet search, is the player leaving;
/// - a search Steam doesn't answer within SEARCH_TIMEOUT counts as none found, a found lobby Steam doesn't answer within
///   it as one that couldn't be entered, and a host that doesn't let this machine in within it as a failed join. A search
///   timed out or cancelled that answers late, even during a newer one, is ignored: each answer carries its search's id;
/// - a found match's host dropping within SEARCH_TIMEOUT of letting the player in has the player's lobby hosted again,
///   open.
/// Open lobbies merge (the quiet search again): every RESEARCH seconds an open lobby's host searches, quietly (nothing
/// shown, its own lobby left as it is), for an open lobby with room for its whole party, and the smaller side moves
/// (MatchRules.ShouldMove; the same size: only the higher Steam ID). A lone host moves as Find does. A host with friends
/// leads them (OnlineLobby.Lead): it enters the lobby, checks it still fits, tags its own lobby with the move; each
/// friend's machine follows it in (Follow, run here on the client); the host goes last, once every friend has left its
/// session, or, if one hasn't within SEARCH_TIMEOUT, stays with them (those who moved stay where they went). A friend
/// whose follow fails after leaving hosts its own lobby again, open. See docs/online.md
/// Plain C# over ILobbyService and OnlineLobby, so it's tested without Steam. OnlinePlay runs it
/// </summary>
public class Matchmaker
{
    readonly ILobbyService lobbies;
    readonly OnlineLobby lobby;
    readonly string build;
    readonly Func<double> clock;
    readonly Func<int> otherMachines;
    readonly Func<bool> inMenus;

    double lastSearchAt = double.NegativeInfinity;
    double fillSince = double.NegativeInfinity;   // when Fill last turned on
    int otherBuilds;   // open matches the last search found on another build (the player is told, not left wondering)
    int usable;   // open matches the last search found on this build, whether tried or not
    bool running;   // a search (the player's or a quiet one), a move into a found lobby, or a follow is under way
    bool awaitingFound;   // the search is out, its answer not in yet
    int searchId;   // the search out (ILobbyService.Search's id): any other's answer is a late one, and ignored
    bool asking;   // inside ILobbyService.Search: an answer now is this search's, before its id is known
    bool quiet;   // a Fill host's own search again, or a follow: nothing is shown for it, its own lobby left as it is
    bool party;   // the quiet search is a host's with friends: it leads them (OnlineLobby.Lead)
    bool following;   // this client follows its host's move (OnlineLobby.Follow)
    int seats = 1;   // the seats the search needs: the player's party
    List<MatchRules.Candidate> candidates = new List<MatchRules.Candidate>();
    int next;   // the next candidate to try
    int tries;   // the candidates that failed, a host with no free seat not counted
    int attempts;   // the candidates moved into, whatever came of each
    ulong trying;   // the lobby being switched to (0 = none)
    double triedAt;   // when the switch to it began
    double joinSince = double.NaN;   // when the switch began joining that lobby's host (NaN = it hasn't)
    double scoutedAt = double.NaN;   // when a Lead's lobby was entered and the friends were told to follow (NaN = not)
    bool tryNext;   // a switch failed: the next candidate is tried on the next Tick, once the failed session has stopped
    double blockedSince = double.NaN;   // when the next candidate couldn't be tried yet (NaN = it could)
    bool fillBefore;   // whether the player's lobby was open to anyone before the switch left it
    bool rehosting;   // the player's lobby is being hosted again: after B between sessions, or a move that failed
    bool rehostAsked;   // that lobby was asked for (OnlineLobby.Host): it's being made
    double rehostSince;   // when hosting it again began: it's given up SEARCH_TIMEOUT later
    string rehostNotice;   // what the player hears once that lobby is hosted again (null: nothing)
    bool findQueued;   // F was pressed within SEARCH_GAP of the last search: Find runs once the gap ends
    double switchedAt = double.NaN;   // a move just finished (NaN = none lately): its host dropping soon hosts again
    ulong followed;   // the last move tag this client followed (or chose not to): never followed twice
    readonly Dictionary<ulong, (double at, int times)> failedAt = new Dictionary<ulong, (double at, int times)>();   // lobbies that failed: when last, how often
    readonly HashSet<ulong> banned = new HashSet<ulong>();   // lobbies that banned this player: skipped for the session

    /// <summary>
    /// Whether the player's Find is under way: searching (or waiting out SEARCH_GAP to), or moving into a found lobby. The
    /// status line shows it and B cancels it. An open lobby's quiet search again, or a follow, isn't this
    /// </summary>
    public bool Searching { get { return (running && !quiet) || findQueued; } }

    /// <summary>Whether an open lobby's quiet search again (or its move into a found lobby, or a follow) is under way</summary>
    internal bool ResearchingQuietly { get { return running && quiet; } }

    /// <summary>
    /// Whether a search, the player's or a quiet one, has this machine between sessions: its own lobby and session left
    /// for a found lobby's host, who hasn't let it in yet (or between two tries), or its lobby not hosted again yet (after
    /// B, or a move that failed). The machine is offline meanwhile, so Dispatch stays up and its buttons wait
    /// (B: BackBetweenSessions)
    /// </summary>
    public bool Switching { get { return (running || rehosting) && !lobby.IsHost; } }

    /// <summary>A message for the player: nothing found, or Find refused</summary>
    public event Action<string> Notice;

    /// <summary>
    /// The player's lobby, hosted again (after B, BackBetweenSessions, or after a move that left it failed), wasn't hosted
    /// within SEARCH_TIMEOUT, or hosting it failed: they were told, and OnlinePlay takes them back to the title screen as a
    /// failed Online Play does
    /// </summary>
    public event Action RehostFailed;

    /// <param name="build">This build's tag (LobbyRules.BuildTag): only lobbies with it are joined</param>
    /// <param name="clock">Seconds (OnlinePlay passes realtime since startup); tests pass a fake</param>
    /// <param name="otherMachines">How many machines besides the host's are in the hosted session</param>
    /// <param name="inMenus">Whether the game is in its menus (LobbyRules.InTheMenus): Find runs only there</param>
    public Matchmaker(ILobbyService lobbies, OnlineLobby lobby, string build, Func<double> clock, Func<int> otherMachines,
        Func<bool> inMenus)
    {
        this.lobbies = lobbies;
        this.lobby = lobby;
        this.build = build;
        this.clock = clock;
        this.otherMachines = otherMachines;
        this.inMenus = inMenus;

        lobbies.Found += OnFound;
        lobby.SwitchFailed += OnSwitchFailed;
        lobby.Switched += OnSwitched;
        lobby.Scouted += OnScouted;
        lobby.FillChanged += OnFillChanged;
        lobby.Answering += Cancel;
        lobby.HostFailed += OnHostFailed;
    }

    /// <summary>
    /// Stops listening to the lobby service and the lobby flow (OnlinePlay replaced them)
    /// </summary>
    public void Detach()
    {
        lobbies.Found -= OnFound;
        lobby.SwitchFailed -= OnSwitchFailed;
        lobby.Switched -= OnSwitched;
        lobby.Scouted -= OnScouted;
        lobby.FillChanged -= OnFillChanged;
        lobby.Answering -= Cancel;
        lobby.HostFailed -= OnHostFailed;
    }

    /// <summary>
    /// Looks for a match. A lone host searches for one to move into: within SEARCH_GAP of the last search, once the gap
    /// ends (shown as searching meanwhile; playtest, 2026-12-12: such a press did nothing at all). A host with friends in
    /// the lobby, or one still connecting, doesn't search: the lobby opens to strangers (Fill) so the party queues
    /// together. False (and nothing happens) while a search runs (a quiet one too) or waits, outside the menus, for a
    /// player not hosting, while an invite is being answered by moving into the friend's lobby, or for a host with friends
    /// whose lobby is already open
    /// </summary>
    public bool Find()
    {
        if (running || findQueued || !inMenus() || !lobby.IsHost || lobby.Current == 0 || lobby.AnsweringBySwitch)
            return false;

        // Friends are in (or coming): no search, the lobby opens to strangers and the party queues together
        if (lobby.HasCompany)
        {
            if (lobby.Filling)
                return false;
            Log("find: friends in, the lobby opens to anyone");
            lobby.SetFill(true);
            return true;
        }

        if (!MatchRules.SearchAllowed(lastSearchAt, clock()))
        {
            Log("find: waiting for the gap between searches");
            findQueued = true;
            return true;
        }

        Log("find: searching");
        Search(false, false);
        return true;
    }

    /// <summary>
    /// Stops a search at any step, the player's or a quiet one, quietly (B, a friend joining or inviting, Fill turned
    /// off, the player leaving): a lobby being entered is left when it answers, and once the player's own lobby was left,
    /// the new lobby and its host's session are left too. A party's move stops too (friends who moved stay where they
    /// went), and so does an invite being answered by moving into the friend's lobby (playtest, 2026-12-12: B during it
    /// still took the player in). A lobby being hosted again isn't waited for any more
    /// </summary>
    public void Cancel()
    {
        rehosting = false;
        rehostNotice = null;
        findQueued = false;
        switchedAt = double.NaN;
        if (!running)
        {
            if (lobby.AnsweringBySwitch)
                lobby.CancelSwitch();
            return;
        }

        Log("stopped" + (quiet ? " (again)" : ""));
        Stop();
        lobby.CancelSwitch();
    }

    /// <summary>
    /// B while a search has this machine between sessions (Switching). The search stops. The player's Find hosts their
    /// lobby again, friends only or open as it was before the switch and without the invite dialog, once the session it
    /// left has stopped, and they stay in Dispatch (true). B again while that lobby is still being made does nothing
    /// (true): a lobby not hosted within SEARCH_TIMEOUT is given up instead (RehostFailed). A quiet search again, whose B
    /// says LEAVE, is the player leaving: false, and they go back to the title screen. Outside that moment it stops a
    /// search as Cancel does (true)
    /// </summary>
    /// <returns>Whether the player stays in Dispatch</returns>
    public bool BackBetweenSessions()
    {
        // A double tap, or another player's controller: the lobby is still hosted again
        if (rehosting && !lobby.IsHost)
            return true;

        bool betweenSessions = Switching;
        bool find = running && !quiet;
        Cancel();
        if (!betweenSessions)
            return true;
        if (!find)
        {
            Log("B between sessions: leaving");
            return false;
        }

        Log("B between sessions: the lobby is hosted again");
        StartRehost(fillBefore);
        return true;
    }

    /// <summary>
    /// Every frame: leaving the menus or a friend joining cancels a lone host's search, a search, a found lobby or its
    /// host that Steam doesn't answer times out, a failed move tries the next lobby, a party's move goes on step by step, a
    /// client follows its host's move, a Find pressed within the gap runs, and an open lobby searches again every RESEARCH
    /// seconds
    /// </summary>
    public void Tick()
    {
        if (running && (!inMenus() || (!party && !following && lobby.HasCompany)))
        {
            Cancel();
            return;
        }

        if (rehosting)
        {
            if (!inMenus())
                Cancel();
            else
            {
                Rehost();
                if (rehosting && clock() - rehostSince >= MatchRules.SEARCH_TIMEOUT)
                    GiveUpRehost();
            }
            return;
        }

        double now = clock();

        // The found match's host dropped just after letting the player in: the player's lobby is hosted again, open,
        // rather than leaving them offline with no lobby (playtest, 2026-12-12)
        if (!double.IsNaN(switchedAt))
        {
            if (!inMenus() || lobby.IsHost || now - switchedAt >= MatchRules.SEARCH_TIMEOUT)
                switchedAt = double.NaN;
            else if (!running && lobby.Current == 0)
            {
                switchedAt = double.NaN;
                Log("the found match's host left at once: hosting again, open to anyone");
                StartRehost(true);
                return;
            }
        }

        if (findQueued)
        {
            if (!inMenus() || !lobby.IsHost)
                findQueued = false;
            else if (MatchRules.SearchAllowed(lastSearchAt, now))
            {
                findQueued = false;
                if (!Find())
                    Log("find: the waiting search couldn't run");
                return;
            }
        }

        if (awaitingFound && now - lastSearchAt >= MatchRules.SEARCH_TIMEOUT)
        {
            awaitingFound = false;
            Log("search timed out" + (quiet ? " (again)" : ""));
            NothingFound();
            return;
        }

        // A found lobby Steam never let this machine into: a failed try (OnSwitchFailed), and its late answer is left
        if (trying != 0 && now - triedAt >= MatchRules.SEARCH_TIMEOUT && lobby.GiveUpEntering(trying))
            return;

        // A found lobby's host that never lets this machine in: a failed try too (playtest, 2026-12-12: the player stayed
        // between sessions with nothing but B to get out)
        if (trying != 0 && lobby.JoiningSwitch == trying)
        {
            if (double.IsNaN(joinSince))
                joinSince = now;
            else if (now - joinSince >= MatchRules.SEARCH_TIMEOUT)
            {
                Log("the found match's host didn't let this machine in: given up");
                lobby.GiveUpJoining(trying);
                return;
            }
        }

        if (party && !double.IsNaN(scoutedAt) && lobby.Leading)
        {
            Lead(now);
            return;
        }

        if (tryNext)
        {
            tryNext = false;
            TryNext();
            return;
        }

        if (!running && inMenus() && !lobby.IsHost && lobby.Current != 0)
        {
            FollowHost();
            return;
        }

        if (!running && !findQueued && inMenus() && lobby.IsHost && lobby.Current != 0 && lobby.Filling
            && !lobby.AnsweringBySwitch && now - Math.Max(lastSearchAt, fillSince) >= MatchRules.RESEARCH)
            SearchAgain();
    }

    // An open lobby's quiet search again: a lone host's for a lobby to move into, a party's host's for one with room for
    // the whole party. A party still has to have everyone connected, and be small enough to be the smaller side
    void SearchAgain()
    {
        if (!lobby.HasCompany)
        {
            Search(true, false);
            return;
        }

        int partySeats = PartySeats();
        int machines = 1 + otherMachines();
        if (!MatchRules.PartyMaySearch(partySeats, lobbies.MemberCount(lobby.Current), machines))
        {
            // Not this time: looked at again after RESEARCH, as a search would be
            lastSearchAt = clock();
            return;
        }
        Search(true, true);
    }

    // The seats this machine's lobby takes: what its open tag shows taken, and at least one per machine (the tag lags a
    // machine that has just connected)
    int PartySeats()
    {
        int open = lobby.OpenSeats;
        int machines = 1 + otherMachines();
        return open < 0 ? machines : Math.Max(machines, Constants.MAX_PLAYERS - open);
    }

    void Search(bool again, bool asParty)
    {
        running = true;
        quiet = again;
        party = asParty;
        following = false;
        seats = PartySeats();
        fillBefore = lobby.Filling;
        awaitingFound = true;
        lastSearchAt = clock();
        asking = true;
        int id = lobbies.Search(build, seats);
        asking = false;
        searchId = id;
    }

    // The player's lobby is hosted again: after B between sessions as it was before the switch, or after a move that left
    // it failed, open. Dispatch stays up meanwhile (Switching), and a failure, or no lobby within SEARCH_TIMEOUT, takes
    // the player to the title screen (RehostFailed; playtest, 2026-12-12: they were left offline in Local Play's select)
    void StartRehost(bool fill, string notice = null)
    {
        rehostNotice = notice;
        rehosting = true;
        rehostAsked = false;
        rehostSince = clock();
        fillBefore = fill;
        Rehost();
    }

    // Host waits (does nothing, or holds the request) while the session left is still stopping, and once asked, a failure
    // ends the wait (OnHostFailed)
    void Rehost()
    {
        // Hosting again, or in a lobby some other way. What the player hears is said once it's true (the lobby is open)
        if (lobby.IsHost || lobby.Current != 0)
        {
            rehosting = false;
            string notice = rehostNotice;
            rehostNotice = null;
            if (notice != null && lobby.IsHost)
                Tell(notice);
            return;
        }

        if (!rehostAsked && lobby.Host(invite: false, fill: fillBefore))
            rehostAsked = true;
    }

    // The lobby hosted again wasn't made within SEARCH_TIMEOUT (Steam never answered, or the session left never stopped):
    // the player hears it failed and goes back to the title screen, where a lobby made late is left
    void GiveUpRehost()
    {
        Log("the lobby wasn't hosted again in time");
        rehosting = false;
        rehostNotice = null;
        lobby.DropHosting();
        Tell(OnlineLobby.LOBBY_FAILED);
        RehostFailed?.Invoke();
    }

    // Hosting the lobby again failed (Steam gone, no lobby, or the session wouldn't start): the player was told why
    // (OnlineLobby's notice), and goes back to the title screen
    void OnHostFailed(string reason)
    {
        if (!rehosting)
            return;

        Log("hosting the lobby again failed");
        rehosting = false;
        rehostNotice = null;
        RehostFailed?.Invoke();
    }

    // How far a found lobby is, from its host's location tag (-1: can't tell)
    int PingOf(ulong lobby)
    {
        return lobbies.PingTo(lobbies.GetData(lobby, MatchRules.LOCATION_KEY));
    }

    // Whether a lobby that failed before is still skipped
    bool Avoided(ulong found)
    {
        (double at, int times) failed;
        return banned.Contains(found)
            || (failedAt.TryGetValue(found, out failed) && MatchRules.StillAvoided(failed.at, failed.times, clock()));
    }

    void OnFound(int search, ulong[] found)
    {
        // A search cancelled or timed out, answering late (maybe during a newer one), or one that isn't this one's
        if (!awaitingFound || (!asking && search != searchId))
            return;
        awaitingFound = false;
        if (!inMenus())
        {
            Cancel();
            return;
        }

        List<(ulong lobby, ulong owner, string game, string build, string mm, string open)> tagged =
            new List<(ulong lobby, ulong owner, string game, string build, string mm, string open)>();
        if (found != null)
        {
            // Only the first MAX_RESULTS are read, whatever came (SteamLobbyService caps Steam's answer too)
            for (int i = 0; i < found.Length && i < MatchRules.MAX_RESULTS; i++)
            {
                ulong id = found[i];
                // The owner comes from the host's own tag: Steam only tells a lobby's members who owns it
                tagged.Add((id, MatchRules.ParseOwner(lobbies.GetData(id, MatchRules.OWNER_KEY)),
                    lobbies.GetData(id, LobbyRules.GAME_KEY),
                    lobbies.GetData(id, LobbyRules.BUILD_KEY), lobbies.GetData(id, MatchRules.MM_KEY),
                    lobbies.GetData(id, MatchRules.OPEN_KEY)));
            }
        }

        candidates = MatchRules.Candidates(tagged, build, lobby.Current, seats);
        otherBuilds = MatchRules.OnOtherBuild(tagged, build, lobby.Current, seats);
        usable = candidates.Count;
        // Lobbies that failed lately (a crashed host's, still listed), or banned this player: not again
        int avoided = candidates.RemoveAll(c => Avoided(c.Lobby));
        // An open lobby's search again: only the smaller side moves, or for the same size, the higher Steam ID
        if (quiet)
        {
            int mine = seats;
            candidates.RemoveAll(c => !MatchRules.ShouldMove(mine, lobbies.Me,
                MatchRules.SeatsTaken(c.OpenSeats, lobbies.MemberCount(c.Lobby)), c.Owner));
        }
        // Nearby lobbies first: a far one only when every one left is far (quiet hours)
        candidates = MatchRules.ByDistance(candidates, PingOf);
        Log("search" + (quiet ? " (again" + (party ? ", party of " + seats : "") + ")" : "") + ": " + tagged.Count
            + " found, " + usable + " this build, " + avoided + " failed lately, " + otherBuilds + " on another build, "
            + candidates.Count + " to try" + Pings());
        next = 0;
        tries = 0;
        attempts = 0;
        blockedSince = double.NaN;
        TryNext();
    }

    void TryNext()
    {
        // Hosts with no free seat don't count as tries, but they can't keep a search going for ever either
        if (next >= candidates.Count || tries >= MatchRules.MAX_TRIES || attempts >= MatchRules.MAX_ATTEMPTS)
        {
            NothingFound();
            return;
        }

        trying = candidates[next].Lobby;
        joinSince = double.NaN;
        scoutedAt = double.NaN;
        bool started;
        if (party)
        {
            // The party changed since the search (a friend left or came): looked at again next time
            started = lobby.HasCompany && PartySeats() == seats && lobby.Lead(trying, seats);
        }
        else
            started = lobby.Switch(trying, seats);
        if (started)
        {
            next++;
            attempts++;
            Log((party ? "leading the party into" : "moving into") + " a found match (" + next + " of "
                + candidates.Count + ")" + (quiet ? " (again)" : ""));
            triedAt = clock();
            blockedSince = double.NaN;
            return;
        }
        trying = 0;

        // The last try's session is still stopping: the same lobby next Tick, for at most SEARCH_TIMEOUT
        if (!party && !lobby.IsHost && lobby.Current == 0)
        {
            double now = clock();
            if (double.IsNaN(blockedSince))
                blockedSince = now;
            if (now - blockedSince < MatchRules.SEARCH_TIMEOUT)
            {
                tryNext = true;
                return;
            }
            NothingFound();
            return;
        }

        // The player moved on (into another lobby), or friends joined: nobody is dragged out
        Stop();
    }

    // A party's move, once its lobby was scouted: the host goes once every friend has left its session and lobby, and if
    // one hasn't within SEARCH_TIMEOUT, the move stops and the host stays with them
    void Lead(double now)
    {
        if (otherMachines() == 0 && lobbies.MemberCount(lobby.Current) <= 1)
        {
            Log("the party has moved: its host follows");
            triedAt = now;
            scoutedAt = double.NaN;
            lobby.FinishLead();
            return;
        }

        if (now - scoutedAt >= MatchRules.SEARCH_TIMEOUT)
        {
            Log("the party didn't all move in time: its host stays (" + otherMachines() + " still here)");
            lobby.AbortLead();
            Stop();
        }
    }

    // A client whose host tagged a move follows it, once per move: into the lobby the host leads the party to
    void FollowHost()
    {
        ulong to = lobby.MoveTarget;
        if (to == 0)
            followed = 0;
        if (to == 0 || to == followed)
            return;

        followed = to;
        if (!lobby.Follow(to))
            return;

        Log("following the party's host into another lobby");
        running = true;
        quiet = true;
        party = false;
        following = true;
        trying = to;
        triedAt = clock();
        joinSince = double.NaN;
        Tell(MatchRules.PARTY_MOVE);
    }

    void OnScouted(ulong scouted)
    {
        if (!running || !party || scouted != trying)
            return;

        Log("the party is told to follow");
        scoutedAt = clock();
        Tell(MatchRules.PARTY_MOVE);
    }

    // No lobby worked out. The player's Find opens their lobby to anyone, and they hear whether it did. A quiet search
    // leaves the lobby as it is (still open: turning Fill off stops the search) and says nothing. Either one hosts again,
    // open to anyone, when the last try left the lobby: the player chose that, by Find or by Fill. Another build is
    // blamed only when nothing on this one was found (playtest, 2026-12-12)
    void NothingFound()
    {
        bool find = !quiet;
        Log("nothing worked out" + (find ? "" : " (again)") + "; " + usable + " on this build, " + otherBuilds
            + " on another build");
        Stop();

        string otherBuild = otherBuilds > 0 && usable == 0 ? MatchRules.OTHER_BUILD : null;
        if (lobby.IsHost)
        {
            if (find)
                lobby.SetFill(true);
            if (find)
                Tell(otherBuild ?? (lobby.Filling ? MatchRules.NONE_FOUND : MatchRules.NONE_FOUND_CLOSED));
        }
        else if (lobby.Current == 0)
        {
            // The last try left the player's lobby: it's hosted again, open, with Dispatch up meanwhile (one host per
            // failed search, never more). The player hears it once it's open, or that it failed
            Log("hosting again, open to anyone");
            StartRehost(true, find ? otherBuild ?? MatchRules.NONE_FOUND : null);
        }
        else if (find)
            Tell(otherBuild ?? MatchRules.NONE_FOUND_CLOSED);
    }

    void OnSwitchFailed(ulong failed, OnlineLobby.SwitchFailure why)
    {
        if (!running || failed != trying)
            return;

        trying = 0;
        joinSince = double.NaN;
        scoutedAt = double.NaN;
        Log("couldn't " + (following ? "follow the party's host" : "move into a found match") + ": " + why);
        Remember(failed, why);

        // A follow that failed: still in the old lobby (its host waits, then stays), or, after leaving it, hosting again
        if (following)
        {
            bool left = !lobby.IsHost && lobby.Current == 0;
            Stop();
            if (left)
            {
                Log("hosting again, open to anyone");
                StartRehost(true, MatchRules.NONE_FOUND);
            }
            return;
        }

        if (why != OnlineLobby.SwitchFailure.NoSeat)
            tries++;

        // A party whose host left its lobby for good (its join failed): no more leading, it's hosted again
        if (party && !lobby.IsHost)
        {
            NothingFound();
            return;
        }

        // Not now: a failed session may still be stopping, and a new one can't start until it has
        tryNext = true;
    }

    // A lobby that failed is skipped by later searches for a while, longer once it failed again; one that banned this
    // player, for the session. A host with no free seat isn't remembered: a seat may free
    void Remember(ulong failed, OnlineLobby.SwitchFailure why)
    {
        if (why == OnlineLobby.SwitchFailure.NoSeat)
            return;
        if (lobbies.WhyNotEntered(failed) == LobbyRefusal.Banned)
        {
            banned.Add(failed);
            return;
        }

        (double at, int times) before;
        int times = failedAt.TryGetValue(failed, out before) ? before.times + 1 : 1;
        failedAt[failed] = (clock(), times);
    }

    void OnSwitched(ulong switched)
    {
        if (!running)
            return;

        if (switched == trying)
        {
            Log(following ? "followed the party's host" : "moved into a found match");
            Stop();
            switchedAt = clock();
            return;
        }

        // Another switch (an invite answered) finished: this search has nothing left to do (playtest, 2026-12-12)
        Log("another switch finished: the search stops");
        Stop();
    }

    // Fill on: a quiet search waits RESEARCH from now, and a search still holding the lobby will host it again open after
    // B. The host turning it off stops any search, so its fallback can't open the lobby again and it can't move them into
    // a stranger's. A lobby left by a switch also reads as Fill off, once it's gone: that isn't the host's choice, and the
    // switch goes on
    void OnFillChanged(bool on)
    {
        if (on)
        {
            fillSince = clock();
            if (running && lobby.IsHost)
                fillBefore = true;
            // The lobby hosted again has opened: the player hears it now
            if (rehosting && lobby.IsHost)
                Rehost();
        }
        else if (lobby.IsHost)
            Cancel();
    }

    void Stop()
    {
        running = false;
        awaitingFound = false;
        tryNext = false;
        trying = 0;
        party = false;
        following = false;
        joinSince = double.NaN;
        scoutedAt = double.NaN;
        blockedSince = double.NaN;
        candidates.Clear();
    }

    // The ping of each lobby left to try, nearest first as tried (ms; -1: can't tell), for the log
    string Pings()
    {
        if (candidates.Count == 0)
            return "";
        List<string> each = new List<string>();
        for (int i = 0; i < candidates.Count && i < 5; i++)
            each.Add(PingOf(candidates[i].Lobby).ToString(System.Globalization.CultureInfo.InvariantCulture));
        return " (ping " + string.Join(", ", each) + " ms)";
    }

    // Every step of a search goes in the player's log, so a match not found can be told apart afterwards (no lobby ids
    // or Steam IDs: counts, pings and reasons only)
    static void Log(string what)
    {
        UnityEngine.Debug.Log("Matchmaking: " + what);
    }

    void Tell(string message)
    {
        Notice?.Invoke(message);
    }
}
