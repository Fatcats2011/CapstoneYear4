using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The racing line a CPU driver follows (BotLine): path corners smoothed into a line that keeps off the corners, a
    /// look-ahead point on it, the speed its bends allow, and room to pass a rival ahead
    /// </summary>
    public class BotLineTests
    {
        static List<Vector3> RightAngle()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { new Vector3(0, 0, 0), new Vector3(0, 0, 30), new Vector3(30, 0, 30) }, line);
            return line;
        }

        static float Length(List<Vector3> line)
        {
            float total = 0f;
            for (int i = 1; i < line.Count; i++)
                total += (line[i] - line[i - 1]).magnitude;
            return total;
        }

        [Test]
        public void Build_RightAngle_KeepsOffTheInsideEdge()
        {
            List<Vector3> line = RightAngle();
            Vector3 corner = new Vector3(0, 0, 30);
            Vector3 nearest = line[0];
            foreach (Vector3 p in line)
                if ((p - corner).magnitude < (nearest - corner).magnitude)
                    nearest = p;

            Assert.GreaterOrEqual((nearest - corner).magnitude, 1f, "the line keeps off the corner point");
            Assert.Less(nearest.x, 0f, "on the outside of the turn");
            Assert.Greater(nearest.z, 30f, "on the outside of the turn");
            Assert.AreEqual(Vector3.zero, line[0]);
            Assert.AreEqual(new Vector3(30, 0, 30), line[line.Count - 1]);
            for (int i = 2; i < line.Count; i++)
                Assert.LessOrEqual(Vector3.Angle(line[i - 1] - line[i - 2], line[i] - line[i - 1]), 30f, "smooth at point " + i);
        }

        [Test]
        public void Build_ThroughACorner_PassesRightOverIt_AndSaysWhereCornersAre()
        {
            var corners = new List<Vector3> { Vector3.zero, new Vector3(0, 0, 30), new Vector3(30, 0, 30), new Vector3(30, 0, 60) };
            var line = new List<Vector3>();
            var at = new List<int>();
            BotLine.Build(corners, line, 1, at);

            Assert.AreEqual(corners.Count, at.Count);
            Assert.AreEqual(corners[1], line[at[1]], "the order it runs through is on the line");
            Assert.AreNotEqual(corners[2], line[at[2]], "any other corner is still kept off");
            Assert.AreEqual(line.Count - 1, at[3]);

            BotLine.Straight(corners, line, at);
            for (int i = 0; i < corners.Count; i++)
                Assert.AreEqual(corners[i], line[at[i]]);
            for (int i = 1; i < line.Count; i++)
                Assert.LessOrEqual((line[i] - line[i - 1]).magnitude, BotLine.SAMPLE + 0.01f);
        }

        [Test]
        public void Ease_OpensTheBend_InsideTheRoad_AndStillRunsThroughTheOrder()
        {
            // a street 12 m wide turning right, the line close to its inside corner
            bool Road(Vector3 p) => (Mathf.Abs(p.x - -4f) <= 6f && p.z <= 46f) || (Mathf.Abs(p.z - 40f) <= 6f && p.x >= -10f);
            float Room(Vector3 a, Vector3 b)
            {
                float far = (b - a).magnitude;
                for (float d = 0f; d < far; d += 0.1f)
                    if (!Road(a + (b - a) * (d / far)))
                        return d;
                return far;
            }
            float Sharpest(List<Vector3> l)
            {
                float most = 0f;
                for (int i = 4; i < l.Count - 4; i++)
                    most = Mathf.Max(most, Vector3.Angle(l[i] - l[i - 4], l[i + 4] - l[i]));
                return most;
            }
            var line = new List<Vector3>();
            var at = new List<int>();
            var corners = new List<Vector3> { Vector3.zero, new Vector3(1, 0, 35), new Vector3(50, 0, 35), new Vector3(80, 0, 40) };
            BotLine.Build(corners, line, 2, at);
            float before = Sharpest(line);
            BotLine.Straight(corners, line, at);
            BotLine.Ease(line, Vector3.forward, at[2], Room);

            Assert.Less(Sharpest(line), before - 8f, "a wider bend than the smoothed line's");
            Assert.LessOrEqual((line[at[2]] - new Vector3(50, 0, 35)).magnitude, BotLine.THROUGH_CLEAR + 1e-3f);
            foreach (Vector3 p in line)
                Assert.IsTrue(Road(p), "on the road at " + p);
        }

        [Test]
        public void StillGood_OnlyNearTheLine_GoingItsWay_BeforeItsEnd()
        {
            var line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 40) }, line);
            Vector3 along = new Vector3(0, 0, 20), across = new Vector3(20, 0, 0);

            Assert.IsTrue(BotLine.StillGood(line, 5, line[5] + Vector3.right * 4f, along));
            Assert.IsFalse(BotLine.StillGood(line, 5, line[5] + Vector3.right * 6f, along), "knocked off it");
            Assert.IsFalse(BotLine.StillGood(line, 5, line[5], across * 0.5f - along), "going back along it");
            Assert.IsTrue(BotLine.StillGood(line, 5, line[5], Vector3.back), "barely moving: any way");
            Assert.IsFalse(BotLine.StillGood(line, line.Count - 1, line[line.Count - 1], along), "past its end");
        }

        [Test]
        public void TurnCost_NothingForAGentleTurn_MostForFacingAbout_LessWhenSlow()
        {
            Assert.AreEqual(0f, BotLine.TurnCost(-25f, 25f));
            Assert.AreEqual(BotLine.ABOUT_TURN, BotLine.TurnCost(180f, 25f), 1e-3f);
            Assert.Less(BotLine.TurnCost(90f, 25f), BotLine.TurnCost(-150f, 25f));
            Assert.Less(BotLine.TurnCost(180f, 5f), BotLine.TurnCost(180f, 15f));
        }

        [Test]
        public void Build_NearlyStraightCorner_BarelyMoves()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 30), new Vector3(1, 0, 60) }, line);

            foreach (Vector3 p in line)
                Assert.LessOrEqual(Mathf.Abs(p.x), 1.5f);
        }

        [Test]
        public void Build_DuplicateCorner_NoBackwardShove()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 30), new Vector3(0, 0, 30), new Vector3(30, 0, 30) }, line);

            foreach (Vector3 p in line)
            {
                Assert.IsFalse(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z));
                Assert.GreaterOrEqual(p.z, 0f);
                Assert.GreaterOrEqual(p.x, -3.5f);
            }
        }

        [Test]
        public void Build_TwoCorners_StraightLine()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { new Vector3(0, 0, 0), new Vector3(0, 0, 10) }, line);

            Assert.AreEqual(Vector3.zero, line[0]);
            Assert.AreEqual(new Vector3(0, 0, 10), line[line.Count - 1]);
            for (int i = 0; i < line.Count; i++)
            {
                Assert.AreEqual(0f, line[i].x, 1e-4f);
                if (i > 0)
                    Assert.LessOrEqual((line[i] - line[i - 1]).magnitude, BotLine.SAMPLE + 0.01f);
            }
        }

        [Test]
        public void Build_OneOrNone()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { new Vector3(3, 0, 4) }, line);
            Assert.AreEqual(1, line.Count);
            Assert.AreEqual(new Vector3(3, 0, 4), line[0]);

            BotLine.Build(new List<Vector3>(), line);
            Assert.AreEqual(0, line.Count);
        }

        [Test]
        public void Build_LineThatLeavesTheRoad_IsRejected()
        {
            List<Vector3> line = RightAngle();

            Assert.IsFalse(BotLine.OnRoad(line, (a, b) => b.x > -1f), "it swings out past x = -1 round the corner");
            Assert.IsTrue(BotLine.OnRoad(line, (a, b) => true));
        }

        [Test]
        public void LookAhead_WalksAlongTheLine()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 20) }, line);

            Vector3 p = BotLine.LookAhead(line, 0, 7f);
            Assert.AreEqual(7f, p.z, 1e-3f);
            p = BotLine.LookAhead(line, 3, 5f);
            Assert.AreEqual(line[3].z + 5f, p.z, 1e-3f);
        }

        [Test]
        public void LookAhead_PastTheEnd_IsTheLastPoint()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 20) }, line);

            Assert.AreEqual(new Vector3(0, 0, 20), BotLine.LookAhead(line, 0, 500f));
        }

        [Test]
        public void Nearest_FindsThePointOnTheGround_NotBehindTheStart()
        {
            List<Vector3> line = new List<Vector3>();
            BotLine.Build(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 40) }, line);

            Assert.AreEqual(5, BotLine.Nearest(line, new Vector3(1, 9, 10.2f), 3));
            Assert.AreEqual(3, BotLine.Nearest(line, new Vector3(0, 0, 0), 5), "never more than two back");
        }

        [Test]
        public void LookDistance_GrowsWithSpeedAndSkill_Capped()
        {
            Assert.AreEqual(6f, BotLine.LookDistance(0f, 0f), 1e-4f);
            Assert.AreEqual(22f, BotLine.LookDistance(20f, 1f), 1e-4f);
            Assert.AreEqual(40f, BotLine.LookDistance(100f, 1f), 1e-4f);
            Assert.AreEqual(10f, BotLine.LookDistance(-10f, 1f), 1e-4f, "reversing looks no further than standing");
            Assert.Greater(BotLine.LookDistance(20f, 0.75f), BotLine.LookDistance(20f, 0.5f));
        }

        [Test]
        public void BendSpeed_StraightIsUnlimited_HairpinIsSlow()
        {
            List<Vector3> straight = new List<Vector3>();
            BotLine.Build(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 80) }, straight);
            Assert.IsTrue(float.IsPositiveInfinity(BotLine.BendSpeed(straight, 0, 15f)));

            List<Vector3> hairpin = new List<Vector3>();
            for (int i = 0; i <= 5; i++)
                hairpin.Add(new Vector3(0, 0, i * 2f));
            Vector3 back = new Vector3(Mathf.Sin(160f * Mathf.Deg2Rad), 0, Mathf.Cos(160f * Mathf.Deg2Rad));
            for (int i = 1; i <= 15; i++)
                hairpin.Add(new Vector3(0, 0, 10f) + back * (i * 2f));
            Assert.Less(BotLine.BendSpeed(hairpin, 0, 15f), 25f);
        }

        [Test]
        public void BendSpeed_WithTable_UsesIt()
        {
            List<Vector3> line = new List<Vector3>();
            for (int i = 0; i <= 15; i++)
                line.Add(new Vector3(0, 0, i * 2f));
            for (int i = 1; i <= 15; i++)
                line.Add(new Vector3(i * 2f, 0, 30f));

            BotBends table = new BotBends(ScooterTestTuning.Prefab(), ScooterFit.Default);
            float expected = BotBrain.SpeedFor(30f, 90f, table.SpeedAt);
            float got = BotLine.BendSpeed(line, 0, table.SpeedAt);
            Assert.AreEqual(expected, got, 1.5f, "the 90 degree bend 30 m ahead");
            Assert.Less(got, float.PositiveInfinity);
            Assert.AreEqual(BotBrain.SpeedFor(30f, 90f, (System.Func<float, float>)(_ => 12f)), Mathf.Sqrt(144f + 2f * BotBrain.SLOWING * 30f), 1e-3f);
        }

        [Test]
        public void Avoid_RivalDeadAhead_ShiftsAway()
        {
            List<Vector3> rivals = new List<Vector3> { new Vector3(0.5f, 0, 10) };
            Assert.AreEqual(-3f, BotLine.Avoid(Vector3.zero, Vector3.forward, 10f, rivals), 1e-4f);

            rivals[0] = new Vector3(-0.5f, 0, 10);
            Assert.AreEqual(3f, BotLine.Avoid(Vector3.zero, Vector3.forward, 10f, rivals), 1e-4f);
        }

        [Test]
        public void Avoid_RivalBehindOrWide_Ignored()
        {
            Assert.AreEqual(0f, BotLine.Avoid(Vector3.zero, Vector3.forward, 10f, new List<Vector3> { new Vector3(0, 0, -10) }));
            Assert.AreEqual(0f, BotLine.Avoid(Vector3.zero, Vector3.forward, 10f, new List<Vector3> { new Vector3(6, 0, 10) }));
        }

        [Test]
        public void Offset_EasesAtFourMetresASecond()
        {
            Assert.AreEqual(2f, BotLine.Offset(0f, 3f, 0.5f), 1e-4f);
            Assert.AreEqual(3f, BotLine.Offset(2.9f, 3f, 0.5f), 1e-4f, "no overshoot");
        }

        [Test]
        public void RejoinWeight_RampsOverASecond()
        {
            Assert.AreEqual(0f, BotLine.RejoinWeight(0f), 1e-4f);
            Assert.AreEqual(0.5f, BotLine.RejoinWeight(0.5f), 1e-4f);
            Assert.AreEqual(1f, BotLine.RejoinWeight(2f), 1e-4f);
        }

        [Test]
        public void RejoinWeight_FacingAwayFromLine_AimsAtLineAtOnce()
        {
            Vector3 lineHeading = Vector3.forward;
            Assert.AreEqual(1f, BotLine.RejoinWeight(0f, Vector3.back, lineHeading), 1e-4f, "facing backwards");
            Assert.AreEqual(1f, BotLine.RejoinWeight(0f, new Vector3(1f, 0f, -0.2f), lineHeading), 1e-4f, "just past 90 degrees");
            Assert.AreEqual(0f, BotLine.RejoinWeight(0f, new Vector3(1f, 0f, 0.2f), lineHeading), 1e-4f, "just inside 90 degrees: straight on");
            Assert.AreEqual(0.5f, BotLine.RejoinWeight(0.5f, Vector3.forward, lineHeading), 1e-4f, "lined up: the usual ramp");
        }
    }
}
