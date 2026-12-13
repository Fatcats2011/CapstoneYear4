using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    public class StealReachTests
    {
        // Centres of two scooters: each trigger is a capsule of the half-axis, so they meet at twice it
        const float SIDE = 2f * StealReach.SIDE_RADIUS;
        const float FRONT = 2f * StealReach.FRONT_RADIUS;

        [Test]
        public void DeadAhead_ReachesTheFrontRadius_NotBeyond()
        {
            Assert.IsTrue(StealReach.Inside(new Vector3(0f, 0f, FRONT - 0.01f)));
            Assert.IsFalse(StealReach.Inside(new Vector3(0f, 0f, FRONT + 0.01f)));
        }

        [Test]
        public void DeadBehind_ReachesTheSameAsAhead()
        {
            Assert.IsTrue(StealReach.Inside(new Vector3(0f, 0f, -(FRONT - 0.01f))));
            Assert.IsFalse(StealReach.Inside(new Vector3(0f, 0f, -(FRONT + 0.01f))));
        }

        [Test]
        public void ToTheSide_ReachesFurtherThanAhead()
        {
            Assert.IsTrue(StealReach.Inside(new Vector3(SIDE - 0.01f, 0f, 0f)));
            Assert.IsTrue(StealReach.Inside(new Vector3(-(SIDE - 0.01f), 0f, 0f)));
            Assert.IsFalse(StealReach.Inside(new Vector3(SIDE + 0.01f, 0f, 0f)));
            Assert.Greater(SIDE, FRONT);
        }

        [Test]
        public void TheEdgeIsAnEllipse_NotABox()
        {
            // The corner of the box around it is outside; the point on the ellipse at 45 degrees (x/a = z/b = 0.7071) is in
            Assert.IsFalse(StealReach.Inside(new Vector3(SIDE * 0.8f, 0f, FRONT * 0.8f)), "0.8 of each axis is past the curve");
            Assert.IsTrue(StealReach.Inside(new Vector3(SIDE * 0.7f, 0f, FRONT * 0.7f)));
        }

        [Test]
        public void Height_DoesntCount()
        {
            Assert.IsTrue(StealReach.Inside(new Vector3(0f, 50f, 0f)));
        }

        [Test]
        public void ReachFollowsTheThiefsFacing()
        {
            GameObject thief = new GameObject("thief");
            try
            {
                Vector3 victim = new Vector3(0f, 0f, SIDE - 0.5f); // beyond the front, inside the side
                Assert.IsFalse(StealReach.Inside(thief.transform, victim), "facing it: ahead of the thief");

                thief.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                Assert.IsTrue(StealReach.Inside(thief.transform, victim), "turned: it is now at the thief's side");
            }
            finally
            {
                Object.DestroyImmediate(thief);
            }
        }
    }
}
