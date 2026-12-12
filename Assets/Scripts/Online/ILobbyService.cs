using System;

/// <summary>Why Steam didn't let this machine into a lobby, as far as it says</summary>
public enum LobbyRefusal
{
    /// <summary>No reason known (or it was entered)</summary>
    Unknown,
    /// <summary>The lobby doesn't exist any more</summary>
    Gone,
    /// <summary>Its host closed it: the game left the menus, its match has started (OnlineLobby.ShowState)</summary>
    Closed,
    /// <summary>Its member cap is reached</summary>
    Full,
    /// <summary>This user is banned from it</summary>
    Banned
}

/// <summary>
/// Lobbies where friends meet before an online match: Steam's in the game (SteamLobbyService), a fake in tests. Every
/// answer comes back through an event, maybe much later. See docs/online.md
/// </summary>
public interface ILobbyService
{
    /// <summary>Whether lobbies work here (Steam is running)</summary>
    bool Available { get; }

    /// <summary>Makes a friends-only lobby for maxMembers players. Created follows</summary>
    void Create(int maxMembers);

    /// <summary>The lobby made, or 0 when it couldn't be made</summary>
    event Action<ulong> Created;

    /// <summary>Enters a lobby. Entered follows</summary>
    void Join(ulong lobby);

    /// <summary>A lobby, and whether this machine got in</summary>
    event Action<ulong, bool> Entered;

    /// <summary>The player accepted a friend's invite, or picked "Join Game" in the friends list</summary>
    event Action<ulong> JoinRequested;

    void Leave(ulong lobby);

    void SetData(ulong lobby, string key, string value);

    /// <summary>A lobby's tag, or "" when it's unknown</summary>
    string GetData(ulong lobby, string key);

    /// <summary>Who owns a lobby (a Steam ID), or 0 when it's unknown</summary>
    ulong Owner(ulong lobby);

    /// <summary>
    /// How many Steam users are in a lobby now, connected to its host's session or not (0 when it's unknown): live for a
    /// lobby this machine is in, as the last search saw it for one it found
    /// </summary>
    int MemberCount(ulong lobby);

    /// <summary>Why the last enter of a lobby failed (Unknown when Steam didn't say, or it was entered)</summary>
    LobbyRefusal WhyNotEntered(ulong lobby);

    /// <summary>Whether a Steam user is this player's Steam friend (false without Steam)</summary>
    bool IsFriend(ulong steamId);

    void SetJoinable(ulong lobby, bool joinable);

    /// <summary>This machine's Steam ID, or 0 without Steam</summary>
    ulong Me { get; }

    /// <summary>Makes a lobby public (anyone can find it) when open, friends-only otherwise</summary>
    void SetPublic(ulong lobby, bool open);

    /// <summary>
    /// Looks for public matchmaking lobbies of this build with seatsNeeded free seats. Found follows, with the id this
    /// returns (each search's is one more than the last's), maybe before it returns
    /// </summary>
    int Search(string build, int seatsNeeded);

    /// <summary>
    /// A search's id, and the lobbies it found: at most MatchRules.MAX_RESULTS, empty when none or without Steam. A search
    /// given up on can still answer, late
    /// </summary>
    event Action<int, ulong[]> Found;

    /// <summary>Whether a Steam user (a Steam ID) is in a lobby now. Only members may connect to a host (SteamPeerRules)</summary>
    bool IsMember(ulong lobby, ulong steamId);

    /// <summary>Opens the invite dialog for a lobby. False when it can't open (Steam's overlay is off)</summary>
    bool Invite(ulong lobby);

    /// <summary>This PC's Steam ping location as text, for a lobby tag; "" until Steam knows it (or without Steam)</summary>
    string MyLocation { get; }

    /// <summary>Steam's estimate of the round trip to a ping location (a lobby's tag) in ms, or -1 when it can't tell</summary>
    int PingTo(string location);
}
