using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// CPU drivers in a local match (playtest, 2026-12-11: "bots are always off in local even if they select them to be
/// on"). With the match rules' Bots on, the seats nobody took fill with CPU drivers as the match scene opens (its opening
/// cutscene, or the golden round's): up to four, as online (BotFill). They have no view, pad or menus, so split-screen
/// stays the people's, and they skip the tutorial (they wait in the city). A rematch keeps them and fills a seat a
/// player left; the menus (player select, the title screen) take them all away again. PlayerInstantiate seats and
/// removes them; this is the rules and each bot's name
/// </summary>
public static class LocalBots
{
    /// <summary>What a state does to the local CPU drivers</summary>
    public enum Step { None, Fill, Clear }

    // Each local bot's name, by seat (the scoreboard and results show it: Scoreboard.ShownName)
    static readonly Dictionary<int, string> names = new Dictionary<int, string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        names.Clear();
    }

    /// <summary>
    /// What a state the game switched to does, offline: the match scene's opening (its cutscene, or the golden round's)
    /// fills the empty seats; the menus clear them. Anything else leaves them
    /// </summary>
    public static Step StepFor(GameState state)
    {
        if (LobbyRules.InTheMenus(state))
            return Step.Clear;
        if (state == GameState.StartingCutscene || state == GameState.GoldenCutscene)
            return Step.Fill;
        return Step.None;
    }

    /// <summary>
    /// How many CPU drivers to add: the empty seats up to four with Bots on (BotFill), less those already in
    /// </summary>
    /// <param name="people">The players here (local, not bots)</param>
    /// <param name="bots">The CPU drivers already seated</param>
    /// <param name="botsOn">The match rules' Bots</param>
    public static int ToAdd(int people, int bots, bool botsOn)
    {
        return Mathf.Max(0, BotFill.Needed(people, botsOn) - bots);
    }

    /// <summary>The first index of a list (count long) nobody uses, or 0 when all are used</summary>
    public static int FirstUnused(int count, ICollection<int> used)
    {
        for (int index = 0; index < count; index++)
        {
            if (!used.Contains(index))
                return index;
        }
        return 0;
    }

    /// <summary>A local bot's name, or null when the seat has no local bot</summary>
    public static string NameOf(int seat)
    {
        return names.TryGetValue(seat, out string name) ? name : null;
    }

    /// <summary>The names local bots go by now</summary>
    public static ICollection<string> Names { get { return names.Values; } }

    internal static void Name(int seat, string name)
    {
        names[seat] = name;
    }

    internal static void Forget(int seat)
    {
        names.Remove(seat);
    }
}
