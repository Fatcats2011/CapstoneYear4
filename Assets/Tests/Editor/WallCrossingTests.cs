using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Where a boosting ghost goes through a building's wall: once in and once out, at the wall's face; carts, trees and
    /// the fountain are passed over; joined houses count as one; a respawn forgets it all
    /// </summary>
    public class WallCrossingTests
    {
        readonly TestObjects objects = new TestObjects();
        readonly WallCrossing crossing = new WallCrossing();

        // Far from anything another test left behind
        static readonly Vector3 HERE = new Vector3(5000f, 0f, 5000f);

        [SetUp]
        public void SetUp() { crossing.Reset(); }

        [TearDown]
        public void TearDown() { objects.DestroyAll(); }

        BoxCollider Box(string name, Vector3 at, Vector3 size)
        {
            GameObject box = objects.NewGameObject(name);
            box.layer = WallCrossing.LAYER;
            box.transform.position = HERE + at;
            BoxCollider collider = box.AddComponent<BoxCollider>();
            collider.size = size;
            Physics.SyncTransforms();
            return collider;
        }

        // A house 8 wide (x), 11 high and 10 deep, its near wall at z
        BoxCollider House(float z, float x = 0f) { return Box("House", new Vector3(x, 5.5f, z + 5f), new Vector3(8f, 11f, 10f)); }

        // Drives from a to b at a boost's speed, 1 m up, and gives every wall gone through
        List<WallHit> Drive(Vector3 a, Vector3 b, bool boosting = true)
        {
            List<WallHit> all = new List<WallHit>();
            int steps = Mathf.CeilToInt(Vector3.Distance(a, b) / 0.7f);
            for (int i = 0; i <= steps; i++)
            {
                if (crossing.Step(HERE + Vector3.up + Vector3.Lerp(a, b, i / (float)steps), boosting, out WallHit hit))
                    all.Add(hit);
            }
            return all;
        }

        [Test]
        public void ThroughAHouse_InOnce_OutOnce_OnItsWalls()
        {
            House(0f);
            List<WallHit> all = Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, 18f));

            Assert.AreEqual(2, all.Count);
            Assert.IsFalse(all[0].leaving);
            Assert.AreEqual(HERE.z, all[0].point.z, 0.01f, "in at the near wall");
            Assert.Less(Vector3.Angle(Vector3.back, all[0].normal), 1f, "facing the ghost");
            Assert.IsTrue(all[1].leaving);
            Assert.AreEqual(HERE.z + 10f, all[1].point.z, 0.01f, "out at the far wall");
            Assert.Less(Vector3.Angle(Vector3.forward, all[1].normal), 1f);
            Assert.Less(Vector3.Angle(Vector3.up, all[1].up), 1f);
        }

        [Test]
        public void TheNoseOpensIt_BeforeTheMiddleIsIn()
        {
            House(0f);
            Assert.AreEqual(0, Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, -1.4f)).Count, "not touching yet");
            Assert.AreEqual(1, Drive(new Vector3(0f, 0f, -1.4f), new Vector3(0f, 0f, -1.1f)).Count, "its nose touches");
        }

        [Test]
        public void NotBoosting_Nothing()
        {
            House(0f);
            Assert.AreEqual(0, Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, 18f), false).Count);
        }

        [Test]
        public void ABoostEndingInside_StillComesOut()
        {
            House(0f);
            Assert.AreEqual(1, Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, 5f)).Count);
            List<WallHit> rest = Drive(new Vector3(0f, 0f, 5f), new Vector3(0f, 0f, 18f), false);
            Assert.AreEqual(1, rest.Count);
            Assert.IsTrue(rest[0].leaving);
        }

        [Test]
        public void ACartInFront_OneTear_OnTheHouse()
        {
            Box("MarketCart", new Vector3(0f, 3.5f, -4f), new Vector3(6.4f, 7.1f, 3.8f));
            House(0f);
            List<WallHit> all = Drive(new Vector3(0f, 0f, -12f), new Vector3(0f, 0f, 18f));
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual(HERE.z, all[0].point.z, 0.01f);
        }

        [Test]
        public void JoinedHouses_InAtTheFirst_OutAtTheLast()
        {
            House(0f);
            House(10.7f);
            House(20.7f);
            List<WallHit> all = Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, 40f));
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual(HERE.z, all[0].point.z, 0.01f);
            Assert.AreEqual(HERE.z + 30.7f, all[1].point.z, 0.01f);
        }

        [Test]
        public void AnAlleyBetween_TearsBothHouses()
        {
            House(0f);
            House(14f);
            List<WallHit> all = Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, 40f));
            CollectionAssert.AreEqual(new[] { false, true, false, true }, all.Select(hit => hit.leaving).ToArray());
        }

        [Test]
        public void ARespawnInside_NoTearOut_AndTheNextBoostWorks()
        {
            House(0f);
            Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, 5f));
            Assert.AreEqual(0, Drive(new Vector3(0f, 0f, -40f), new Vector3(0f, 0f, -30f)).Count, "moved away");
            Assert.AreEqual(2, Drive(new Vector3(0f, 0f, -30f), new Vector3(0f, 0f, 18f)).Count);
        }

        [Test]
        public void TheNosePokingOut_WhileTheBodyIsIn_OneTearOut()
        {
            House(0f);
            Drive(new Vector3(0f, 0f, -8f), new Vector3(3.2f, 0f, 4f));
            int tears = Drive(new Vector3(3.2f, 0f, 4f), new Vector3(3.6f, 0f, 4f)).Count; // nose out of the side wall
            tears += Drive(new Vector3(3.6f, 0f, 4f), new Vector3(3.6f, 0f, 8f)).Count;    // turns back along it
            Assert.AreEqual(1, tears);
        }

        [Test]
        public void OnlyTheNoseBrushesACorner_NoTearOut()
        {
            House(0f);
            Drive(new Vector3(3.9f, 0f, -8f), new Vector3(3.9f, 0f, -1.1f));
            Assert.AreEqual(0, Drive(new Vector3(3.9f, 0f, -1.1f), new Vector3(9f, 0f, -1.2f)).Count);
        }

        [Test]
        public void BouncingOffAWall_OpensItOnce()
        {
            House(0f);
            int tears = Drive(new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, -1f)).Count;
            for (int i = 0; i < 3; i++)
            {
                tears += Drive(new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, -3f)).Count;
                tears += Drive(new Vector3(0f, 0f, -3f), new Vector3(0f, 0f, -1f)).Count;
            }
            Assert.AreEqual(1, tears);
        }

        [Test]
        public void ARoof_DoesntTear()
        {
            House(0f);
            Assert.AreEqual(0, Drive(new Vector3(0f, 16f, 5f), new Vector3(0f, 6f, 5f)).Count);
        }

        [Test]
        public void NearACorner_TheTearSlidesOntoTheWall()
        {
            BoxCollider house = House(0f);
            WallHit hit = new WallHit { point = HERE + new Vector3(3.5f, 1f, 0f), normal = Vector3.back, up = Vector3.up, wall = house };
            Assert.AreEqual(HERE.x + 2.5f, WallCrossing.Centre(hit, 3f).x, 0.01f, "1.5 m short of the corner at 4 m");
            hit.point = HERE + new Vector3(1f, 1f, 0f);
            Assert.AreEqual(HERE.x + 1f, WallCrossing.Centre(hit, 3f).x, 0.01f, "room enough: where it was hit");
        }

        [Test]
        public void WhatCounts()
        {
            Assert.IsTrue(WallCrossing.IsBuilding(Box("Generic_03", Vector3.zero, new Vector3(6.9f, 10.9f, 11.2f))), "a house");
            Assert.IsTrue(WallCrossing.IsBuilding(Box("OverHang-building", Vector3.zero, new Vector3(6.3f, 10.8f, 12.4f))), "the narrowest");
            Assert.IsFalse(WallCrossing.IsBuilding(Box("MarketCart-Small", Vector3.zero, new Vector3(5.6f, 7.1f, 3.2f))), "a cart");
            Assert.IsFalse(WallCrossing.IsBuilding(Box("TreeCollider", Vector3.zero, new Vector3(10.2f, 10.4f, 6.3f))), "a tree");
            Assert.IsFalse(WallCrossing.IsBuilding(Box("Foundation", Vector3.zero, new Vector3(7.9f, 5.5f, 82f))), "a foundation");

            BoxCollider lying = Box("On its back", Vector3.zero, new Vector3(6.9f, 11.2f, 10.9f));
            lying.transform.rotation = Quaternion.Euler(270f, 90f, 0f);
            Assert.IsTrue(WallCrossing.IsBuilding(lying), "the models lie on their backs");

            CapsuleCollider fountain = objects.Add<CapsuleCollider>();
            fountain.gameObject.layer = WallCrossing.LAYER;
            fountain.radius = 8f;
            fountain.height = 19f;
            Assert.IsFalse(WallCrossing.IsBuilding(fountain), "the fountain");
        }

        [TestCase("Assets/Scenes/Design Scene(Main).unity")]
        [TestCase("Assets/Scenes/FinalAreaScene.unity")]
        public void InTheMatchScenes_EveryBuildingCounts_AndNothingElse(string path)
        {
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                Physics.SyncTransforms();
                int buildings = 0;
                foreach (Collider collider in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Collider>(false)))
                {
                    if (collider.gameObject.layer != WallCrossing.LAYER || !collider.enabled)
                        continue;
                    string name = collider.name;
                    bool expected = name.StartsWith("Generic_0") || name.Contains("-building") || name.StartsWith("Stilt_House")
                        || name.StartsWith("Clock Tower") || name.StartsWith("Mausoleum");
                    Assert.AreEqual(expected, WallCrossing.IsBuilding(collider), name + " under " + (collider.transform.parent != null ? collider.transform.parent.name : "-"));
                    if (expected)
                        buildings++;
                }
                Assert.Greater(buildings, 30, "the town's houses");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
