using System;

/// <summary>
/// Hot Potato's touches on their way out of the game code (online): this machine's player touched another player,
/// boosting or not, and the host decides whether the potato passes (ModeMatch.Touch). OnlineModes sends a client's to
/// the host and judges the host's own. Offline nothing listens: the authority passes it at once (ModeReferee.Touch)
/// </summary>
public static class PotatoSync
{
    /// <summary>Online: this machine's player (the first seat) touched another player (the second seat)</summary>
    public static event Action<int, int> Asked;

    /// <summary>Online: this machine's player touched another player; the host decides whether the potato passes</summary>
    public static void Ask(int seat, int other)
    {
        Asked?.Invoke(seat, other);
    }

    /// <summary>Forgets every listener (tests)</summary>
    public static void Reset()
    {
        Asked = null;
    }
}
