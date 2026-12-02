using System.Diagnostics;
using System.Globalization;
using UnityEngine;

/// <summary>
/// A CPU driver's round, counted for the log (BotDriver writes the line as the round ends), so a playtest can check the
/// personalities really play apart: steal tries and steals, pickups, the average value taken and how far it went for it
/// </summary>
public class BotStats
{
    int stealTries, steals, pickups;
    float totalValue, totalPickupDistance;
    // How it drove (the bot bench reads these): frames driven, by the planner, handed to the old block for a target, and
    // where the planner was wanted but the old block drove (every plan ruled out, or off the road); plans, those that
    // found nothing, and their time in Stopwatch ticks
    int frames, plannerFrames, targetFrames, fallbackFrames, plans, failedPlans;
    long planTicks;

    /// <summary>It boosted into a victim</summary>
    public void Tried()
    {
        stealTries++;
    }

    /// <summary>It took an order off a victim</summary>
    public void Stole()
    {
        steals++;
    }

    /// <summary>It picked up an order worth this, chosen this far away (metres)</summary>
    public void PickedUp(int worth, float distance)
    {
        pickups++;
        totalValue += worth;
        totalPickupDistance += distance;
    }

    /// <summary>A frame driven: by the planner or not, handed to the old block to slow for a target, and whether the planner
    /// would have driven had it found a plan (on its line, not jumping, not for a target)</summary>
    public void Frame(bool planner, bool forTarget, bool plannerWanted)
    {
        frames++;
        if (planner)
            plannerFrames++;
        else if (forTarget)
            targetFrames++;
        else if (plannerWanted)
            fallbackFrames++;
    }

    /// <summary>A plan made, whether it found one, and how long it took (Stopwatch ticks)</summary>
    public void Planned(bool found, long ticks)
    {
        plans++;
        if (!found)
            failedPlans++;
        planTicks += ticks;
    }

    /// <summary>How the planner drove the round in a line: the shares of frames, the plans and their cost a plan and a frame</summary>
    public string PlannerLine(int seat)
    {
        double ms = planTicks * 1000.0 / Stopwatch.Frequency;
        return string.Format(CultureInfo.InvariantCulture,
            "Bot seat {0} planner: {1} frames, {2:0.0}% planner, {3:0.0}% for a target, {4:0.0}% planner wanted but old block, "
            + "{5} plans, {6:0.0}% found nothing, {7:0.000} ms a plan, {8:0.000} ms a frame",
            seat, frames, Share(plannerFrames, frames), Share(targetFrames, frames), Share(fallbackFrames, frames),
            plans, Share(failedPlans, plans), plans > 0 ? ms / plans : 0.0, frames > 0 ? ms / frames : 0.0);
    }

    static double Share(int part, int whole)
    {
        return whole > 0 ? 100.0 * part / whole : 0.0;
    }

    /// <summary>The round in a line</summary>
    public string Line(BotKind kind, int seat)
    {
        int value = pickups > 0 ? Mathf.RoundToInt(totalValue / pickups) : 0;
        int distance = pickups > 0 ? Mathf.RoundToInt(totalPickupDistance / pickups) : 0;
        return "Bot seat " + seat + " " + kind + ": " + stealTries + " steal tries, " + steals + " steals, " + pickups
            + " pickups, avg value " + value + ", avg pickup " + distance + " m";
    }
}
