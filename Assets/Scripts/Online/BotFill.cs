/// <summary>
/// Online bots: how many CPU drivers an online match starts with. Empty seats fill up to the full four unless the
/// host's match rules turned Bots off, or the match comes from the matchmaking queue (On). See docs/superpowers/specs/2026-10-28-online-bots-design.md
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
