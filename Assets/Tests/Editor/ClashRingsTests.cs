using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>The shockwave where two boosting players hit each other (ClashRings): whose half is whose, how it grows and
    /// goes, and what's left out in the air and with Reduce motion on</summary>
    public class ClashRingsTests
    {
        readonly TestObjects objects = new TestObjects();
        bool reduceMotion;

        [SetUp]
        public void SetUp() { reduceMotion = Comfort.ReduceMotion; Comfort.ReduceMotion = false; }

        [TearDown]
        public void TearDown()
        {
            Comfort.ReduceMotion = reduceMotion;
            Object.DestroyImmediate(ClashRings.Ready().gameObject);
            objects.DestroyAll();
        }

        static MeshRenderer[] Showing(string part)
        {
            return ClashRings.Ready().GetComponentsInChildren<MeshRenderer>().Where(r => r.name == part).ToArray();
        }

        static MaterialPropertyBlock Block(Renderer of)
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            of.GetPropertyBlock(block);
            return block;
        }

        void Street()
        {
            BoxCollider ground = objects.Add<BoxCollider>();
            ground.gameObject.layer = 29;
            ground.size = new Vector3(60f, 1f, 60f);
            ground.transform.position = Vector3.down * 0.5f;
            Physics.SyncTransforms();
        }

        static void AssertWay(Vector3 expected, Vector3 was) { Assert.Less(Vector3.Distance(expected, was), 0.01f, was.ToString("0.00")); }

        [Test]
        public void EachHalf_FacesTheWayItsGhostHeads()
        {
            AssertWay(Vector3.forward, ClashRings.Axis(Vector3.forward, Vector3.back, Vector3.zero, Vector3.forward));
            AssertWay(Vector3.back, ClashRings.Axis(Vector3.back, Vector3.forward, Vector3.zero, Vector3.back));
            AssertWay(new Vector3(-1f, 0f, 1f).normalized, ClashRings.Axis(Vector3.forward, Vector3.right, Vector3.zero, Vector3.forward));
            // The same way: the one in front has the front half
            AssertWay(Vector3.forward, ClashRings.Axis(Vector3.forward, Vector3.forward, Vector3.forward * 2f, Vector3.zero));
            // Nothing to go by at all
            Assert.AreEqual(1f, ClashRings.Axis(Vector3.forward, Vector3.forward, Vector3.one, Vector3.one).magnitude, 0.001f);
        }

        [Test]
        public void ItsFrontStaysAheadOfThePlayers_ThenFades()
        {
            Assert.AreEqual(0f, ClashRings.Radius(0f), 0.001f);
            Assert.AreEqual(ClashGround.RADIUS, ClashRings.Radius(ClashRings.GROWS), 0.001f);
            for (float age = 0.05f; age <= 0.7f; age += 0.05f)
                Assert.Greater(ClashRings.Radius(age), 22f * age + 1.5f, "ahead of a boosting player at " + age + " s");
            Assert.AreEqual(1f, ClashRings.Fade(ClashRings.FADES));
            Assert.AreEqual(0f, ClashRings.Fade(ClashRings.LIFE), 0.001f);
        }

        [Test]
        public void AClash_ShowsOnce_InBothColours_AndGoes()
        {
            Street();
            ClashRings rings = ClashRings.Ready();
            Assert.AreSame(rings, ClashRings.Ready(), "made once");
            Assert.IsEmpty(Showing("Clash Ring"));

            rings.Show(Vector3.up, Vector3.right, Color.red, Color.blue);
            Assert.AreEqual(1, Showing("Clash Ring").Length);
            Assert.AreEqual(1, Showing("Clash Burst").Length);
            MaterialPropertyBlock block = Block(Showing("Clash Ring")[0]);
            Assert.AreEqual(Color.red, block.GetColor("_ColourA"));
            Assert.AreEqual(Color.blue, block.GetColor("_ColourB"));
            Assert.AreEqual(0.05f, Showing("Clash Ring")[0].transform.position.y, 0.001f, "on the road");
            // The only layer both a normal view and a boosting player's purple one draw effects on: on any other, the two
            // players don't see it at all (playtest, 2026-12-16)
            foreach (MeshRenderer part in rings.GetComponentsInChildren<MeshRenderer>())
                Assert.AreEqual("RenderInPhase", LayerMask.LayerToName(part.gameObject.layer), part.name);
            Assert.IsNotNull(Showing("Clash Ring")[0].sharedMaterial, "with its material");
            Assert.IsNotNull(Showing("Clash Burst")[0].sharedMaterial, "with its material");

            rings.Step(ClashRings.LIFE - 0.05f);
            Assert.AreEqual(1, Showing("Clash Ring").Length);
            rings.Step(0.1f);
            Assert.IsEmpty(Showing("Clash Ring"));
            Assert.IsEmpty(Showing("Clash Burst"));
        }

        [Test]
        public void ManyAtOnce_UseTheOldest()
        {
            Street();
            ClashRings rings = ClashRings.Ready();
            for (int i = 0; i < ClashRings.POOL + 2; i++)
                rings.Show(new Vector3(i, 1f, 0f), Vector3.right, Color.red, Color.blue);
            Assert.AreEqual(ClashRings.POOL, Showing("Clash Ring").Length);
        }

        [Test]
        public void InTheAir_NoRing_OnlyTheBurst()
        {
            Street();
            ClashRings.Ready().Show(Vector3.up * 6f, Vector3.right, Color.red, Color.blue);
            Assert.IsEmpty(Showing("Clash Ring"));
            Assert.AreEqual(1, Showing("Clash Burst").Length);
        }

        [Test]
        public void ReduceMotion_LeavesTheFlashOut()
        {
            Street();
            ClashRings.Ready().Show(Vector3.up, Vector3.right, Color.red, Color.blue);
            Assert.AreEqual(1f, Block(Showing("Clash Burst")[0]).GetFloat("_Flash"));
            ClashRings.Ready().Step(5f);
            Comfort.ReduceMotion = true;
            ClashRings.Ready().Show(Vector3.up, Vector3.right, Color.red, Color.blue);
            Assert.AreEqual(0f, Block(Showing("Clash Burst")[0]).GetFloat("_Flash"));
            Assert.AreEqual(1, Showing("Clash Ring").Length, "the ring stays");
        }

        [Test]
        public void Destroyed_TheNextClashMakesThemAgain()
        {
            Street();
            Object.DestroyImmediate(ClashRings.Ready().gameObject);
            ClashRings.Ready().Show(Vector3.up, Vector3.right, Color.red, Color.blue);
            Assert.AreEqual(1, Showing("Clash Ring").Length);
        }
    }
}
