using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The props a scooter knocks about (Kickable). One that stands frozen until it's kicked costs the physics nothing: 160
    /// of them were simulated every step, held by their constraints but never asleep, 2.7 ms a step (docs/performance.md).
    /// Kicked, it flies as it always did, and it still counts as a loose thing rather than a wall
    /// </summary>
    public class KickableTests
    {
        const string GRAVESTONE = "Assets/Prefabs/Buildings/basicTombstoneSmall (8).prefab";
        static readonly Vector3 AT = new Vector3(0f, 5000f, 0f);
        static readonly Vector3 KICK = new Vector3(300f, 200f, 900f);

        GameObject stone;
        bool simulated;

        [SetUp]
        public void SetUp()
        {
            simulated = Physics.autoSimulation;
            Physics.autoSimulation = false;
        }

        [TearDown]
        public void TearDown()
        {
            if (stone != null)
                Object.DestroyImmediate(stone);
            Physics.autoSimulation = simulated;
        }

        Kickable Gravestone(bool frozen)
        {
            stone = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GRAVESTONE));
            stone.transform.position = AT;
            Kickable kickable = stone.GetComponent<Kickable>();
            Set(kickable, "frozenAtStart", frozen);
            typeof(Kickable).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(kickable, null);
            Physics.SyncTransforms();
            return kickable;
        }

        static void Set(object on, string field, object value)
        {
            on.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(on, value);
        }

        static void Steps(int count)
        {
            for (int i = 0; i < count; i++)
                Physics.Simulate(0.02f);
        }

        [Test]
        public void AFrozenOne_StaysPut_AndIsntSimulated()
        {
            Kickable kickable = Gravestone(true);
            Steps(50);

            Assert.AreEqual(0f, Vector3.Distance(AT, stone.transform.position), 0.001f, "it hangs where it was put");
            Assert.IsTrue(kickable.Rb.isKinematic, "held with no physics to work out (constraints kept it awake for ever)");
        }

        [Test]
        public void AFreeOne_Falls()
        {
            Gravestone(false);
            Steps(25);
            Assert.Less(stone.transform.position.y, AT.y - 1f);
        }

        [Test]
        public void Kicked_AFrozenOneFlies_JustAsOneHeldByConstraintsDid()
        {
            // What it was: a body frozen by its constraints, freed and pushed
            Kickable before = Gravestone(false);
            before.Rb.constraints = RigidbodyConstraints.FreezeAll;
            Steps(10);
            before.Rb.AddForce(KICK);
            before.Rb.constraints = RigidbodyConstraints.None;
            Steps(25);
            Vector3 flew = stone.transform.position - AT;
            Object.DestroyImmediate(stone);

            Kickable now = Gravestone(true);
            Steps(10);
            now.GetKicked();
            now.Rb.AddForce(KICK);
            Steps(25);

            Assert.IsTrue(now.Kicked);
            Assert.Greater(flew.magnitude, 5f, "it was kicked hard");
            Assert.AreEqual(0f, Vector3.Distance(flew, stone.transform.position - AT), 0.05f, "the same flight");
        }

        [Test]
        public void AFrozenProp_IsLoose_NotAWall()
        {
            Kickable kickable = Gravestone(true);
            Assert.IsTrue(Kickable.IsLoose(kickable.Rb), "held until it's kicked");

            Rigidbody mover = new GameObject("Mover").AddComponent<Rigidbody>();
            Assert.IsTrue(Kickable.IsLoose(mover), "anything the physics moves");
            mover.isKinematic = true;
            Assert.IsFalse(Kickable.IsLoose(mover), "a thing driven by its script stands like a wall");
            Object.DestroyImmediate(mover.gameObject);
            Assert.IsFalse(Kickable.IsLoose(null), "scenery");
        }
    }
}
