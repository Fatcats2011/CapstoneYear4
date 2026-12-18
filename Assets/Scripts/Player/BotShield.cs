using System;

/// <summary>
/// A CPU driver's answer to a rival about to hit it: a boost of its own (two boosts only clash, so it keeps what it holds),
/// after a moment to react, and now and then not at all, so a person can still steal from it. One answer a threat: it is
/// over once nobody has threatened for CALM seconds
/// </summary>
public class BotShield
{
    public const float CALM = 1f;

    bool asleep, answered;
    float seen, calm, reaction;

    /// <summary>Whether it has seen the threat and answers it (it swerves, and boosts if it can)</summary>
    public bool Awake { get; private set; }

    /// <summary>Whether a threat is on, or only just over</summary>
    public bool Facing { get; private set; }

    /// <summary>A frame, threatened or not: whether it would boost now. roll gives 0 to 1</summary>
    public bool Tick(bool threatened, BotProfile profile, float dt, Func<float> roll)
    {
        if (!threatened)
        {
            calm += dt;
            if (calm >= CALM)
                Facing = false;
            return Awake = false;
        }
        calm = 0f;
        if (!Facing)
        {
            Facing = true;
            answered = false;
            seen = 0f;
            asleep = roll() < profile.MissChance;
            reaction = profile.ReactLeast + (profile.ReactMost - profile.ReactLeast) * roll();
        }
        seen += dt;
        Awake = !asleep && seen >= reaction;
        return Awake && !answered;
    }

    /// <summary>It boosted: that was its answer to this threat</summary>
    public void Answered()
    {
        answered = true;
    }
}
