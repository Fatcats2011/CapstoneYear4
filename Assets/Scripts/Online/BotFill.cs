/// <summary>
/// Online bots: how many CPU drivers an online match starts with. Empty seats fill up to the full four unless the
/// host's match rules turned Bots off, or the match comes from the matchmaking queue (On). A local match fills the same
/// way (LocalBots). See docs/superpowers/specs/2026-10-28-online-bots-design.md
/// </summary>
public static class BotFill
{
    /// <summary>
    /// How many bots to add as the match starts
    /// </summary>
    /// <param name="seated">The human players seated</param>
    /// <param name="botsOn">The match's Bots rule</param>
    public static int Needed(int seated, bool botsOn)
    {
        if (!botsOn || seated < 1)
            return 0;

        int empty = Constants.MAX_PLAYERS - seated;
        return empty < 0 ? 0 : empty;
    }

    /// <summary>The fewest people a public lobby (the matchmaking queue) starts a match with: no bots fill it, so one alone is no match</summary>
    public const int MIN_QUEUE_PEOPLE = 2;

    /// <summary>
    /// Whether player select may count down to a match, or go on counting: everyone seated is ready, and a public lobby
    /// still has two people (the other leaving after the queue's countdown readied everyone must not start a match alone)
    /// </summary>
    /// <param name="ready">Seats ready</param>
    /// <param name="seated">Seats taken, bots included</param>
    /// <param name="people">Seats taken by people (no bots)</param>
    /// <param name="queue">The lobby is public (OrderManager.PublicLobby), online</param>
    public static bool MayStart(int ready, int seated, int people, bool queue)
    {
        if (seated < 1 || ready < seated)
            return false;
        return !queue || people >= MIN_QUEUE_PEOPLE;
    }

    /// <summary>
    /// Whether a starting online match fills its empty seats with bots: the session fills them (Online Play) and the
    /// match's Bots rule is on, but never for a match from a public lobby (the matchmaking queue), which plays short-handed.
    /// Only the host adds bots, so this is the one place it's decided
    /// </summary>
    /// <param name="sessionFills">OnlineSession.FillsWithBots</param>
    /// <param name="rulesBots">The match's Bots rule</param>
    /// <param name="queue">The lobby is public (open to anyone, or searching): OrderManager.PublicLobby</param>
    public static bool On(bool sessionFills, bool rulesBots, bool queue)
    {
        return sessionFills && rulesBots && !queue;
    }
}
