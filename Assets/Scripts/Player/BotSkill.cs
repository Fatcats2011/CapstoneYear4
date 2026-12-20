using UnityEngine;

/// <summary>
/// A CPU driver's skill, read from the score gap to the best human.
/// Level or no humans seated: BASE. Ahead of the best human: toward LOW (it eases off). Behind: toward HIGH (it drives sharper).
/// The skill scales cornering speed and how often a bot boosts. Pure: no scene, no state
/// </summary>
public static class BotSkill
{
    /// <summary>The skill with no human to read, or level with the best one</summary>
    public const float BASE = 0.75f;
    /// <summary>The skill of a bot this far ahead of the best human</summary>
    public const float LOW = 0.6f;
    /// <summary>The skill of a bot this far behind the best human</summary>
    public const float HIGH = 0.95f;
    /// <summary>The score gap, in points, at which the skill reaches LOW or HIGH</summary>
    public const int GAP = 200;

    /// <summary>
    /// The skill for a bot scoring myScore against the best human's bestHuman. Without a human seated it is BASE.
    /// Ahead by g: lerps from BASE toward LOW. Behind by g: lerps from BASE toward HIGH. Clamped to the GAP
    /// </summary>
    public static float For(int myScore, int bestHuman, bool anyHuman)
    {
        if (!anyHuman)
            return BASE;

        int diff = myScore - bestHuman;
        if (diff > 0)
            return Mathf.Lerp(BASE, LOW, Mathf.Clamp01(diff / (float)GAP));
        if (diff < 0)
            return Mathf.Lerp(BASE, HIGH, Mathf.Clamp01(-diff / (float)GAP));
        return BASE;
    }

    /// <summary>The speed, in m/s, a bot takes a right angle at: 15 at skill 0, 24 at skill 1 (about the user's sharp-turn speed)</summary>
    public static float CornerSpeed(float skill)
    {
        return Mathf.Lerp(15f, 24f, skill);
    }

    /// <summary>
    /// How long between a bot's own boosts, in seconds: its personality's interval (which sets how the personalities
    /// compare) times BOOST_SPACING_LOW at skill 0 down to BOOST_SPACING_HIGH at skill 1. Fewer, better boosts: the user
    /// boosts about twice a minute, and bots boosting whenever the horn was charged boosted 6.5 times (bench, 2026-12-01)
    /// </summary>
    public static float BoostEvery(float personalityBoostEvery, float skill)
    {
        return personalityBoostEvery * Mathf.Lerp(BOOST_SPACING_LOW, BOOST_SPACING_HIGH, skill);
    }

    /// <summary>How many personality intervals a bot of skill 0, and of skill 1, waits between its own boosts</summary>
    public const float BOOST_SPACING_LOW = 20f, BOOST_SPACING_HIGH = 12f;

    /// <summary>How many personality intervals a Normal bot waits between its own boosts in a game mode (a Hard one waits one):
    /// about 8 to 10 seconds</summary>
    public const float NORMAL_MODE_SPACING = 6.5f;
}
