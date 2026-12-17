using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>The wisps round a boosting ghost (SpiritWisps), and who sees it (BoostFlare)</summary>
    public class SpiritWispsTests
    {
        const float FRAME = 1f / 60f;
        readonly TestObjects objects = new TestObjects();
        bool reduceMotion;

        [SetUp]
        public void SetUp() { reduceMotion = Comfort.ReduceMotion; Comfort.ReduceMotion = false; }

        [TearDown]
        public void TearDown()
        {
            Comfort.ReduceMotion = reduceMotion;
            objects.DestroyAll();
        }

        SpiritWisps New() { return SpiritWisps.Make(objects.NewGameObject("Scooter").transform); }

        static MaterialPropertyBlock Block(SpiritWisps wisps)
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            wisps.Renderer.GetPropertyBlock(block);
            return block;
        }

        // Drives it at 22 m/s for some seconds and returns where it ended
        static Vector3 Drive(SpiritWisps wisps, Vector3 from, Vector3 way, bool boosting, float seconds)
        {
            for (float t = 0f; t < seconds; t += FRAME)
            {
                from += way * 22f * FRAME;
                wisps.Show(from, Vector3.forward, Color.green, boosting, FRAME);
            }
            return from;
        }

        [Test]
        public void ItOpensWithTheBoost_AndClosesAfter()
        {
            SpiritWisps wisps = New();
            Assert.IsFalse(wisps.Showing);
            Vector3 at = Drive(wisps, Vector3.zero, Vector3.forward, true, 1f);
            Assert.IsTrue(wisps.Showing);
            Assert.AreEqual(1f, Block(wisps).GetFloat("_Strength"), 0.001f);
            Assert.AreEqual(Color.green, Block(wisps).GetColor("_Colour"));
            Assert.IsNotNull(wisps.Renderer.sharedMaterial);

            at = Drive(wisps, at, Vector3.forward, false, SpiritWisps.CLOSES / 2f);
            Assert.IsTrue(wisps.Showing, "closing");
            Assert.That(Block(wisps).GetFloat("_Strength"), Is.InRange(0.2f, 0.8f));
            Drive(wisps, at, Vector3.forward, false, SpiritWisps.CLOSES);
            Assert.IsFalse(wisps.Showing);
        }

        [Test]
        public void ItOpensPastItsSize_ButNotWithReduceMotion()
        {
            Assert.AreEqual(0f, SpiritWisps.Strength(0f, 0f), 0.001f);
            Assert.Greater(SpiritWisps.Strength(SpiritWisps.OPENS, 0f), 1.1f);
            Assert.AreEqual(1f, SpiritWisps.Strength(1f, 0f), 0.001f);
            Comfort.ReduceMotion = true;
            for (float t = 0f; t < 0.5f; t += 0.01f)
                Assert.LessOrEqual(SpiritWisps.Strength(t, 0f), 1f);
        }

        [Test]
        public void ItStreamsBackTheWayItCame()
        {
            SpiritWisps wisps = New();
            Vector3 at = Drive(wisps, Vector3.zero, Vector3.right, true, 0.5f);
            Assert.Less(Vector3.Distance(Vector3.left, wisps.Back), 0.05f, wisps.Back.ToString());
            for (int i = 0; i < 30; i++)
                wisps.Show(at, Vector3.forward, Color.green, true, FRAME); // stopped by a wall
            Assert.Less(Vector3.Distance(Vector3.left, wisps.Back), 0.05f, "still, it keeps its way");
            wisps.Show(at + Vector3.forward * 80f, Vector3.forward, Color.green, true, FRAME);
            Assert.Less(Vector3.Distance(Vector3.left, wisps.Back), 0.05f, "and over a jump across the map");
        }

        [Test]
        public void ItsRibbons_FollowRoundACorner()
        {
            SpiritWisps wisps = New();
            Vector3 corner = Drive(wisps, Vector3.zero, Vector3.forward, true, 1f);
            Vector3 at = Drive(wisps, corner, Vector3.right, true, 0.15f);
            Assert.Less(Vector3.Distance(Vector3.left, wisps.Back), 0.2f, "straight behind it: " + wisps.Back);
            Vector3 end = wisps.End - corner;
            Assert.Less(end.z, -1f, "the end is still on the street before the corner: " + end);
            Assert.That(Vector3.Distance(at, wisps.End), Is.InRange(3.5f, 7.01f));
        }

        [Test]
        public void PutOut_LeavesNothing()
        {
            SpiritWisps wisps = New();
            Vector3 at = Drive(wisps, Vector3.zero, Vector3.forward, true, 0.5f);
            wisps.PutOut();
            Assert.IsFalse(wisps.Showing);
            wisps.Show(at, Vector3.forward, Color.green, false, FRAME);
            Assert.IsFalse(wisps.Showing, "and it doesn't close again");
        }

        [Test]
        public void ItsLayer_IsTheOneABoostingRivalSees()
        {
            Assert.AreEqual("RenderInPhase", LayerMask.LayerToName(New().gameObject.layer));
        }
    }
}
