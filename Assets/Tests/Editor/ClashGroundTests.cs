using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The sheet a clash's shockwave lies on (ClashGround): it follows kerbs and slopes, ends at drops and building walls,
    /// and takes no notice of props
    /// </summary>
    public class ClashGroundTests
    {
        const int GROUND = 29;
        readonly TestObjects objects = new TestObjects();
        readonly Vector3[] points = new Vector3[ClashGround.POINTS];
        readonly float[] open = new float[ClashGround.POINTS];

        [TearDown]
        public void TearDown() { objects.DestroyAll(); }

        BoxCollider Box(Vector3 middle, Vector3 size, int layer)
        {
            BoxCollider box = objects.Add<BoxCollider>();
            box.transform.position = middle;
            box.size = size;
            box.gameObject.layer = layer;
            return box;
        }

        // Its top at this height, from one x to another
        void Ground(float top, float fromX, float toX) { Box(new Vector3((fromX + toX) / 2f, top - 5f, 0f), new Vector3(toX - fromX, 10f, 60f), GROUND); }

        bool Drape(Vector3 spot)
        {
            Physics.SyncTransforms();
            return ClashGround.Drape(spot, points, open, out middle);
        }
        Vector3 middle;

        // The points out along +X (spoke 0) and -X
        static int East(int step) { return step; }
        static int West(int step) { return ClashGround.SPOKES / 2 * ClashGround.STEPS + step; }
        const int LAST = ClashGround.STEPS - 1;

        [Test]
        public void LevelGround_IsFlatAndOpenAllTheWay()
        {
            Ground(1f, -30f, 30f);
            Assert.IsTrue(Drape(new Vector3(0f, 2f, 0f)));
            Assert.AreEqual(1f, middle.y, 0.001f);
            Assert.IsTrue(points.All(p => Mathf.Abs(p.y) < 0.001f));
            Assert.IsTrue(open.All(o => o == 1f));
            Assert.AreEqual(ClashGround.RADIUS, points[East(LAST)].x, 0.001f);
            Assert.AreEqual(-ClashGround.RADIUS, points[West(LAST)].x, 0.001f);
        }

        [Test]
        public void AKerb_IsClimbed()
        {
            Ground(0f, -30f, 3f);
            Ground(0.2f, 3f, 30f);
            Assert.IsTrue(Drape(Vector3.up));
            Assert.AreEqual(0.2f, points[East(LAST)].y, 0.001f);
            Assert.AreEqual(0f, points[West(LAST)].y, 0.001f);
            Assert.IsTrue(open.All(o => o == 1f));
        }

        [Test]
        public void ASlope_IsFollowed()
        {
            BoxCollider slope = Box(Vector3.zero, new Vector3(60f, 0.2f, 60f), GROUND);
            slope.transform.rotation = Quaternion.Euler(0f, 0f, 20f);
            Assert.IsTrue(Drape(Vector3.up));
            float rise = Mathf.Tan(20f * Mathf.Deg2Rad) * ClashGround.RADIUS;
            Assert.AreEqual(rise, points[East(LAST)].y, 0.02f);
            Assert.AreEqual(-rise, points[West(LAST)].y, 0.02f);
            Assert.IsTrue(open.All(o => o == 1f));
        }

        [Test]
        public void ADocksEdge_EndsIt()
        {
            Ground(2f, -30f, 4f);
            Ground(-2f, 4f, 30f); // the river bed
            Assert.IsTrue(Drape(new Vector3(0f, 3f, 0f)));
            for (int step = 0; step < ClashGround.STEPS; step++)
                Assert.AreEqual(points[East(step)].x < 4f ? 1f : 0f, open[East(step)], "at " + points[East(step)].x);
            Assert.AreEqual(1f, open[West(LAST)]);
            Assert.AreEqual(0f, points[East(LAST)].y, 0.001f, "it doesn't fall to the bed");
        }

        [Test]
        public void APlanter_OnlyInterruptsIt()
        {
            Ground(0f, -30f, 30f);
            Ground(1.2f, 4f, 7f);
            Assert.IsTrue(Drape(Vector3.up));
            for (int step = 0; step < ClashGround.STEPS; step++)
            {
                float x = points[East(step)].x;
                if (x < 4f || x > 7f)
                    Assert.AreEqual(1f, open[East(step)], "at " + x);
                Assert.AreEqual(0f, points[East(step)].y, 0.001f, "at " + x);
            }
        }

        [Test]
        public void ABuildingsWall_EndsIt()
        {
            Ground(0f, -30f, 30f);
            Box(new Vector3(9f, 5f, 0f), new Vector3(8f, 10f, 60f), WallCrossing.LAYER); // its wall at x 5
            Assert.IsTrue(Drape(Vector3.up));
            for (int step = 0; step < ClashGround.STEPS; step++)
                Assert.AreEqual(points[East(step)].x < 5f ? 1f : 0f, open[East(step)], "at " + points[East(step)].x);
            Assert.AreEqual(1f, open[West(LAST)]);
        }

        [Test]
        public void ATableOrACart_DoesNeither()
        {
            Ground(0f, -30f, 30f);
            Box(new Vector3(4f, 0.3f, 0f), new Vector3(2f, 0.6f, 2f), 0);
            Box(new Vector3(-4f, 2f, 0f), new Vector3(2f, 4f, 3f), WallCrossing.LAYER);
            Assert.IsTrue(Drape(Vector3.up));
            Assert.IsTrue(open.All(o => o == 1f));
            Assert.IsTrue(points.All(p => Mathf.Abs(p.y) < 0.001f));
        }

        [Test]
        public void AMovingPlatform_CarriesIt()
        {
            Ground(0f, -30f, 30f);
            Box(new Vector3(0f, 1.5f, 0f), new Vector3(6f, 1f, 60f), 0); // its top at 2, over the ground at 0
            Assert.IsTrue(Drape(new Vector3(0f, 3f, 0f)));
            Assert.AreEqual(2f, middle.y, 0.001f);
            Assert.AreEqual(1f, open[East(0)]);
            Assert.AreEqual(0f, open[East(LAST)], "not on the ground below");
        }

        [Test]
        public void HighInTheAir_ThereIsNone()
        {
            Ground(0f, -30f, 30f);
            Assert.IsTrue(Drape(Vector3.up * 2.9f));
            Assert.IsFalse(Drape(Vector3.up * 4f));
        }
    }
}
