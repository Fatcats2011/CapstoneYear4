#if !(UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
#define DISABLESTEAMWORKS
#endif

using System;
using System.Collections.Generic;
#if !DISABLESTEAMWORKS
using Steamworks;
#endif

/// <summary>
/// Steam's lobbies (Steamworks.NET): friends-only lobbies with tags, invites through Steam's overlay, and the requests
/// Steam raises when the player accepts an invite or picks "Join Game". Without Steam every call answers at once (no
/// lobby, not entered) and nothing calls Steamworks, which throws without Steam. See docs/online.md
/// </summary>
public class SteamLobbyService : ILobbyService
{
    public event Action<ulong> Created;
    public event Action<ulong, bool> Entered;
    public event Action<ulong> JoinRequested;
    public event Action<int, ulong[]> Found;

    int lastSearch;   // the last search's id
    // Why each lobby's last enter failed, from Steam's answer (playtest, 2026-12-12: an invite into a started match
    // only said the join failed)
    readonly Dictionary<ulong, LobbyRefusal> refusals = new Dictionary<ulong, LobbyRefusal>();

#if !DISABLESTEAMWORKS
    // Each call waits for its own answer, kept here until it comes: a CallResult set again drops the answer it was
    // waiting for, and one that's collected cancels it. A join answers through its call, so the LobbyEnter_t Steam
    // also sends to a lobby's creator never looks like a join
    readonly List<CallResult<LobbyCreated_t>> creates = new List<CallResult<LobbyCreated_t>>();
    readonly List<CallResult<LobbyEnter_t>> joins = new List<CallResult<LobbyEnter_t>>();
    readonly List<CallResult<LobbyMatchList_t>> searches = new List<CallResult<LobbyMatchList_t>>();
    readonly Callback<GameLobbyJoinRequested_t> joinRequested;
#endif

    public SteamLobbyService()
    {
#if !DISABLESTEAMWORKS
        if (Available)
            joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
#endif
    }

    /// <summary>Whether Steam is running</summary>
    public bool Available { get { return SteamManager.Initialized; } }

#if !DISABLESTEAMWORKS
    /// <summary>Whether Steam took a call: one it refuses at once is invalid, and no answer will ever come for it</summary>
    internal static bool Started(SteamAPICall_t call)
    {
        return call != SteamAPICall_t.Invalid;
    }
#endif

    public void Create(int maxMembers)
    {
#if !DISABLESTEAMWORKS
        if (Available)
        {
            SteamAPICall_t made = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, maxMembers);
            if (!Started(made))
            {
                Created?.Invoke(0);
                return;
            }
            CallResult<LobbyCreated_t> call = CallResult<LobbyCreated_t>.Create(OnCreated);
            call.Set(made);
            creates.RemoveAll(Answered);
            creates.Add(call);
            return;
        }
#endif
        Created?.Invoke(0);
    }

    public void Join(ulong lobby)
    {
        // A new try: an earlier refusal from this lobby no longer says why this one fails (a timeout read as a ban)
        refusals.Remove(lobby);
#if !DISABLESTEAMWORKS
        if (Available)
        {
            SteamAPICall_t entering = SteamMatchmaking.JoinLobby(new CSteamID(lobby));
            if (!Started(entering))
            {
                Entered?.Invoke(lobby, false);
                return;
            }
            CallResult<LobbyEnter_t> call = CallResult<LobbyEnter_t>.Create(
                delegate (LobbyEnter_t result, bool ioFailure) { OnEntered(lobby, result, ioFailure); });
            call.Set(entering);
            joins.RemoveAll(Answered);
            joins.Add(call);
            return;
        }
#endif
        Entered?.Invoke(lobby, false);
    }

    public void Leave(ulong lobby)
    {
#if !DISABLESTEAMWORKS
        if (Available)
            SteamMatchmaking.LeaveLobby(new CSteamID(lobby));
#endif
    }

    public void SetData(ulong lobby, string key, string value)
    {
#if !DISABLESTEAMWORKS
        if (Available)
            SteamMatchmaking.SetLobbyData(new CSteamID(lobby), key, value);
#endif
    }

    public string GetData(ulong lobby, string key)
    {
#if !DISABLESTEAMWORKS
        if (Available)
            return SteamMatchmaking.GetLobbyData(new CSteamID(lobby), key);
#endif
        return "";
    }

    public ulong Owner(ulong lobby)
    {
#if !DISABLESTEAMWORKS
        if (Available)
            return SteamMatchmaking.GetLobbyOwner(new CSteamID(lobby)).m_SteamID;
#endif
        return 0;
    }

    /// <summary>
    /// Steam users in a lobby now (0 without Steam): exact for a lobby this machine is in, Steam's last word for one a
    /// search found
    /// </summary>
    public int MemberCount(ulong lobby)
    {
#if !DISABLESTEAMWORKS
        if (Available && lobby != 0)
            return Math.Max(0, SteamMatchmaking.GetNumLobbyMembers(new CSteamID(lobby)));
#endif
        return 0;
    }

    public LobbyRefusal WhyNotEntered(ulong lobby)
    {
        LobbyRefusal why;
        return refusals.TryGetValue(lobby, out why) ? why : LobbyRefusal.Unknown;
    }

    /// <summary>Whether a Steam user is this player's friend (false without Steam)</summary>
    public bool IsFriend(ulong steamId)
    {
#if !DISABLESTEAMWORKS
        if (Available && steamId != 0)
            return SteamFriends.HasFriend(new CSteamID(steamId), EFriendFlags.k_EFriendFlagImmediate);
#endif
        return false;
    }

    /// <summary>Whether a Steam user is in a lobby now (false without Steam)</summary>
    public bool IsMember(ulong lobby, ulong steamId)
    {
#if !DISABLESTEAMWORKS
        if (Available && lobby != 0)
        {
            CSteamID id = new CSteamID(lobby);
            int count = SteamMatchmaking.GetNumLobbyMembers(id);
            for (int i = 0; i < count; i++)
            {
                if (SteamMatchmaking.GetLobbyMemberByIndex(id, i).m_SteamID == steamId)
                    return true;
            }
        }
#endif
        return false;
    }

    public void SetJoinable(ulong lobby, bool joinable)
    {
#if !DISABLESTEAMWORKS
        if (Available)
            SteamMatchmaking.SetLobbyJoinable(new CSteamID(lobby), joinable);
#endif
    }

    /// <summary>This machine's Steam ID (0 without Steam)</summary>
    public ulong Me
    {
        get
        {
#if !DISABLESTEAMWORKS
            if (Available)
                return SteamUser.GetSteamID().m_SteamID;
#endif
            return 0;
        }
    }

    public void SetPublic(ulong lobby, bool open)
    {
#if !DISABLESTEAMWORKS
        if (Available)
            SteamMatchmaking.SetLobbyType(new CSteamID(lobby),
                open ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypeFriendsOnly);
#endif
    }

    /// <summary>
    /// Each search answers with its own id: one Steam answers late, after a newer search, is told apart by it
    /// </summary>
    public int Search(string build, int seatsNeeded)
    {
        int search = ++lastSearch;
#if !DISABLESTEAMWORKS
        if (Available)
        {
            SteamMatchmaking.AddRequestLobbyListStringFilter(LobbyRules.GAME_KEY, LobbyRules.GAME,
                ELobbyComparison.k_ELobbyComparisonEqual);
            // The build isn't filtered here: MatchRules.Candidates keeps only this build's, and a search that finds open
            // matches on another build tells the player (MatchRules.OTHER_BUILD) instead of finding nothing in silence
            SteamMatchmaking.AddRequestLobbyListStringFilter(MatchRules.MM_KEY, MatchRules.MM_ON,
                ELobbyComparison.k_ELobbyComparisonEqual);
            // The free seats aren't filtered here either: MatchRules.Candidates reads the open tag itself, so a numerical
            // filter whose direction Steam's docs leave unclear can't hide every open lobby (playtest, 2026-12-11)
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(MatchRules.MAX_RESULTS);
            // Far, not Default (same or next region only): MatchRules.ByDistance already keeps the near ones by ping, and
            // takes a far one only when nothing near is open
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterFar);
            SteamAPICall_t asked = SteamMatchmaking.RequestLobbyList();
            if (!Started(asked))
            {
                Found?.Invoke(search, new ulong[0]);
                return search;
            }
            CallResult<LobbyMatchList_t> call = CallResult<LobbyMatchList_t>.Create(
                delegate (LobbyMatchList_t result, bool ioFailure) { OnFound(search, result, ioFailure); });
            call.Set(asked);
            searches.RemoveAll(Answered);
            searches.Add(call);
            return search;
        }
#endif
        Found?.Invoke(search, new ulong[0]);
        return search;
    }

    public string MyLocation
    {
        get
        {
#if !DISABLESTEAMWORKS
            if (Available && SteamNetworkingUtils.GetLocalPingLocation(out SteamNetworkPingLocation_t location) >= 0)
            {
                SteamNetworkingUtils.ConvertPingLocationToString(ref location, out string text, MatchRules.MAX_LOCATION);
                return MatchRules.LocationTag(text);
            }
#endif
            return "";
        }
    }

    public int PingTo(string location)
    {
#if !DISABLESTEAMWORKS
        if (Available && !string.IsNullOrEmpty(location) && SteamNetworkingUtils.ParsePingLocationString(location, out SteamNetworkPingLocation_t remote))
        {
            int ms = SteamNetworkingUtils.EstimatePingTimeFromLocalHost(ref remote);
            return ms >= 0 ? ms : -1;
        }
#endif
        return -1;
    }

    public bool Invite(ulong lobby)
    {
#if !DISABLESTEAMWORKS
        if (Available && SteamUtils.IsOverlayEnabled())
        {
            SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(lobby));
            return true;
        }
#endif
        return false;
    }

#if !DISABLESTEAMWORKS
    void OnCreated(LobbyCreated_t result, bool ioFailure)
    {
        bool made = !ioFailure && result.m_eResult == EResult.k_EResultOK;
        Created?.Invoke(made ? result.m_ulSteamIDLobby : 0);
    }

    void OnEntered(ulong lobby, LobbyEnter_t result, bool ioFailure)
    {
        bool entered = !ioFailure
            && result.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
        refusals[lobby] = entered || ioFailure ? LobbyRefusal.Unknown : Refusal(result.m_EChatRoomEnterResponse);
        Entered?.Invoke(lobby, entered);
    }

    /// <summary>What Steam's answer to an enter says about why it failed</summary>
    internal static LobbyRefusal Refusal(uint response)
    {
        switch ((EChatRoomEnterResponse)response)
        {
            case EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist:
                return LobbyRefusal.Gone;
            // A lobby its host made unjoinable (SetLobbyJoinable false: its match has started). To confirm on real Steam
            // that this is the answer for it
            case EChatRoomEnterResponse.k_EChatRoomEnterResponseNotAllowed:
                return LobbyRefusal.Closed;
            case EChatRoomEnterResponse.k_EChatRoomEnterResponseFull:
                return LobbyRefusal.Full;
            case EChatRoomEnterResponse.k_EChatRoomEnterResponseBanned:
            case EChatRoomEnterResponse.k_EChatRoomEnterResponseCommunityBan:
                return LobbyRefusal.Banned;
            default:
                return LobbyRefusal.Unknown;
        }
    }

    void OnFound(int search, LobbyMatchList_t result, bool ioFailure)
    {
        int count = ioFailure ? 0 : (int)Math.Min(result.m_nLobbiesMatching, (uint)MatchRules.MAX_RESULTS);
        ulong[] lobbies = new ulong[count];
        for (int i = 0; i < count; i++)
            lobbies[i] = SteamMatchmaking.GetLobbyByIndex(i).m_SteamID;
        Found?.Invoke(search, lobbies);
    }

    void OnJoinRequested(GameLobbyJoinRequested_t request)
    {
        JoinRequested?.Invoke(request.m_steamIDLobby.m_SteamID);
    }

    static bool Answered<T>(CallResult<T> call)
    {
        return !call.IsActive();
    }
#endif
}
