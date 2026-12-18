using System.Diagnostics;
using System.Globalization;
using UnityEngine;

/// <summary>
/// A CPU driver's round, counted for the log (BotDriver writes the line as the round ends), so a playtest can check the
/// personalities really play apart: steal tries and steals, pickups, the average value taken and how far it went for it
/// </summary>
public class BotStats
{
    int stealTries, steals, pickups, parries, threats;
    float hornless, wet; // seconds it would have parried but for a flat horn, or water ahead
    float totalValue, totalPickupDistance;
    // How it drove (the bot bench reads these): frames driven, by the planner, handed to the old block for a target, and
    // where the planner was wanted but the old block drove (every plan ruled out, or off the road); plans, those that
    // found nothing, and their time in Stopwatch ticks
    int frames, plannerFrames, targetFrames, fallbackFrames, plans, failedPlans;
    long planTicks;
    // Who drove each frame (DriveBy) and how: frames, speed and throttle summed; and the planner's drift decisions
    readonly int[] byFrames = new int[DRIVE_BY.Length];
    readonly float[] bySpeed = new float[DRIVE_BY.Length], byThrottle = new float[DRIVE_BY.Length];
    int driftPlans, driftKept, driftLetGoKeepsRuledOut, driftStarts;
    long candidates, ruledOut;
    readonly int[] letGoBy = new int[4]; // a drift let go with a keep still allowed: by how much the chosen plan beat the best keep
    int passedTargets;
    readonly int[] noPlan = new int[5];

    /// <summary>Why a frame the planner was wanted for had no plan: off the NavMesh, every plan ruled out (open edges and
    /// water), no line ahead to plan along (at its end), in the air with no plan held from the ground, its plan dropped and
    /// waiting for its turn to plan (one bot plans a frame)</summary>
    public enum NoPlanWhy { OffTheNavMesh, AllRuledOut, NoLineAhead, InTheAir, Waiting }

    /// <summary>Who drove a frame, for the bench's breakdown: the planner, the old block for a target, the old block where
    /// the planner found no plan, the old block on the last leg to its target, off its line (no path, or not near it), a
    /// jump, backing out or round, the planner on the last leg to its target</summary>
    public static readonly string[] DRIVE_BY = { "planner", "target", "no plan", "last leg", "off line", "jump", "backing", "planner last leg" };
    /// <summary>DRIVE_BY's index for the planner on the last leg</summary>
    public const int PLANNER_LAST_LEG = 7;

    /// <summary>It boosted into a victim</summary>
    public void Tried()
    {
        stealTries++;
    }

    /// <summary>It boosted against a rival about to hit it (BotShield)</summary>
    public void Parried()
    {
        parries++;
    }

    /// <summary>A frame it would have parried, but its horn was flat or (false) there was water ahead</summary>
    public void Unparried(bool hornFlat)
    {
        if (hornFlat)
            hornless += Time.deltaTime;
        else
            wet += Time.deltaTime;
    }

    /// <summary>A rival came at it while it had something to lose</summary>
    public void Threatened()
    {
        threats++;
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

    /// <summary>Who drove a frame (an index into DRIVE_BY), at what speed (m/s) and throttle (0..1)</summary>
    public void DrivenBy(int who, float speed, float throttle)
    {
        byFrames[who]++;
        bySpeed[who] += speed;
        byThrottle[who] += throttle;
    }

    /// <summary>A plan made while drifting: whether it kept the drift, and if not whether every plan keeping it was ruled
    /// out; or made while not drifting: whether it presses for a drift now</summary>
    public void Decided(bool drifting, bool kept, bool keepsRuledOut, bool startsNow)
    {
        if (drifting)
        {
            driftPlans++;
            if (kept)
                driftKept++;
            else if (keepsRuledOut)
                driftLetGoKeepsRuledOut++;
        }
        else if (startsNow)
            driftStarts++;
    }

    /// <summary>A plan's candidates, and how many of them were ruled out</summary>
    public void Candidates(int rolled, int ruled)
    {
        candidates += rolled;
        ruledOut += ruled;
    }

    /// <summary>A drift let go though a plan keeping it was allowed: by how many metres of score the chosen plan beat it</summary>
    public void LetGoBy(float metres)
    {
        letGoBy[metres < 1f ? 0 : metres < 3f ? 1 : metres < 10f ? 2 : 3]++;
    }

    /// <summary>It came near its target on the last leg and went on away from it without reaching it</summary>
    public void PassedTarget()
    {
        passedTargets++;
    }

    /// <summary>A frame the planner was wanted for but had no plan, and why</summary>
    public void NoPlan(NoPlanWhy why)
    {
        noPlan[(int)why]++;
    }

    /// <summary>Who drove the round in a line: each one's share of frames, average speed and throttle; the drift decisions;
    /// the targets passed without reaching them; and why frames had no plan</summary>
    public string DrivenByLine(int seat)
    {
        var text = new System.Text.StringBuilder("Bot seat " + seat + " driven by:");
        for (int i = 0; i < DRIVE_BY.Length; i++)
            text.AppendFormat(CultureInfo.InvariantCulture, " {0} {1:0.0}% {2:0.0} m/s {3:0}% throttle;", DRIVE_BY[i],
                Share(byFrames[i], frames), byFrames[i] > 0 ? bySpeed[i] / byFrames[i] : 0f, byFrames[i] > 0 ? 100f * byThrottle[i] / byFrames[i] : 0f);
        text.AppendFormat(CultureInfo.InvariantCulture, " drift plans {0}, kept {1}, let go with every keep ruled out {2}, drifts pressed {3}",
            driftPlans, driftKept, driftLetGoKeepsRuledOut, driftStarts);
        text.AppendFormat(CultureInfo.InvariantCulture, "; candidates ruled out {0:0.0}%; let go by <1 m {1}, 1-3 m {2}, 3-10 m {3}, 10+ m {4}",
            candidates > 0 ? 100.0 * ruledOut / candidates : 0.0, letGoBy[0], letGoBy[1], letGoBy[2], letGoBy[3]);
        text.Append("; targets passed without reaching them ").Append(passedTargets);
        text.AppendFormat(CultureInfo.InvariantCulture, "; no plan: off the NavMesh {0}, every plan ruled out {1}, no line ahead {2}, in the air {3}, waiting {4}",
            noPlan[0], noPlan[1], noPlan[2], noPlan[3], noPlan[4]);
        return text.ToString();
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
            + " pickups, avg value " + value + ", avg pickup " + distance + " m"
            + (threats > 0 ? ", " + threats + " threats, " + parries + " parried, " + hornless.ToString("0.0") + " s horn flat, " + wet.ToString("0.0") + " s water ahead" : "");
    }
}
