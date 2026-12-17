using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Where a ghost went through a building's wall: the spot, which way the wall faces and its up, and whether it was coming out</summary>
public struct WallHit
{
    public Vector3 point;
    public Vector3 normal;
    public Vector3 up;
    public bool leaving;
    public BoxCollider wall;
}

/// <summary>
/// Follows one scooter through the buildings and says when its nose goes in through a wall while boosting, and when it
/// comes out again (SpiritTears shows a tear there). Only real buildings count: carts, stalls, fences, trees and the
/// fountain are passed over, so a ghost going through a cart into a house goes in once, at the house. Houses standing
/// close together count as one, with nothing on the walls between them. BallDriving.Phasing can't tell this: it's only
/// on once both ends of the scooter are inside. No Unity messages: SpiritTears steps it
/// </summary>
public class WallCrossing
{
    /// <summary>The IsPhaseable layer: what a boost goes through</summary>
    public const int LAYER = 9;

    /// <summary>A building's least height and least footprint side, in metres (the houses are over 7.5 by 6.3; a market
    /// cart reaches 7.1 high and 6.4 wide, but is under 4 deep)</summary>
    public const float MIN_HEIGHT = 7f, MIN_SIDE = 6f;

    /// <summary>How far the scooter's nose is ahead of the middle of its ball, in metres</summary>
    public const float NOSE = 1.2f;

    /// <summary>Houses with less than this between them count as joined, in metres</summary>
    public const float JOINED = 2f;

    /// <summary>A step longer than this is a respawn or a move to a start point, not driving, in metres</summary>
    public const float TELEPORT = 8f;

    /// <summary>A wall it only bumped doesn't open again this close to the bump, in metres</summary>
    public const float BUMPED = 4f;

    const float LEAST_MOVE = 0.01f;

    static readonly RaycastHit[] hits = new RaycastHit[32];
    static readonly Collider[] around = new Collider[32];
    static readonly Dictionary<int, bool> known = new Dictionary<int, bool>();

    bool started;
    Vector3 last;
    BoxCollider inside;      // the building the nose is in
    bool went;               // the scooter's middle has been inside since the nose went in
    bool clear = true;       // the middle has been outside since the nose last came out
    bool bumped;             // its nose went in somewhere and came straight out, the middle never inside
    Vector3 bump;            // where

    /// <summary>Forgets where the scooter was: the next step starts again, outside</summary>
    public void Reset()
    {
        started = false;
        inside = null;
        went = false;
        clear = true;
        bumped = false;
    }

    /// <summary>The scooter moved on. True when its nose went through a building's wall on the way</summary>
    /// <param name="middle">The middle of its ball</param>
    /// <param name="boosting">Whether it can go into a building now (it comes out whether or not it still boosts)</param>
    public bool Step(Vector3 middle, bool boosting, out WallHit hit)
    {
        hit = default;
        Vector3 move = middle - last;
        float moved = move.magnitude;
        if (!started || moved > TELEPORT)
        {
            Reset();
            started = true;
            last = middle;
            return false;
        }
        if (moved < LEAST_MOVE)
            return false;

        Vector3 from = last, way = move / moved;
        last = middle;
        return inside == null ? GoIn(from, middle, way, moved, boosting, out hit) : ComeOut(middle, way, moved, out hit);
    }

    bool GoIn(Vector3 from, Vector3 middle, Vector3 way, float moved, bool boosting, out WallHit hit)
    {
        hit = default;
        went = false;
        if (!clear)
            clear = BuildingAt(middle) == null;
        if (!clear || !boosting || !Cast(from, way, moved + NOSE, out RaycastHit wall))
            return false;

        inside = (BoxCollider)wall.collider;
        bool again = bumped && (wall.point - bump).sqrMagnitude < BUMPED * BUMPED;
        bumped = false;
        return IsWall(inside, wall.point, wall.normal, false, out hit) && !again;
    }

    bool ComeOut(Vector3 middle, Vector3 way, float moved, out WallHit hit)
    {
        hit = default;
        went |= BuildingAt(middle) != null;

        Vector3 nose = middle + way * NOSE;
        BoxCollider now = BuildingAt(nose);
        if (now != null)
        {
            inside = now;
            return false;
        }
        if (Cast(nose, way, JOINED, out RaycastHit _))
            return false; // the house next door: still inside, as far as anyone can see

        BoxCollider left = inside;
        inside = null;
        clear = false;
        if (!went)
        {
            bumped = true; // its nose brushed a corner, or it bounced off
            bump = nose;
            return false;
        }

        // Back from outside: a ray that starts in a box doesn't see it
        float back = moved + NOSE + JOINED;
        if (left.Raycast(new Ray(nose, -way), out RaycastHit wall, back))
            return IsWall(left, wall.point, wall.normal, true, out hit);

        // It turned between two houses: the nearest spot of the one it left
        Vector3 nearest = left.ClosestPoint(nose);
        return IsWall(left, nearest, (nose - nearest).normalized, true, out hit);
    }

    // False for a roof or a floor: only walls tear
    static bool IsWall(BoxCollider box, Vector3 point, Vector3 normal, bool leaving, out WallHit hit)
    {
        Vector3 up = UpOf(box, out float _, out float _);
        hit = new WallHit { point = point, normal = normal, up = up, leaving = leaving, wall = box };
        return Mathf.Abs(Vector3.Dot(normal, up)) < 0.7f;
    }

    /// <summary>The middle of a tear this wide on a wall: on the spot, moved along the wall so a corner doesn't cut it</summary>
    public static Vector3 Centre(WallHit hit, float width)
    {
        Vector3 along = Vector3.Cross(hit.up, hit.normal).normalized;
        Transform box = hit.wall.transform;
        Vector3 size = Vector3.Scale(hit.wall.size, box.lossyScale);
        float half = (Mathf.Abs(Vector3.Dot(along, box.right) * size.x) + Mathf.Abs(Vector3.Dot(along, box.up) * size.y)
            + Mathf.Abs(Vector3.Dot(along, box.forward) * size.z)) * 0.5f;
        float room = Mathf.Max(0f, half - width * 0.5f);
        float at = Vector3.Dot(hit.point - hit.wall.bounds.center, along);
        return hit.point + along * (Mathf.Clamp(at, -room, room) - at);
    }

    /// <summary>Whether a collider is a building: a big enough box, and not a tree's</summary>
    public static bool IsBuilding(Collider collider)
    {
        BoxCollider box = collider as BoxCollider;
        if (box == null || box.isTrigger || box.gameObject.layer != LAYER)
            return false;

        UpOf(box, out float height, out float side);
        if (height < MIN_HEIGHT || side < MIN_SIDE)
            return false;

        for (Transform part = box.transform; part != null; part = part.parent)
        {
            if (part.name.StartsWith("Tree", StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    // A box's own axis nearest to up (the models lie on their backs, so it isn't always Y), its height along it and the
    // shorter side of its footprint
    static Vector3 UpOf(BoxCollider box, out float height, out float side)
    {
        Transform part = box.transform;
        Vector3 size = Vector3.Scale(box.size, part.lossyScale);
        size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        float x = Mathf.Abs(part.right.y), y = Mathf.Abs(part.up.y), z = Mathf.Abs(part.forward.y);

        Vector3 up;
        if (y >= x && y >= z)
        {
            up = part.up;
            height = size.y;
            side = Mathf.Min(size.x, size.z);
        }
        else if (z >= x)
        {
            up = part.forward;
            height = size.z;
            side = Mathf.Min(size.x, size.y);
        }
        else
        {
            up = part.right;
            height = size.x;
            side = Mathf.Min(size.y, size.z);
        }
        return up.y < 0f ? -up : up;
    }

    // IsBuilding, asked once per collider: the names it reads are garbage every time
    internal static bool Counts(Collider collider)
    {
        int id = collider.GetInstanceID();
        if (!known.TryGetValue(id, out bool building))
        {
            building = IsBuilding(collider);
            known[id] = building;
        }
        return building;
    }

    static BoxCollider BuildingAt(Vector3 point)
    {
        int count = Physics.OverlapSphereNonAlloc(point, 0.01f, around, 1 << LAYER, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (Counts(around[i]))
                return (BoxCollider)around[i];
        }
        return null;
    }

    static bool Cast(Vector3 from, Vector3 way, float distance, out RaycastHit nearest)
    {
        nearest = default;
        bool found = false;
        int count = Physics.RaycastNonAlloc(from, way, hits, distance, 1 << LAYER, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (Counts(hits[i].collider) && (!found || hits[i].distance < nearest.distance))
            {
                nearest = hits[i];
                found = true;
            }
        }
        return found;
    }
}
