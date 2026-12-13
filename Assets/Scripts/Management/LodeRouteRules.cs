using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gold Rush: where each Mother Lode appears and where it's delivered. It used to keep its own order's pickup and
/// drop-off, so the same few spots came round again and again (playtest, 2026-12-11). Now the authority picks, from the
/// scene's orders' pickups and drop-offs: a random pickup that isn't the last one, and a random drop-off that isn't the
/// last one and lies at least MIN_TRIP from that pickup (the farthest one when none does). OrderManager.SpawnLode picks;
/// the spots travel with the spawn (OrderChange.SpawnLode), so every machine shows the same. Pure rules
/// </summary>
public static class LodeRouteRules
{
    /// <summary>How far from its pickup the drop-off must be, in metres, when the map has one that far</summary>
    public const float MIN_TRIP = 100f;

    /// <summary>Two spots this close (metres) are one: a repeat, or the same point found again</summary>
    public const float SAME_SPOT = 1f;

    /// <summary>
    /// The pickup's and drop-off's indices in the lists (-1 when a list is empty). lastPickup and lastDrop are the
    /// previous Mother Lode's spots (null for none); a list with no other spot may repeat. pick(n) rolls 0 to n - 1
    /// </summary>
    public static void Choose(IReadOnlyList<Vector3> pickups, IReadOnlyList<Vector3> drops, Vector3? lastPickup, Vector3? lastDrop,
        System.Func<int, int> pick, out int pickup, out int drop)
    {
        pickup = drop = -1;
        if (pickups == null || pickups.Count == 0 || drops == null || drops.Count == 0)
            return;

        List<int> fresh = Except(pickups, lastPickup);
        pickup = fresh[pick(fresh.Count)];
        Vector3 from = pickups[pickup];

        List<int> freshDrops = Except(drops, lastDrop);
        List<int> far = new List<int>();
        foreach (int i in freshDrops)
            if (Vector3.Distance(drops[i], from) >= MIN_TRIP)
                far.Add(i);
        if (far.Count > 0)
        {
            drop = far[pick(far.Count)];
            return;
        }

        // A small map: the farthest of the rest
        float best = -1f;
        foreach (int i in freshDrops)
        {
            float distance = Vector3.Distance(drops[i], from);
            if (distance > best)
            {
                best = distance;
                drop = i;
            }
        }
    }

    /// <summary>The index of the spot nearest to a place, within SAME_SPOT, or -1 (a client finds the host's spot)</summary>
    public static int Find(IReadOnlyList<Vector3> spots, Vector3 at)
    {
        int found = -1;
        float best = SAME_SPOT;
        for (int i = 0; spots != null && i < spots.Count; i++)
        {
            float distance = Vector3.Distance(spots[i], at);
            if (distance <= best)
            {
                best = distance;
                found = i;
            }
        }
        return found;
    }

    // Every index but the ones at the last spot; all of them when that leaves none
    static List<int> Except(IReadOnlyList<Vector3> spots, Vector3? last)
    {
        List<int> left = new List<int>();
        for (int i = 0; i < spots.Count; i++)
            if (last == null || Vector3.Distance(spots[i], last.Value) > SAME_SPOT)
                left.Add(i);
        if (left.Count == 0)
            for (int i = 0; i < spots.Count; i++)
                left.Add(i);
        return left;
    }
}
