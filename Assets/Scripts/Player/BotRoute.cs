using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A CPU driver's path on the NavMesh that fits the way it is already moving: the shortest path can start by turning right
/// round, which costs a scooter at speed more than driving on and round. It compares that path with ones that first carry on
/// (straight, or to either side) and counts every turn as metres of road (BotLine.TurnCost)
/// </summary>
public sealed class BotRoute
{
    /// <summary>Slower than this (m/s) it has no way to carry on</summary>
    public const float MOVING = 5f;
    /// <summary>A path that starts within this many degrees of the way it moves is taken as it is</summary>
    public const float STARTS_WELL = 35f;

    const int MAX_CORNERS = 64;
    const float START_SPAN = 8f; // a path's first direction is taken across this much of it (metres)
    static readonly float[] TURNS = { 0f, -35f, 35f, -70f, 70f }; // degrees off the way it moves...
    static readonly float[] LEADS = { 12f, 28f, 45f, 70f };       // ...and how far it carries on that way first (metres)
    static readonly Vector3[] buffer = new Vector3[MAX_CORNERS];

    NavMeshPath path, spare;

    /// <summary>The path's corners, from the road nearest the start; empty without one</summary>
    public readonly List<Vector3> Corners = new List<Vector3>();
    readonly List<Vector3> trying = new List<Vector3>();

    /// <summary>Whether it gets all the way there</summary>
    public bool Complete => Corners.Count > 0 && path.status == NavMeshPathStatus.PathComplete;

    /// <summary>The NavMesh path (the last part of it, after a lead); its status is the route's</summary>
    public NavMeshPath Path => path;

    /// <summary>Forgets the path</summary>
    public void Clear()
    {
        Corners.Clear();
    }

    /// <summary>
    /// A path between two points on the NavMesh for a scooter moving at velocity. False (and no corners) without one. A path
    /// that only gets part of the way is taken as it is
    /// </summary>
    public bool Find(Vector3 start, Vector3 velocity, Vector3 end, NavMeshQueryFilter filter)
    {
        Corners.Clear();
        if (path == null)
        {
            path = new NavMeshPath();
            spare = new NavMeshPath();
        }
        if (!NavMesh.CalculatePath(start, end, filter, path) || path.status == NavMeshPathStatus.PathInvalid)
            return false;
        Read(path, Corners);
        velocity.y = 0f;
        float speed = velocity.magnitude;
        if (Corners.Count < 2 || path.status != NavMeshPathStatus.PathComplete || speed < MOVING)
            return Corners.Count > 0;
        float off = Vector3.Angle(velocity, StartsTowards(Corners, 0));
        if (off <= STARTS_WELL)
            return true;

        float best = Length(Corners) + BotLine.TurnCost(off, speed);
        foreach (float turn in TURNS)
        {
            Vector3 way = Quaternion.Euler(0f, turn, 0f) * (velocity / speed);
            foreach (float far in LEADS)
            {
                Vector3 lead = start + way * far;
                if (NavMesh.Raycast(start, lead, out NavMeshHit _, filter))
                    break; // the road ends that way
                if (!NavMesh.SamplePosition(lead, out NavMeshHit at, 2f, filter) || !NavMesh.CalculatePath(at.position, end, filter, spare)
                    || spare.status != NavMeshPathStatus.PathComplete)
                    continue;
                Read(spare, trying);
                if (trying.Count < 2)
                    continue;
                float cost = far + Length(trying) + BotLine.TurnCost(turn, speed) + BotLine.TurnCost(Vector3.Angle(way, StartsTowards(trying, 0)), speed);
                if (cost >= best)
                    continue;
                best = cost;
                Corners.Clear();
                Corners.Add(start);
                Corners.AddRange(trying);
                (path, spare) = (spare, path);
            }
        }
        return true;
    }

    static void Read(NavMeshPath from, List<Vector3> corners)
    {
        corners.Clear();
        int count = from.GetCornersNonAlloc(buffer);
        for (int i = 0; i < count; i++)
            corners.Add(buffer[i]);
    }

    static float Length(List<Vector3> corners)
    {
        float length = 0f;
        for (int i = 1; i < corners.Count; i++)
            length += Vector3.Distance(corners[i - 1], corners[i]);
        return length;
    }

    // The way the path sets off: from its start to the point START_SPAN metres along it, height ignored
    static Vector3 StartsTowards(List<Vector3> corners, int nearest)
    {
        Vector3 way = BotLine.LookAhead(corners, nearest, START_SPAN) - corners[nearest];
        way.y = 0f;
        return way;
    }
}
