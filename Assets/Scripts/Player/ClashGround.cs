using UnityEngine;

/// <summary>
/// The ground around a clash, read once, as a round sheet that follows it (ClashRings draws the shockwave on it). Each
/// spoke walks outwards and casts down at every step: it goes up kerbs and slopes, isn't there where the ground drops
/// away (a dock's edge), and ends at a building's wall. Props and scooters don't count: the ring goes under them
/// </summary>
public static class ClashGround
{
    /// <summary>The ring's widest radius, in metres</summary>
    public const float RADIUS = 19f;

    /// <summary>The sheet's points: this many around, this many outwards, and one in the middle</summary>
    public const int SPOKES = 48, STEPS = 24, POINTS = SPOKES * STEPS + 1;

    /// <summary>Ground further below a clash than this is too far down for a ring, in metres</summary>
    public const float REACH = 3f;

    /// <summary>The most the ground can rise or fall from one step (0.8 m) to the next for the ring to follow it, in metres</summary>
    public const float MOST_STEP = 0.7f;

    // The Ground layer. Default only where there is none (moving platforms): tables and crates are on it too
    const int GROUND = 1 << 29, OTHER = 1 << 0;
    const float WALL_CHECK = 0.8f; // how far above the ground a wall is looked for

    static readonly RaycastHit[] hits = new RaycastHit[16];

    /// <summary>
    /// Reads the ground around a spot. The middle comes last; points are relative to it (middle: where it is in the world)
    /// </summary>
    /// <param name="spot">Where the players met (their balls' height)</param>
    /// <param name="points">POINTS long: spoke by spoke, from the middle outwards</param>
    /// <param name="open">1 where the ring can show, 0 past a building's wall, over a drop and on anything too tall to climb</param>
    /// <returns>False when there is no ground within REACH below</returns>
    public static bool Drape(Vector3 spot, Vector3[] points, float[] open, out Vector3 middle)
    {
        middle = spot;
        // Whatever they're on: a moving platform too, over the ground it passes
        if (!Physics.Raycast(spot, Vector3.down, out RaycastHit under, REACH, GROUND | OTHER, QueryTriggerInteraction.Ignore))
            return false;

        float ground = under.point.y;
        middle.y = ground;
        points[POINTS - 1] = Vector3.zero;
        open[POINTS - 1] = 1f;
        for (int spoke = 0; spoke < SPOKES; spoke++)
        {
            float turn = spoke * Mathf.PI * 2f / SPOKES;
            Vector3 way = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
            float wall = ToWall(middle + Vector3.up * WALL_CHECK, way);
            float height = ground;
            for (int step = 0; step < STEPS; step++)
            {
                float reach = RADIUS * (step + 1) / STEPS;
                Vector3 at = middle + way * reach;
                at.y = height + MOST_STEP;
                // Past a planter or a gap it carries on at the height it had; past a wall it doesn't
                bool on = reach < wall && Under(at, MOST_STEP * 2f, out height);
                int i = spoke * STEPS + step;
                points[i] = new Vector3(way.x * reach, height - ground, way.z * reach);
                open[i] = on ? 1f : 0f;
            }
        }
        return true;
    }

    static float ToWall(Vector3 from, Vector3 way)
    {
        float nearest = float.MaxValue;
        int count = Physics.RaycastNonAlloc(from, way, hits, RADIUS, 1 << WallCrossing.LAYER, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance < nearest && WallCrossing.Counts(hits[i].collider))
                nearest = hits[i].distance;
        }
        return nearest;
    }

    // The ground's height below a point. Keeps the height it had when there's none
    static bool Under(Vector3 from, float down, out float height)
    {
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, down, GROUND, QueryTriggerInteraction.Ignore)
            || Physics.Raycast(from, Vector3.down, out hit, down, OTHER, QueryTriggerInteraction.Ignore))
        {
            height = hit.point.y;
            return true;
        }
        height = from.y - MOST_STEP;
        return false;
    }
}
