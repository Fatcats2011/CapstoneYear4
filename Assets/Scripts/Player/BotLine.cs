using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The racing line a CPU driver follows: the corners of its NavMesh path pulled in off the corners and smoothed into a
/// curve, with a look-ahead point on it, the speed its bends allow and room to pass a rival. Pure: the driver feeds it
/// the scene (and the NavMesh check for OnRoad)
/// </summary>
public static class BotLine
{
    /// <summary>How far (metres) each interior corner is moved off the path, to the outside of its turn, away from the side the path turns towards</summary>
    public const float KEEP_OFF = 3f;
    /// <summary>The spacing (metres) of the line's points</summary>
    public const float SAMPLE = 2f;
    /// <summary>The furthest it looks ahead, in metres</summary>
    public const float MAX_LOOK = 40f;
    /// <summary>The stretch of line (metres) a bend's heading change is measured across</summary>
    public const float BEND_WINDOW = 8f;
    /// <summary>How far ahead (metres) it considers bends to brake for</summary>
    public const float BRAKE_SPAN = 60f;

    /// <summary>How long (seconds) it takes to blend back on to the line after a bump, a spin-out or a respawn</summary>
    public const float REJOIN_SECONDS = 1f;

    const int SEARCH_AHEAD = 30;
    const float OFFSET_RATE = 4f, PASS_SIDE = 3f, PASS_WIDTH = 2.5f;

    /// <summary>
    /// Fills line from the path corners: each interior corner moved KEEP_OFF along the outer bisector of its turn (a
    /// path's corners already hug the inside edge), ends unchanged, then a centripetal Catmull-Rom through them sampled every SAMPLE metres
    /// </summary>
    public static void Build(IReadOnlyList<Vector3> corners, List<Vector3> line)
    {
        line.Clear();
        int n = corners.Count;
        if (n == 0)
            return;
        if (n == 1)
        {
            line.Add(corners[0]);
            return;
        }

        Vector3[] pts = new Vector3[n];
        pts[0] = corners[0];
        pts[n - 1] = corners[n - 1];
        for (int i = 1; i < n - 1; i++)
        {
            Vector3 intoRaw = Flat(corners[i] - corners[i - 1]), outRaw = Flat(corners[i + 1] - corners[i]);
            pts[i] = corners[i];
            if (intoRaw.sqrMagnitude < 1e-6f || outRaw.sqrMagnitude < 1e-6f)
                continue;
            // |outside| is 2 sin(turn / 2): nothing for a straight run, the full KEEP_OFF from about 60 degrees
            Vector3 outside = intoRaw.normalized - outRaw.normalized;
            pts[i] = corners[i] + outside.normalized * (KEEP_OFF * Mathf.Min(1f, outside.magnitude));
        }

        if (n == 2)
        {
            int steps2 = Mathf.Max(1, Mathf.CeilToInt((pts[1] - pts[0]).magnitude / SAMPLE));
            for (int s = 0; s <= steps2; s++)
                line.Add(Vector3.Lerp(pts[0], pts[1], (float)s / steps2));
            return;
        }

        line.Add(pts[0]);
        for (int i = 0; i < n - 1; i++)
        {
            Vector3 p0 = i > 0 ? pts[i - 1] : pts[i] * 2f - pts[i + 1];
            Vector3 p1 = pts[i], p2 = pts[i + 1];
            Vector3 p3 = i + 2 < n ? pts[i + 2] : pts[i + 1] * 2f - pts[i];
            int steps = Mathf.Max(1, Mathf.CeilToInt((p2 - p1).magnitude / SAMPLE));
            for (int s = 1; s <= steps; s++)
                line.Add(s == steps ? p2 : CatmullRom(p0, p1, p2, p3, (float)s / steps));
        }
    }

    /// <summary>Whether the line stays on the road: clear(a, b) holds for every consecutive pair of points</summary>
    public static bool OnRoad(IReadOnlyList<Vector3> line, Func<Vector3, Vector3, bool> clear)
    {
        for (int i = 1; i < line.Count; i++)
            if (!clear(line[i - 1], line[i]))
                return false;
        return true;
    }

    /// <summary>The index of the line point nearest the position on the ground, from two before from to 30 after it; -1 with no line</summary>
    public static int Nearest(IReadOnlyList<Vector3> line, Vector3 position, int from)
    {
        if (line.Count == 0)
            return -1;
        int start = Mathf.Clamp(from - 2, 0, line.Count - 1);
        int end = Mathf.Min(line.Count - 1, Mathf.Max(from, start) + SEARCH_AHEAD);
        int best = start;
        float bestDistance = float.MaxValue;
        for (int i = start; i <= end; i++)
        {
            float d = Flat(line[i] - position).sqrMagnitude;
            if (d < bestDistance)
            {
                best = i;
                bestDistance = d;
            }
        }
        return best;
    }

    /// <summary>The point this far (metres) along the line from the nearest point; the last point past the end</summary>
    public static Vector3 LookAhead(IReadOnlyList<Vector3> line, int nearest, float distance)
    {
        if (line.Count == 0)
            return Vector3.zero;
        int i = Mathf.Clamp(nearest, 0, line.Count - 1);
        float left = Mathf.Max(distance, 0f);
        while (i < line.Count - 1)
        {
            float segment = Flat(line[i + 1] - line[i]).magnitude;
            if (segment >= left)
                return segment <= 0f ? line[i + 1] : Vector3.Lerp(line[i], line[i + 1], left / segment);
            left -= segment;
            i++;
        }
        return line[line.Count - 1];
    }

    /// <summary>How far ahead (metres) to aim: further with speed and skill (0 to 1), up to MAX_LOOK</summary>
    public static float LookDistance(float speed, float skill)
    {
        return Mathf.Min(MAX_LOOK, Mathf.Lerp(6f, 10f, skill) + Mathf.Max(speed, 0f) * Mathf.Lerp(0.35f, 0.6f, skill));
    }

    /// <summary>
    /// The fastest it should go (m/s) for the bends within BRAKE_SPAN metres ahead: the lowest BotBrain.SpeedFor over
    /// them, a bend's turn being the heading change across BEND_WINDOW metres centred on it. Infinity with no bend
    /// </summary>
    public static float BendSpeed(IReadOnlyList<Vector3> line, int nearest, float cornerSpeed)
    {
        float limit = float.PositiveInfinity;
        if (line.Count < 3)
            return limit;
        for (float d = 0f; d <= BRAKE_SPAN; d += SAMPLE)
        {
            float turn = TurnAt(line, nearest, d);
            if (turn >= 0f)
                limit = Mathf.Min(limit, BotBrain.SpeedFor(d, turn, cornerSpeed));
        }
        return limit;
    }

    /// <summary>BendSpeed with the speed a bend can be entered at (m/s) taken from a function of its turn (degrees), such as BotBends.SpeedAt</summary>
    public static float BendSpeed(IReadOnlyList<Vector3> line, int nearest, Func<float, float> speedAtBend)
    {
        float limit = float.PositiveInfinity;
        if (line.Count < 3)
            return limit;
        for (float d = 0f; d <= BRAKE_SPAN; d += SAMPLE)
        {
            float turn = TurnAt(line, nearest, d);
            if (turn >= 0f)
                limit = Mathf.Min(limit, BotBrain.SpeedFor(d, turn, speedAtBend));
        }
        return limit;
    }

    // The heading change (degrees) across BEND_WINDOW metres centred d metres ahead; -1 where the line has no length to measure
    static float TurnAt(IReadOnlyList<Vector3> line, int nearest, float d)
    {
        float half = BEND_WINDOW * 0.5f;
        Vector3 before = LookAhead(line, nearest, Mathf.Max(d - half, 0f));
        Vector3 at = LookAhead(line, nearest, d);
        Vector3 after = LookAhead(line, nearest, d + half);
        Vector3 headIn = Flat(at - before), headOut = Flat(after - at);
        if (headIn.sqrMagnitude < 1e-6f || headOut.sqrMagnitude < 1e-6f)
            return -1f;
        return Vector3.Angle(headIn, headOut);
    }

    /// <summary>How much of its aim comes from the line (0 to 1), this long (seconds) after it was knocked off it: none at once, all after REJOIN_SECONDS</summary>
    public static float RejoinWeight(float sinceUpset)
    {
        return Mathf.Clamp01(sinceUpset / REJOIN_SECONDS);
    }

    /// <summary>
    /// The same, but facing more than 90 degrees from the line's heading where it is nearest (spun round, say), straight on
    /// leads away from the line: then all of its aim comes from the line at once. Height ignored
    /// </summary>
    public static float RejoinWeight(float sinceUpset, Vector3 forward, Vector3 lineHeading)
    {
        forward.y = 0f;
        lineHeading.y = 0f;
        if (forward.sqrMagnitude > 1e-6f && lineHeading.sqrMagnitude > 1e-6f && Vector3.Dot(forward, lineHeading) < 0f)
            return 1f;
        return RejoinWeight(sinceUpset);
    }

    /// <summary>Eases a sideways offset (metres) towards the one wanted, at 4 m/s</summary>
    public static float Offset(float current, float wanted, float dt)
    {
        return Mathf.MoveTowards(current, wanted, OFFSET_RATE * dt);
    }

    /// <summary>
    /// The sideways offset (metres, positive right) to pass a rival: for the nearest one ahead within speed * 1.2 + 6 m
    /// and 2.5 m of dead ahead, 3 m to the side away from it (left if it's right of centre); else 0
    /// </summary>
    public static float Avoid(Vector3 position, Vector3 forward, float speed, IReadOnlyList<Vector3> rivals)
    {
        Vector3 ahead = Flat(forward).normalized;
        if (ahead == Vector3.zero)
            return 0f;
        Vector3 right = Vector3.Cross(Vector3.up, ahead);
        float reach = speed * 1.2f + 6f;
        float nearestAhead = float.MaxValue, side = 0f;
        bool found = false;
        for (int i = 0; i < rivals.Count; i++)
        {
            Vector3 to = Flat(rivals[i] - position);
            float along = Vector3.Dot(to, ahead), across = Vector3.Dot(to, right);
            if (along <= 0f || along > reach || Mathf.Abs(across) > PASS_WIDTH || along >= nearestAhead)
                continue;
            nearestAhead = along;
            side = across;
            found = true;
        }
        if (!found)
            return 0f;
        return side >= 0f ? -PASS_SIDE : PASS_SIDE;
    }

    // Centripetal Catmull-Rom (Barry-Goldman), p1 to p2 at t from 0 to 1
    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t0 = 0f;
        float t1 = t0 + Knot(p0, p1);
        float t2 = t1 + Knot(p1, p2);
        float t3 = t2 + Knot(p2, p3);
        float u = Mathf.Lerp(t1, t2, t);
        Vector3 a1 = Mix(p0, p1, t0, t1, u);
        Vector3 a2 = Mix(p1, p2, t1, t2, u);
        Vector3 a3 = Mix(p2, p3, t2, t3, u);
        Vector3 b1 = Mix(a1, a2, t0, t2, u);
        Vector3 b2 = Mix(a2, a3, t1, t3, u);
        return Mix(b1, b2, t1, t2, u);
    }

    static float Knot(Vector3 a, Vector3 b)
    {
        return Mathf.Max(Mathf.Sqrt((b - a).magnitude), 1e-3f);
    }

    static Vector3 Mix(Vector3 a, Vector3 b, float ta, float tb, float u)
    {
        return Vector3.LerpUnclamped(a, b, (u - ta) / (tb - ta));
    }

    static Vector3 Flat(Vector3 v)
    {
        return new Vector3(v.x, 0f, v.z);
    }
}
