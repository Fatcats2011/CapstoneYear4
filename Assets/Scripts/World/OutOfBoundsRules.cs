using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where the map ends for a scooter flung off it (200% speed, low gravity): the box round the scene's respawn points (they
/// lie all over the road) and the seats' starts (the tutorial's lanes lie off the road), with room beyond its sides and below it. A player outside it respawns as if they had fallen in
/// the river (Respawn). Built from the points so every map gets its own bounds without kill volumes in each scene
/// </summary>
public static class OutOfBoundsRules
{
    /// <summary>Metres beyond the respawn points' box, on each side, before a player counts as off the map</summary>
    public const float SIDE_MARGIN = 50f;
    /// <summary>Metres below the lowest respawn point (the river is nearer: this catches a player falling past it)</summary>
    public const float BELOW_MARGIN = 30f;

    /// <summary>
    /// Whether the edge is watched: while players drive, once their 3, 2, 1 is over. Not in the opening cutscene (MainLoop):
    /// the scooters are still being put on their starts, and everyone was thrown out of the tutorial's lanes to the middle
    /// of the city before the match began, where the tutorial could never end (playtest, 2026-12-16)
    /// </summary>
    public static bool Watched(GameState state, float now, float drivingFrom)
    {
        return (state == GameState.Tutorial || state == GameState.Begin || state == GameState.FinalPackage) && now >= drivingFrom;
    }

    /// <summary>The box round some places; an empty box at the origin with none</summary>
    public static Bounds Hull(IEnumerable<Vector3> places)
    {
        bool first = true;
        Bounds hull = new Bounds();
        foreach (Vector3 place in places)
        {
            if (first)
                hull = new Bounds(place, Vector3.zero);
            else
                hull.Encapsulate(place);
            first = false;
        }
        return hull;
    }

    /// <summary>Whether a place is off the map: past the hull's sides by SIDE_MARGIN, or below it by BELOW_MARGIN. No limit above</summary>
    public static bool Outside(Bounds hull, Vector3 place)
    {
        return place.x < hull.min.x - SIDE_MARGIN || place.x > hull.max.x + SIDE_MARGIN
            || place.z < hull.min.z - SIDE_MARGIN || place.z > hull.max.z + SIDE_MARGIN
            || place.y < hull.min.y - BELOW_MARGIN
            || float.IsNaN(place.x) || float.IsNaN(place.y) || float.IsNaN(place.z);
    }
}
