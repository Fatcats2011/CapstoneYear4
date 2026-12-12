using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Gold Rush: where each Mother Lode appears and is delivered (LodeRouteRules): a random pickup and drop-off from the
    /// whole town, never the last ones again, the drop-off well away from the pickup (playtest, 2026-12-11)
    /// </summary>
    public class LodeRouteRulesTests
    {
        static readonly List<Vector3> Pickups = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(200f, 0f, 0f), new Vector3(0f, 0f, 200f) };
        static readonly List<Vector3> Drops = new List<Vector3> { new Vector3(10f, 0f, 0f), new Vector3(210f, 0f, 0f), new Vector3(0f, 0f, 400f) };

        [Test]
        public void NeverTheLastPickupOrDropAgain()
        {
            System.Random random = new System.Random(1);
            Vector3? lastPickup = null, lastDrop = null;
            for (int i = 0; i < 200; i++)
            {
                LodeRouteRules.Choose(Pickups, Drops, lastPickup, lastDrop, random.Next, out int pickup, out int drop);
                Assert.GreaterOrEqual(pickup, 0);
                Assert.GreaterOrEqual(drop, 0);
                if (lastPickup != null)
                    Assert.AreNotEqual(lastPickup.Value, Pickups[pickup], "a new pickup");
                if (lastDrop != null)
                    Assert.AreNotEqual(lastDrop.Value, Drops[drop], "a new drop-off");
                lastPickup = Pickups[pickup];
                lastDrop = Drops[drop];
            }
        }

        [Test]
        public void TheDropIsAtLeastATripAway_WhenOneIs()
        {
            System.Random random = new System.Random(2);
            for (int i = 0; i < 200; i++)
            {
                LodeRouteRules.Choose(Pickups, Drops, null, null, random.Next, out int pickup, out int drop);
                Assert.GreaterOrEqual(Vector3.Distance(Pickups[pickup], Drops[drop]), LodeRouteRules.MIN_TRIP);
            }
        }

        [Test]
        public void EverySpotComesUp()
        {
            System.Random random = new System.Random(3);
            HashSet<int> pickups = new HashSet<int>(), drops = new HashSet<int>();
            Vector3? lastPickup = null, lastDrop = null;
            for (int i = 0; i < 300; i++)
            {
                LodeRouteRules.Choose(Pickups, Drops, lastPickup, lastDrop, random.Next, out int pickup, out int drop);
                pickups.Add(pickup);
                drops.Add(drop);
                lastPickup = Pickups[pickup];
                lastDrop = Drops[drop];
            }
            Assert.AreEqual(Pickups.Count, pickups.Count, "no longer the same few spots");
            Assert.AreEqual(Drops.Count, drops.Count);
        }

        [Test]
        public void ASmallMap_TakesTheFarthestDrop()
        {
            List<Vector3> pickups = new List<Vector3> { Vector3.zero };
            List<Vector3> drops = new List<Vector3> { new Vector3(5f, 0f, 0f), new Vector3(30f, 0f, 0f), new Vector3(15f, 0f, 0f) };
            LodeRouteRules.Choose(pickups, drops, null, null, n => 0, out int pickup, out int drop);
            Assert.AreEqual(0, pickup, "the only pickup may repeat");
            Assert.AreEqual(1, drop, "nothing a trip away: the farthest");

            LodeRouteRules.Choose(pickups, drops, Vector3.zero, drops[1], n => 0, out pickup, out drop);
            Assert.AreEqual(0, pickup);
            Assert.AreEqual(2, drop, "the farthest that isn't the last one");
        }

        [Test]
        public void NoSpots_NoRoute()
        {
            LodeRouteRules.Choose(new List<Vector3>(), Drops, null, null, n => 0, out int pickup, out int drop);
            Assert.AreEqual(-1, pickup);
            Assert.AreEqual(-1, drop);
        }

        [Test]
        public void AClientFindsTheHostsSpot()
        {
            Assert.AreEqual(1, LodeRouteRules.Find(Pickups, new Vector3(200.3f, 0f, 0f)));
            Assert.AreEqual(-1, LodeRouteRules.Find(Pickups, new Vector3(100f, 0f, 0f)));
        }

        [Test]
        public void TheSpawnCarriesBothSpots()
        {
            OrderChange change = OrderChange.SpawnLode(7, true, new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f));
            Assert.AreEqual(OrderChangeKind.SpawnLode, change.Kind);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), change.Spot);
            Assert.AreEqual(new Vector3(4f, 5f, 6f), change.Spot2);
        }
    }
}
