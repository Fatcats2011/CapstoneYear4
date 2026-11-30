using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One player in an online match, on every machine: their seat, which the host gives, what they picked in player
/// select (ghost colour, hat, ready), which only their own machine may change, and their score, which only the host
/// writes. The host spawns one per machine.
/// OnlineGame shows another machine's player as a scooter, and keeps this machine's player's choices up to date.
/// See docs/online.md
/// </summary>
public class OnlinePlayer : NetworkBehaviour
{
    readonly NetworkVariable<int> seat = new NetworkVariable<int>(-1);
    readonly NetworkVariable<int> colour = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<int> hat = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<bool> ready = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<bool> voted = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<bool> customizing = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<FixedString32Bytes> displayName = new NetworkVariable<FixedString32Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<ulong> steamId = new NetworkVariable<ulong>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<int> score = new NetworkVariable<int>(0);
    readonly NetworkVariable<bool> isBot = new NetworkVariable<bool>(false);

    OnlineSession session;

    /// <summary>Their seat, 0-3: their slot on every machine (-1 until the host gives one)</summary>
    public int Seat { get { return seat.Value; } }

    /// <summary>Their ghost colour: an index into player select's colours</summary>
    public int Colour { get { return colour.Value; } }

    /// <summary>Their hat: an index into player select's hats</summary>
    public int Hat { get { return hat.Value; } }

    /// <summary>Whether they're ready in player select</summary>
    public bool Ready { get { return ready.Value; } }

    /// <summary>
    /// Whether they voted to start an open lobby (the matchmaking queue). Not the same as Ready: a passed vote starts the
    /// countdown, and its end makes everyone ready (OnlineGame)
    /// </summary>
    public bool Voted { get { return voted.Value; } }

    /// <summary>
    /// Whether they have Dispatch's customize pop-up open (X). Every machine shows their colour and hat as they scroll,
    /// but their ghost shows its new look off only as the pop-up closes (OnlineGame, RestyleWatch.Closed)
    /// </summary>
    public bool Customizing { get { return customizing.Value; } }

    /// <summary>Their name (their Steam name, cleaned): "" until they share one. Show it with PlayerNames.Shown</summary>
    public string Name { get { return displayName.Value.ToString(); } }

    /// <summary>Their Steam ID, for their profile picture (0 without Steam). Only their own machine writes it</summary>
    public ulong SteamId { get { return steamId.Value; } }

    /// <summary>Whether this is a CPU driver the host runs (BotFill), rather than a person</summary>
    public bool IsBot { get { return isBot.Value; } }

    /// <summary>Their score in the match, which only the host writes</summary>
    public int Score { get { return score.Value; } }

    public override void OnNetworkSpawn()
    {
        session = NetworkManager.GetComponent<OnlineSession>();

        // The host seats the player as it spawns them: a value set here goes out with the spawn itself
        if (IsServer && session != null)
        {
            seat.Value = session.SpawningSeat;
            isBot.Value = session.SpawningBot;
        }

        DontDestroyOnLoad(gameObject);

        if (session != null)
            session.AddPlayer(this);
    }

    public override void OnNetworkDespawn()
    {
        if (session != null)
            session.RemovePlayer(this);
    }

    /// <summary>
    /// This machine's player: shares what they picked with every machine. Does nothing for another machine's player
    /// </summary>
    public void Share(int chosenColour, int chosenHat, bool isReady)
    {
        if (!IsOwner)
            return;

        if (colour.Value != chosenColour)
            colour.Value = chosenColour;
        if (hat.Value != chosenHat)
            hat.Value = chosenHat;
        if (ready.Value != isReady)
            ready.Value = isReady;
    }

    /// <summary>
    /// This machine's player: shares their vote to start (only a change goes out). Does nothing for another machine's player
    /// </summary>
    public void ShareVote(bool on)
    {
        if (IsOwner && voted.Value != on)
            voted.Value = on;
    }

    /// <summary>
    /// This machine's player: shares whether their customize pop-up is open (only a change goes out: two per X, at most).
    /// Does nothing for another machine's player
    /// </summary>
    public void ShareCustomizing(bool open)
    {
        if (IsOwner && customizing.Value != open)
            customizing.Value = open;
    }

    /// <summary>
    /// This machine's player: shares their name (already cleaned: PlayerNames.Clean) with every machine, when it
    /// changes. Does nothing for another machine's player
    /// </summary>
    public void ShareName(string cleaned)
    {
        if (!IsOwner)
            return;

        FixedString32Bytes value = cleaned;
        if (!displayName.Value.Equals(value))
            displayName.Value = value;
    }

    /// <summary>This machine's player: shares their Steam ID (only a change goes out). Does nothing for another's</summary>
    public void ShareSteamId(ulong id)
    {
        if (IsOwner && steamId.Value != id)
            steamId.Value = id;
    }

    /// <summary>
    /// Host: shares this player's score (only a change goes out). Does nothing on a client
    /// </summary>
    public void ShareScore(int value)
    {
        if (IsServer && score.Value != value)
            score.Value = value;
    }
}
