/// <summary>
/// What the results cards say about a mode: the score each card shows is the stat the mode is won on (money in the
/// delivery modes, the time the crown was held in Kings Crown, points in Infection, the time stayed in in Hot Potato),
/// and only the delivery modes show where money came from
/// </summary>
public static class ResultsScoreRules
{
    /// <summary>Whether the mode is won on money: its cards show dollars and the money breakdown</summary>
    public static bool MoneyWon(GameMode mode)
    {
        return ModeRules.HasDeliveries(mode);
    }

    /// <summary>A score as the mode's cards show it</summary>
    public static string ScoreText(GameMode mode, int points)
    {
        switch (mode)
        {
            case GameMode.KingsCrown:
                return DynamicNumberUI.TimerText(points / TimedModeRules.CROWN_POINTS_PER_SECOND);
            case GameMode.HotPotato:
                return DynamicNumberUI.TimerText(points / TimedModeRules.SURVIVOR_POINTS_PER_SECOND);
            case GameMode.Infection:
                return Loc.Get("results.points", points);
            default:
                return "$" + points;
        }
    }

    /// <summary>The key of the mode's name, the headline over the cards</summary>
    public static string HeadlineKey(GameMode mode)
    {
        return GameModes.Key(mode);
    }
}
