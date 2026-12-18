using System.Collections.Generic;
using UnityEngine;

/// <summary>What a CPU driver does for the golden order when it isn't the one carrying it</summary>
public enum GoldenRole
{
    /// <summary>Go and pick it up</summary>
    Fetch,
    /// <summary>Behind the carrier: after it</summary>
    Chase,
    /// <summary>Well ahead of the carrier: back towards it, to take it head on</summary>
    Meet,
    /// <summary>Just ahead of the carrier: on along the course more slowly, until it comes past</summary>
    Ease,
    /// <summary>On ahead to a narrow part of the course, before the carrier gets there</summary>
    Post,
    /// <summary>Ahead where the carrier can't be met (the first jump is one way): it waits for it</summary>
    Wait
}

/// <summary>A jump on the golden round's course: where to line up for it, where the road ends, and the road across</summary>
public readonly struct BotJump
{
    public readonly Vector3 RunUp, Lip, Landing;

    public BotJump(Vector3 runUp, Vector3 lip, Vector3 landing)
    {
        RunUp = runUp;
        Lip = lip;
        Landing = landing;
    }

    /// <summary>Whether a scooter here, facing this way, is on the run-up and lined up well enough to go for it</summary>
    public bool OnRunUp(Vector3 position, Vector3 forward)
    {
        const float WIDTH = 9f, BEFORE = 4f, PAST = 3f, FACING = 50f;
        Vector3 along = Lip - RunUp, off = position - RunUp;
        along.y = off.y = forward.y = 0f;
        float length = along.magnitude;
        along /= length;
        float gone = Vector3.Dot(off, along);
        return gone >= -BEFORE && gone <= length + PAST && (off - along * gone).magnitude <= WIDTH && Vector3.Angle(forward, along) <= FACING;
    }
}

/// <summary>The golden round's way from the start to the drop-off, jumps and all, to tell who is ahead of whom on it</summary>
public class BotCourse
{
    readonly List<Vector3> points;
    readonly List<float> arcs = new List<float>();

    public BotCourse(List<Vector3> points)
    {
        this.points = points;
        float arc = 0f;
        for (int i = 0; i < points.Count; i++)
        {
            if (i > 0)
                arc += Flat(points[i] - points[i - 1]).magnitude;
            arcs.Add(arc);
        }
    }

    public float Length => arcs.Count > 0 ? arcs[arcs.Count - 1] : 0f;

    /// <summary>How far along the course (metres) the point of it nearest here is</summary>
    public float Arc(Vector3 position)
    {
        float best = float.MaxValue, arc = 0f;
        for (int i = 1; i < points.Count; i++)
        {
            Vector3 a = points[i - 1], ab = Flat(points[i] - a), ap = Flat(position - a);
            float u = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
            float d = (ap - ab * u).sqrMagnitude;
            if (d < best)
            {
                best = d;
                arc = Mathf.Lerp(arcs[i - 1], arcs[i], u);
            }
        }
        return arc;
    }

    /// <summary>The point this far (metres) along it</summary>
    public Vector3 At(float arc)
    {
        for (int i = 1; i < points.Count; i++)
            if (arc <= arcs[i])
                return Vector3.Lerp(points[i - 1], points[i], Mathf.InverseLerp(arcs[i - 1], arcs[i], arc));
        return points[points.Count - 1];
    }

    /// <summary>Adds the rest of the course from this far along (metres) to a list</summary>
    public void Rest(float arc, List<Vector3> into)
    {
        for (int i = 0; i < points.Count; i++)
            if (arcs[i] > arc)
                into.Add(points[i]);
    }

    static Vector3 Flat(Vector3 v)
    {
        return new Vector3(v.x, 0f, v.z);
    }
}

/// <summary>
/// The golden round's plan: one order, one way to its drop-off, so a driver is ahead of the carrier or behind it. Nobody
/// roams and nobody gives up. The courier goes on ahead from the start and comes back at the carrier; the others go for
/// the order and then for whoever has it. Pure: BotDriver feeds it the scene
/// </summary>
public static class BotGoldenTactics
{
    /// <summary>The course's two jumps, as people take them (recordings, 2026-11-14 to 12-16); the second lands on a ramp with no NavMesh, so its landing is the road after it</summary>
    public static readonly BotJump FirstJump = new BotJump(new Vector3(97f, 15.5f, -557f), new Vector3(77f, 17f, -560f), new Vector3(44f, 17f, -563f));
    public static readonly BotJump SecondJump = new BotJump(new Vector3(-131f, 37f, -1112f), new Vector3(-133f, 44f, -1159f), new Vector3(-134f, 34.5f, -1250f));

    /// <summary>The narrow parts the courier makes for: the top of the climb, the far side of the roundabout, past the second jump</summary>
    public static readonly Vector3[] Posts = { new Vector3(4f, 36f, -835f), new Vector3(-107f, 35f, -1007f), new Vector3(-135f, 35f, -1266f) };

    /// <summary>The order is still about where it started within this (metres along the course)</summary>
    public const float AT_THE_START = 70f;
    /// <summary>This far ahead of the carrier (metres) there is room to turn round and meet it</summary>
    public const float ROOM_TO_TURN = 60f;
    /// <summary>The courier builds up this lead (metres) before it turns back</summary>
    public const float LEAD = 150f;
    /// <summary>Once this little ahead (metres), it is level: after it</summary>
    public const float LEVEL = 4f;
    /// <summary>Just ahead of the carrier it goes at this share of the carrier's speed, and no slower than this (m/s)</summary>
    public const float EASE = 0.7f, EASE_LEAST = 8f;

    /// <summary>
    /// What a driver does now. gap: how far ahead of the carrier it is along the course (metres, behind is negative);
    /// orderArc: how far along the order is, free or carried; landingArc: where the first jump lands; before: its role until now
    /// </summary>
    public static GoldenRole Role(BotKind kind, bool free, float orderArc, float myArc, float landingArc, GoldenRole before)
    {
        bool guard = kind == BotKind.Courier;
        bool cutOff = orderArc < landingArc && myArc >= landingArc; // the first jump is one way
        if (free)
            return guard && orderArc < AT_THE_START ? GoldenRole.Post : cutOff ? GoldenRole.Wait : GoldenRole.Fetch;

        float gap = myArc - orderArc;
        if (gap <= LEVEL)
            return GoldenRole.Chase;
        if (guard && gap > ROOM_TO_TURN * 0.5f && gap < LEAD && before != GoldenRole.Meet)
            return GoldenRole.Post;
        if (gap > ROOM_TO_TURN || before == GoldenRole.Meet)
            return cutOff ? GoldenRole.Wait : GoldenRole.Meet;
        return GoldenRole.Ease;
    }

    /// <summary>Where along the course (metres) a guard goes: the first of the posts more than a little ahead of it, else the end</summary>
    public static float PostFor(BotCourse course, float myArc)
    {
        const float AHEAD = 30f;
        foreach (Vector3 post in Posts)
        {
            float arc = course.Arc(post);
            if (arc > myArc + AHEAD)
                return arc;
        }
        return course.Length;
    }
}
