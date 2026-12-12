using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Matchmaking: which public lobbies a searching host may join, when an open lobby starts on its own, and the copy the
/// player sees while it happens
/// </summary>
public static class MatchRules
{
    public const string MM_KEY = "mm";
    public const string MM_ON = "1";
    public const string OPEN_KEY = "open";
    /// <summary>The lobby tag where the host publishes its Steam ID (Steam only tells members who a lobby's owner is)</summary>
    public const string OWNER_KEY = "owner";

    /// <summary>
    /// The Steam member cap of a lobby. Above the seats on purpose: Steam counts lobby members, not seats, so a cap of
    /// four would let three accounts that never connect fill the lobby. Seats are held to four by JoinRules and the open tag
    /// </summary>
    public const int LOBBY_MEMBERS = 16;

    public const int MAX_RESULTS = 50;
    public const int MAX_TAG = 64;
    // The most digits a Steam ID (a ulong) has
    const int MAX_OWNER_DIGITS = 20;
    public const double SEARCH_GAP = 5.0;
    /// <summary>How long a search waits for Steam's answer before it counts as none found</summary>
    public const double SEARCH_TIMEOUT = 10.0;
    public const int MAX_TRIES = 3;
    /// <summary>The most found lobbies one search moves into, whatever each failed for (no free seat too)</summary>
    public const int MAX_ATTEMPTS = 10;
    public const double RESEARCH = 15.0;
    public const double AUTO_START = 60.0;
    public const double FORCE_GRACE = 5.0;
    /// <summary>How long nobody new may sit down before the status line nudges the players to vote to start</summary>
    public const double NUDGE_AFTER = 120.0;

    /// <summary>Tests: how long an open lobby waits before it starts by itself, instead of AUTO_START (0 = AUTO_START)</summary>
    internal static double AutoStartSecondsOverride;

    // How long an open lobby waits before it starts by itself
    static double AutoStartSeconds { get { return AutoStartSecondsOverride > 0 ? AutoStartSecondsOverride : AUTO_START; } }

    public static string SEARCHING => Loc.Get("matchmaking.searching");
    public static string NONE_FOUND => Loc.Get("matchmaking.nonefound");
    /// <summary>None found, and the player's lobby couldn't be opened (it was left, and can't be hosted again yet)</summary>
    public static string NONE_FOUND_CLOSED => Loc.Get("matchmaking.nonefoundclosed");
    public static string FRIENDS_ONLY => Loc.Get("matchmaking.friends");
    public static string FIND_MATCH => Loc.Get("matchmaking.find");
    /// <summary>
    /// None found, but open matches on another build were: one of the players hasn't got the latest update (playtest,
    /// 2026-12-11: two players a few hundred km apart never found each other, with nothing said)
    /// </summary>
    public static string OTHER_BUILD => Loc.Get("matchmaking.otherbuild");

    /// <summary>
    /// How many of the lobbies found would be candidates but for their build: this game, open to anyone, with room, not
    /// this machine's own, on another build. Only the first MAX_RESULTS found are looked at
    /// </summary>
    public static int OnOtherBuild(
        IEnumerable<(ulong lobby, ulong owner, string game, string build, string mm, string open)> found,
        string myBuild, ulong ownLobby, int seatsNeeded)
    {
        int count = 0;
        if (found == null)
            return count;

        int looked = 0;
        foreach (var f in found)
        {
            if (looked++ >= MAX_RESULTS)
                break;
            if (f.lobby == 0 || f.lobby == ownLobby || f.game != LobbyRules.GAME || f.build == myBuild || !IsOpen(f.mm))
                continue;
            int seats = ParseOpenSeats(f.open);
            if (seats >= 0 && seats >= seatsNeeded)
                count++;
        }
        return count;
    }

    /// <summary>A public lobby this machine could join</summary>
    public struct Candidate
    {
        public ulong Lobby;
        public ulong Owner;
        public int OpenSeats;
    }

    /// <summary>
    /// A lobby's free seats from its tag, 0 to 4, or -1 when the tag is missing or isn't a plain number in range
    /// (another machine writes it, so it is never trusted)
    /// </summary>
    public static int ParseOpenSeats(string tag)
    {
        if (string.IsNullOrEmpty(tag) || tag.Length > MAX_TAG)
            return -1;

        foreach (char c in tag)
        {
            if (c < '0' || c > '9')
                return -1;
        }

        int seats;
        if (!int.TryParse(tag, NumberStyles.None, CultureInfo.InvariantCulture, out seats))
            return -1;

        return seats <= 4 ? seats : -1;
    }

    /// <summary>
    /// A lobby host's Steam ID from its owner tag, or 0 when the tag is missing or isn't plain digits that fit
    /// (another machine writes it, so it is never trusted)
    /// </summary>
    public static ulong ParseOwner(string tag)
    {
        if (string.IsNullOrEmpty(tag) || tag.Length > MAX_OWNER_DIGITS)
            return 0;

        foreach (char c in tag)
        {
            if (c < '0' || c > '9')
                return 0;
        }

        ulong owner;
        return ulong.TryParse(tag, NumberStyles.None, CultureInfo.InvariantCulture, out owner) ? owner : 0;
    }

    /// <summary>
    /// Whether a lobby's matchmaking tag marks it open to anyone
    /// </summary>
    public static bool IsOpen(string mmTag)
    {
        return mmTag == MM_ON;
    }

    /// <summary>
    /// The lobbies worth joining, fullest first (then lowest id): this game and build, open to anyone, with room for
    /// the seats needed, and not this machine's own. Only the first MAX_RESULTS found are looked at
    /// </summary>
    public static List<Candidate> Candidates(
        IEnumerable<(ulong lobby, ulong owner, string game, string build, string mm, string open)> found,
        string myBuild, ulong ownLobby, int seatsNeeded)
    {
        List<Candidate> result = new List<Candidate>();
        if (found == null)
            return result;

        int looked = 0;
        foreach (var f in found)
        {
            if (looked++ >= MAX_RESULTS)
                break;

            if (f.lobby == 0 || f.lobby == ownLobby)
                continue;
            if (f.game != LobbyRules.GAME || f.build != myBuild || !IsOpen(f.mm))
                continue;

            int seats = ParseOpenSeats(f.open);
            if (seats < 0 || seats < seatsNeeded)
                continue;

            result.Add(new Candidate { Lobby = f.lobby, Owner = f.owner, OpenSeats = seats });
        }

        result.Sort((a, b) =>
        {
            int bySeats = a.OpenSeats.CompareTo(b.OpenSeats);
            return bySeats != 0 ? bySeats : a.Lobby.CompareTo(b.Lobby);
        });
        return result;
    }

    /// <summary>The lobby tag where the host publishes its Steam ping location, so searchers can tell how far it is</summary>
    public const string LOCATION_KEY = "loc";
    /// <summary>How far a lobby may be, as Steam estimates the round trip, in milliseconds</summary>
    public const int MAX_PING = 200;
    /// <summary>The longest location tag kept (Steam's ping locations are about 100 characters)</summary>
    /// <summary>How often a host refreshes its location tag once Steam knows it, in seconds</summary>
    public const double LOCATION_EVERY = 60.0;
    public const int MAX_LOCATION = 1024; // Steam's own most (k_cchMaxSteamNetworkingPingLocationString): never cut mid-entry

    /// <summary>
    /// Nearby lobbies only: those Steam estimates further than MAX_PING away go, the rest keep their order (fullest
    /// first). One whose distance can't be told (no tag: an older build, or no estimate yet) stays. When every lobby is far
    /// (quiet hours), all are kept, nearest first, rather than finding nothing
    /// </summary>
    public static List<Candidate> ByDistance(List<Candidate> candidates, Func<ulong, int> pingOf)
    {
        List<Candidate> near = candidates.FindAll(c => { int ms = pingOf(c.Lobby); return ms < 0 || ms <= MAX_PING; });
        if (near.Count > 0 || candidates.Count == 0)
            return near;

        // Each measured once; ties keep the fullest-first order
        List<(Candidate lobby, int ping, int order)> measured = new List<(Candidate, int, int)>();
        for (int i = 0; i < candidates.Count; i++)
            measured.Add((candidates[i], pingOf(candidates[i].Lobby), i));
        measured.Sort((a, b) => a.ping != b.ping ? a.ping.CompareTo(b.ping) : a.order.CompareTo(b.order));
        return measured.ConvertAll(m => m.lobby);
    }

    /// <summary>A ping location as the lobby tag carries it</summary>
    public static string LocationTag(string location)
    {
        if (string.IsNullOrEmpty(location))
            return "";
        return location.Length > MAX_LOCATION ? location.Substring(0, MAX_LOCATION) : location;
    }

    /// <summary>
    /// Whether a lone Fill host may join another lone host's lobby: only the higher Steam ID yields, so two hosts never join
    /// each other. An unknown owner (0: no readable owner tag) is never yielded to
    /// </summary>
    public static bool MayYieldTo(ulong me, ulong otherOwner)
    {
        return otherOwner != 0 && me > otherOwner;
    }

    /// <summary>
    /// Whether an open lobby's quiet search moves its players into a found one: the smaller side always moves, so a lone
    /// host joins any lobby with company (playtest, 2026-12-12: a lone host with the lowest
    /// Steam ID sat alone beside a lobby of two for good, and two open pairs never merged). Two sides the same size leave
    /// it to MayYieldTo, so only one of them moves
    /// </summary>
    /// <param name="mySeats">The seats taken in this machine's lobby</param>
    /// <param name="theirSeats">The seats taken in the found lobby (from its open tag, or its members when more)</param>
    public static bool ShouldMove(int mySeats, ulong me, int theirSeats, ulong theirOwner)
    {
        if (theirSeats > mySeats)
            return true;
        return theirSeats == mySeats && MayYieldTo(me, theirOwner);
    }

    /// <summary>
    /// The seats a found lobby has taken: its open tag's count, or its Steam members when there are more (players still
    /// connecting, or a tag not caught up yet)
    /// </summary>
    public static int SeatsTaken(int openSeats, int members)
    {
        return Math.Max(Constants.MAX_PLAYERS - openSeats, members);
    }

    /// <summary>
    /// The seats an entered lobby has free now: its open tag, less any Steam members beyond the seats it shows taken
    /// (players still connecting). -1 when the tag is missing or unreadable
    /// </summary>
    public static int FreeSeatsNow(string openTag, int members)
    {
        int open = ParseOpenSeats(openTag);
        if (open < 0)
            return -1;
        // The members besides the one asking: this machine has entered the lobby to look
        int others = Math.Max(0, members - 1);
        return Math.Max(0, Math.Min(open, Constants.MAX_PLAYERS - others));
    }

    /// <summary>
    /// The lobby tag a host moving its party writes into its own lobby: the lobby id its friends follow it into (empty
    /// when no move is under way)
    /// </summary>
    public const string MOVE_KEY = "move";

    /// <summary>The lobby id in a move tag, or 0 when it's empty or isn't plain digits that fit (never trusted)</summary>
    public static ulong ParseMove(string tag)
    {
        return ParseOwner(tag);
    }

    /// <summary>
    /// How long a lobby that couldn't be entered or joined (or that turned this machine away) is skipped by later searches,
    /// in seconds, once it has failed twice. A lobby that banned this player is skipped for the session (playtest,
    /// 2026-12-12: a crashed host's lobby, still listed, drew every search again and again)
    /// </summary>
    public const double FORGET_FAILED = 120.0;

    /// <summary>
    /// How long a lobby that failed once is skipped, in seconds: long enough that the quiet search again (every RESEARCH)
    /// passes it once, short enough that a host whose relay failed just once isn't kept from the lone host it must join
    /// (only the higher Steam ID moves) for long
    /// </summary>
    public const double FORGET_FAILED_ONCE = 30.0;

    /// <summary>Whether a remembered failure still keeps a lobby out of a search: FORGET_FAILED_ONCE after its first, FORGET_FAILED after more</summary>
    public static bool StillAvoided(double failedAt, int failures, double now)
    {
        if (double.IsNaN(failedAt) || failures <= 0)
            return false;
        return now - failedAt < (failures == 1 ? FORGET_FAILED_ONCE : FORGET_FAILED);
    }

    /// <summary>
    /// Whether an open lobby's host searches quietly for a lobby to move its party into: only a party small enough to be
    /// the smaller side somewhere (half the seats or fewer), and only once everyone in its Steam lobby has connected (so a
    /// friend still connecting isn't left behind)
    /// </summary>
    public static bool PartyMaySearch(int partySeats, int members, int machines)
    {
        return partySeats >= 1 && partySeats * 2 <= Constants.MAX_PLAYERS && members <= machines;
    }

    /// <summary>The player's party is moving with its host into another open lobby</summary>
    public static string PARTY_MOVE => Loc.Get("matchmaking.partymove");

    /// <summary>
    /// When an open lobby starts by itself: AUTO_START after its count began (AutoStartClock: a machine's first seat in
    /// the session, or the count beginning)
    /// </summary>
    public static double AutoStartAt(double countFrom)
    {
        return countFrom + AutoStartSeconds;
    }

    /// <summary>
    /// Seconds until an open lobby starts, 0 to AUTO_START; 0 when no start is set or the time is nonsense
    /// </summary>
    public static float AutoStartRemaining(double at, double now)
    {
        if (at == 0 || double.IsNaN(at) || double.IsInfinity(at))
            return 0;

        double left = at - now;
        if (double.IsNaN(left) || left < 0)
            return 0;

        double most = AutoStartSeconds;
        return (float)(left > most ? most : left);
    }

    /// <summary>
    /// The lobby's status line: searching, friends only, the seconds to the start, the nudge to vote, or how many seats
    /// are taken
    /// </summary>
    public static string StatusLine(bool filling, bool searching, float autoStartRemaining, int seatsTaken, bool nudge)
    {
        if (searching)
            return SEARCHING;
        if (!filling)
            return FRIENDS_ONLY;
        if (autoStartRemaining > 0)
            return Loc.Get("matchmaking.startsin", ((int)System.Math.Ceiling(autoStartRemaining)).ToString(CultureInfo.InvariantCulture));
        if (nudge)
            return Loc.Get("matchmaking.nudge");
        return Loc.Get("matchmaking.looking", seatsTaken.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Whether a vote to start has passed: at least two seats taken and more than half of them voting
    /// </summary>
    public static bool VotePassed(int votes, int seatsTaken)
    {
        return seatsTaken >= 2 && votes * 2 > seatsTaken;
    }

    /// <summary>
    /// Whether a queue lobby's start countdown runs: the lobby is full, or the vote to start has passed
    /// </summary>
    public static bool QueueCounting(int seatsTaken, int votes)
    {
        return seatsTaken >= Constants.MAX_PLAYERS || VotePassed(votes, seatsTaken);
    }

    /// <summary>
    /// Whether to nudge the players to vote: a vote could pass (2 seats or more), nobody new has sat down for NUDGE_AFTER
    /// seconds and no countdown runs. lastArrivalAt is when the latest machine took its first seat, or the queue opened
    /// (NaN = nobody yet; an infinity, which a host could send, counts as none)
    /// </summary>
    public static bool ShowNudge(double lastArrivalAt, double now, bool counting, int seatsTaken)
    {
        if (counting || seatsTaken < 2 || double.IsNaN(lastArrivalAt) || double.IsInfinity(lastArrivalAt))
            return false;
        return now - lastArrivalAt >= NUDGE_AFTER;
    }

    /// <summary>The Find prompt: what pressing it does, so stop when already looking</summary>
    public static string FindPrompt(bool looking)
    {
        return Loc.Get(looking ? "matchmaking.stoplooking" : "matchmaking.findplayers");
    }

    /// <summary>The vote prompt: what pressing it does, with the votes so far out of the seats taken</summary>
    public static string VotePrompt(bool voted, int votes, int seatsTaken)
    {
        return Loc.Get(voted ? "matchmaking.unvote" : "matchmaking.vote",
            votes.ToString(CultureInfo.InvariantCulture), seatsTaken.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Whether a search may run now: the first one always, then one every SEARCH_GAP seconds
    /// </summary>
    public static bool SearchAllowed(double lastSearchAt, double now)
    {
        return double.IsNegativeInfinity(lastSearchAt) || now - lastSearchAt >= SEARCH_GAP;
    }
}
