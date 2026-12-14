using UnityEngine;

/// <summary>
/// The entrance a player's ghost makes when the lobby opens from the title screen (Local Play's player select, Dispatch):
/// the Materialise a joining player gets, played for each local player already there once the screen can be seen.
/// Pure rules; PlayerEmotes plays it. Not after a match (the lobby comes back with its players, not from the title screen)
/// </summary>
public static class LobbyEntranceRules
{
    /// <summary>Seconds after the lobby shows before the first ghost's entrance starts</summary>
    public const float LEAD = 0.15f;

    /// <summary>Seconds between one seat's entrance and the next's</summary>
    public const float STAGGER = 0.3f;

    /// <summary>Whether a switch of state opens the lobby from the title screen: its players enter</summary>
    public static bool Enters(GameState from, GameState to)
    {
        return from == GameState.Menu && to == GameState.PlayerSelect;
    }

    /// <summary>Seconds after the lobby shows that a seat's ghost enters (a seat of -1 is the first's)</summary>
    public static float Delay(int seat)
    {
        return LEAD + Mathf.Max(0, seat) * STAGGER;
    }

    /// <summary>
    /// Whether the lobby can be seen yet: Dispatch's board once its room is up and its backdrop gone, Local Play's player
    /// select once its fade-in (ScreenFade) is over
    /// </summary>
    public static bool Visible(bool boardShowing, bool boardRevealed, float secondsInLobby)
    {
        return boardShowing ? boardRevealed : secondsInLobby >= ScreenFade.SECONDS;
    }
}
