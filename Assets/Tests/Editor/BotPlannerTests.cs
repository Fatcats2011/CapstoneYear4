using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;

namespace DoA.Tests
{
    /// <summary>
    /// The look-ahead planner (BotPlanner) on lines built by hand, with the prefab's tuning, the fitted model and a road
    /// check over a simple corridor: walls or water 6 m either side of the line. Which plan wins rests on the scoring
    /// weights (starting values that Task 7 tunes), so the tests that pick a manoeuvre say so
    /// </summary>
    public class BotPlannerTests
    {
        const float HALF_WIDTH = 6f;
        const float ROAD_Y = 0f;

        static BotBends cachedBends;

        static BotBends Bends()
        {
            if (cachedBends == null)
                cachedBends = new BotBends(ScooterTestTuning.Prefab(), ScooterFit.Default);
            return cachedBends;
        }

        // A straight line along +z from z = from, a point every 2 m
        static List<Vector3> Straight(float length, float from = 0f)
        {
            var line = new List<Vector3>();
            for (float z = 0f; z <= length + 0.001f; z += BotLine.SAMPLE)
                line.Add(new Vector3(0f, 0f, from + z));
            return line;
        }

        // Straight along +z for lead metres, then an arc turning right (towards +x) through turn degrees over arc metres, then
        // straight out for tail metres; a point every 2 m
        static List<Vector3> Bend(float lead, float turn, float arc, float tail)
        {
            var line = new List<Vector3>();
            Vector2 p = Vector2.zero;
            float heading = 0f;
            line.Add(Vector3.zero);
            float rate = turn / arc;
            float total = lead + arc + tail;
            for (float d = BotLine.SAMPLE; d <= total + 0.001f; d += BotLine.SAMPLE)
            {
                // the heading over this 2 m step: what the arc turns within it
                float a0 = Mathf.Clamp(d - BotLine.SAMPLE - lead, 0f, arc), a1 = Mathf.Clamp(d - lead, 0f, arc);
                float mid = heading + rate * (a1 - a0) * 0.5f;
                p += new Vector2(Mathf.Sin(mid * Mathf.Deg2Rad), Mathf.Cos(mid * Mathf.Deg2Rad)) * BotLine.SAMPLE;
                heading += rate * (a1 - a0);
                line.Add(new Vector3(p.x, 0f, p.y));
            }
            return line;
        }

        // Signed distance (metres, positive right of the line's direction) from the line to p, on the ground
        static float Lateral(List<Vector3> line, Vector2 p)
        {
            float best = float.MaxValue, signed = 0f;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Vector2 a = new Vector2(line[i].x, line[i].z), b = new Vector2(line[i + 1].x, line[i + 1].z);
                Vector2 ab = b - a;
                float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                Vector2 q = a + ab * u;
                float d = (p - q).magnitude;
                if (d < best)
                {
                    best = d;
                    float cross = ab.x * (p - q).y - ab.y * (p - q).x; // negative when p is right of ab
                    signed = cross <= 0f ? d : -d;
                }
            }
            return signed;
        }

        // The road check over a corridor HALF_WIDTH either side of the line: what lies beyond the left and right edges, and
        // optionally water wherever water(p) says (a pond across the road). Samples the stretch every metre
        static Func<Vector3, Vector3, RoadHit> Corridor(List<Vector3> line, RoadHit left, RoadHit right, Func<Vector2, bool> water = null,
                                                         float half = HALF_WIDTH)
        {
            return (from, to) =>
            {
                RoadHit worst = RoadHit.Clear;
                Vector2 a = new Vector2(from.x, from.z), b = new Vector2(to.x, to.z);
                int samples = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude));
                for (int s = 1; s <= samples; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, (float)s / samples);
                    RoadHit hit = RoadHit.Clear;
                    if (water != null && water(p))
                        hit = RoadHit.Water;
                    else
                    {
                        float lateral = Lateral(line, p);
                        if (lateral < -half) hit = left;
                        else if (lateral > half) hit = right;
                    }
                    if (hit > worst)
                        worst = hit;
                }
                return worst;
            };
        }

        static ScooterState At(float x, float z, float speed, float heading, float travel = float.NaN)
        {
            float move = float.IsNaN(travel) ? heading : travel;
            float rad = move * Mathf.Deg2Rad;
            return new ScooterState
            {
                Position = new Vector2(x, z),
                Velocity = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * speed,
                Heading = heading,
                BoostRechargeLeft = 3f, // not charged unless a test says so
            };
        }

        // Mid right-hand drift with the scooter pointed straight down the line (+z) and the slide still carrying it 15 degrees
        // left: where a release sends the boost along the line
        static ScooterState StraightAhead()
        {
            return At(1f, 10f, 20f, 0f, -15f);
        }

        static ScooterState Drifting(ScooterState s, int side, float points)
        {
            s.DriftSide = side;
            s.DriftHeld = true;
            s.DriftPoints = points;
            return s;
        }

        static bool Plan(BotPlanner planner, in ScooterState s, List<Vector3> line, Func<Vector3, Vector3, RoadHit> road,
                         float strength = 1f, float lateral = 0f)
        {
            int nearest = BotLine.Nearest(line, new Vector3(s.Position.x, 0f, s.Position.y), 0);
            return planner.Plan(s, ScooterTestTuning.Prefab(), ScooterFit.Default, line, nearest, lateral, Bends(), road, strength, ROAD_Y);
        }

        // The chosen plan rolled again from the start state through the model, as the planner rolls it: every step's position
        static List<Vector2> Rollout(BotPlanner planner, ScooterState s)
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            var path = new List<Vector2> { s.Position };
            int steps = Mathf.RoundToInt(planner.Horizon / BotPlanner.STEP);
            for (int k = 0; k < steps; k++)
            {
                ScooterModel.Step(ref s, planner.Input(k * BotPlanner.STEP), tuning, ScooterFit.Default, BotPlanner.STEP);
                path.Add(s.Position);
            }
            return path;
        }

        // The state after following the chosen plan for this long
        static ScooterState Follow(BotPlanner planner, ScooterState s, float seconds)
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            int steps = Mathf.RoundToInt(seconds / BotPlanner.STEP);
            for (int k = 0; k < steps; k++)
                ScooterModel.Step(ref s, planner.Input(k * BotPlanner.STEP), tuning, ScooterFit.Default, BotPlanner.STEP);
            return s;
        }

        // The best few candidates, for failure messages
        static string Top(BotPlanner planner)
        {
            var order = new List<int>();
            for (int i = 0; i < planner.Candidates; i++)
                order.Add(i);
            order.Sort((a, b) => Nz(planner.ScoreOf(b)).CompareTo(Nz(planner.ScoreOf(a))));
            var text = new System.Text.StringBuilder();
            for (int n = 0; n < Mathf.Min(5, order.Count); n++)
            {
                PlanShape p = planner.ShapeOf(order[n]);
                text.AppendFormat(" [{0:F2}: steer {1}/{2}@{3} centre@{8} drift {4} release {5} acc {6} boost {7}]", planner.ScoreOf(order[n]),
                    p.SteerA, p.SteerB, p.SwitchAt, p.DriftSide, p.ReleaseAt, p.Accelerate, p.Boost, p.CentreAt);
            }
            return text.ToString();
        }

        static float Nz(float v)
        {
            return float.IsNaN(v) ? float.NegativeInfinity : v;
        }

        [Test]
        public void Plan_Straight_FullThrottleNoStick()
        {
            var line = Straight(200f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, At(0f, 10f, 15f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            ScooterInput input = planner.Input(0f);
            string top = Top(planner);
            Assert.LessOrEqual(Mathf.Abs(input.Steer), 0.1f, top);
            Assert.AreEqual(1f, input.Accelerate, top);
            Assert.AreEqual(0f, input.Brake, top);
            Assert.IsFalse(input.Drift, top);
            Assert.AreEqual(0, planner.Chosen.DriftSide, top);
        }

        [Test]
        public void Plan_Straight_BoostsWhenCharged_NotWhenWaterWithin70m()
        {
            var line = Straight(200f);
            ScooterState charged = At(0f, 10f, 15f, 0f);
            charged.BoostRechargeLeft = 0f;

            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, charged, line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            Assert.IsTrue(planner.Input(0f).Boost, "clear road: boosts" + Top(planner));

            // a pond across the road 50 to 60 m ahead: beyond any plan's reach in the horizon, inside the boost's 70 m run
            var pond = Corridor(line, RoadHit.Wall, RoadHit.Wall, p => p.y > 60f && p.y < 70f);
            planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, charged, line, pond));
            Assert.IsFalse(planner.Input(0f).Boost, "water within 70 m: no boost" + Top(planner));
            foreach (Vector2 p in Rollout(planner, charged))
                Assert.Less(p.y, 60f, "the chosen plan itself stays short of the pond");
        }

        [Test]
        public void Plan_SharpBendAtSpeed_StartsDriftIntoIt()
        {
            // weight-sensitive: whether a drift beats steering round rests on W_END_SPEED, W_HEADING and W_OVERSPEED
            var line = Bend(15f, 90f, BotBends.ARC, 60f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, At(0f, 0f, 24f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            ScooterInput input = planner.Input(0f);
            string top = Top(planner);
            Assert.IsTrue(input.Drift, top);
            Assert.Greater(input.Steer, 0f, top);
        }

        [Test]
        public void Plan_GentleBend_StartsADrift()
        {
            // a drift is planned on a gentle bend too, not only a sharp one: 30 degrees over 30 m at 20 m/s, pressed with the
            // stick in and counter-steered at once. Weight-sensitive (W_HEADING, W_OFF_LINE): a short nudge comes second
            var line = Bend(10f, 30f, 30f, 60f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, At(0f, 0f, 20f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            ScooterInput input = planner.Input(0f);
            Assert.IsTrue(input.Drift, Top(planner));
            Assert.Greater(input.Steer, 0f, "pressed with the stick into the bend" + Top(planner));
            Assert.AreEqual(1, planner.Chosen.DriftSide, Top(planner));
        }

        [Test]
        public void Plan_MidDrift_GentleBend_CounterSteers()
        {
            // weight-sensitive (W_HEADING, W_CHARGE)
            var line = Bend(5f, 15f, 30f, 60f);
            // turned 10 degrees into it, the slide still straight on, 15 points banked (short of tier 1)
            ScooterState s = Drifting(At(0f, 0f, 20f, 10f, 0f), 1, 15f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, s, line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            ScooterInput input = planner.Input(0f);
            string top = Top(planner);
            Assert.Less(input.Steer, -0.2f, top);
            Assert.IsTrue(input.Drift, top);
        }

        [Test]
        public void Plan_MidDrift_ReleasesOnceTierReached_AndStraightAhead()
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            var line = Straight(200f);
            float top = BotPlanner.MaxTier(1f) * tuning.DriftBoostThreshold;
            ScooterState s = Drifting(StraightAhead(), 1, top + 1f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, s, line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            Assert.IsFalse(planner.Input(0f).Drift, Top(planner));
        }

        [Test]
        public void Plan_MidDrift_BelowTier_KeepsHolding()
        {
            // weight-sensitive: W_CHARGE against the boost a lower tier pays now
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            var line = Straight(200f);
            float top = BotPlanner.MaxTier(1f) * tuning.DriftBoostThreshold;
            ScooterState s = Drifting(StraightAhead(), 1, top - 2f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, s, line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            Assert.IsTrue(planner.Input(0f).Drift, Top(planner));
        }

        [Test]
        public void Plan_Strength0_NeverDrifts()
        {
            var line = Bend(15f, 90f, BotBends.ARC, 60f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, At(0f, 0f, 24f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall), 0f));
            Assert.IsFalse(planner.Input(0f).Drift);
            for (int i = 0; i < planner.Candidates; i++)
                Assert.AreEqual(0, planner.ShapeOf(i).DriftSide, "candidate " + i);
            Assert.AreEqual(BotPlanner.HORIZON_LEAST, planner.Horizon, 1e-4f);
        }

        [Test]
        public void MaxTier_ByStrength()
        {
            Assert.AreEqual(0, BotPlanner.MaxTier(0.1f));
            Assert.AreEqual(1, BotPlanner.MaxTier(0.3f));
            Assert.AreEqual(2, BotPlanner.MaxTier(0.6f));
            Assert.AreEqual(3, BotPlanner.MaxTier(1f));
            var planner = new BotPlanner();
            Assert.AreEqual(BotPlanner.REPLAN_SLOW, planner.ReplanEvery(0f), 1e-5f);
            Assert.AreEqual(BotPlanner.REPLAN_FAST, planner.ReplanEvery(1f), 1e-5f);
        }

        [Test]
        public void Plan_NeverCrossesWater()
        {
            // a right-hand bend with water on its outside (left) and a wall inside
            var line = Bend(20f, 90f, 20f, 60f);
            var road = Corridor(line, RoadHit.Water, RoadHit.Wall);
            var random = new System.Random(20261201);
            int planned = 0;
            for (int n = 0; n < 200; n++)
            {
                int index = random.Next(0, 16);
                Vector3 on = line[index], next = line[index + 1];
                Vector2 dir = new Vector2(next.x - on.x, next.z - on.z).normalized;
                Vector2 right = new Vector2(dir.y, -dir.x);
                float lineHeading = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                Vector2 p = new Vector2(on.x, on.z) + right * (float)(random.NextDouble() * 6.0 - 3.0);
                float travel = lineHeading + (float)(random.NextDouble() * 30.0 - 15.0);
                float speed = 8f + (float)random.NextDouble() * 18f;
                ScooterState s = At(p.x, p.y, speed, travel);
                if (random.NextDouble() < 0.5)
                    s.BoostRechargeLeft = 0f;
                if (random.NextDouble() < 0.3)
                {
                    int side = random.NextDouble() < 0.5 ? -1 : 1;
                    s = Drifting(s, side, (float)random.NextDouble() * 80f);
                    s.Heading += side * 25f;
                }

                var planner = new BotPlanner();
                if (!Plan(planner, s, line, road))
                    continue;
                planned++;
                foreach (Vector2 q in Rollout(planner, s))
                    Assert.GreaterOrEqual(Lateral(line, q), -HALF_WIDTH, "start " + n + " crosses the water at " + q + Top(planner));
            }
            Assert.Greater(planned, 150, "most starts find a plan");
        }

        [Test]
        public void Plan_AllRuledOut_ReturnsFalse()
        {
            var line = Straight(200f);
            ScooterState s = At(0f, 10f, 15f, 0f);
            Func<Vector3, Vector3, RoadHit> road = (from, to) =>
                new Vector2(to.x - s.Position.x, to.z - s.Position.y).magnitude > 2f ? RoadHit.Water : RoadHit.Clear;
            var planner = new BotPlanner();
            Assert.IsFalse(Plan(planner, s, line, road));
            Assert.IsFalse(planner.HasPlan);
            Assert.Greater(planner.Candidates, 0);
            ScooterInput input = planner.Input(0f);
            Assert.AreEqual(0f, input.Accelerate);
            Assert.IsFalse(input.Drift || input.Boost);
        }

        [Test]
        public void Plan_LineTooShort_IsInvalid()
        {
            var road = Corridor(Straight(10f), RoadHit.Wall, RoadHit.Wall);
            ScooterState s = At(0f, 0f, 15f, 0f);
            var planner = new BotPlanner();
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            Assert.IsFalse(planner.Plan(s, tuning, ScooterFit.Default, new List<Vector3>(), 0, 0f, Bends(), road, 1f, ROAD_Y));
            Assert.IsFalse(planner.Plan(s, tuning, ScooterFit.Default, new List<Vector3> { Vector3.zero }, 0, 0f, Bends(), road, 1f, ROAD_Y));
            var line = Straight(10f);
            Assert.IsFalse(planner.Plan(s, tuning, ScooterFit.Default, line, line.Count - 1, 0f, Bends(), road, 1f, ROAD_Y));
            Assert.IsFalse(planner.HasPlan);
        }

        [Test]
        public void Plan_StateJumped_DropsCarriedPlan()
        {
            var line = Straight(200f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState start = At(0f, 10f, 15f, 0f);

            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, start, line, road));
            ScooterState on = Follow(planner, start, 0.1f);
            ScooterState knocked = on;
            knocked.Position.x += BotPlanner.JUMPED + 0.5f;

            var fresh = new BotPlanner();
            Assert.IsTrue(Plan(fresh, knocked, line, road));
            int freshCount = fresh.Candidates;

            Assert.IsTrue(Plan(planner, knocked, line, road));
            Assert.AreEqual(freshCount, planner.Candidates, "the carried plan is not rolled");
            Assert.IsFalse(planner.KeptCarried);

            var steady = new BotPlanner();
            Assert.IsTrue(Plan(steady, start, line, road));
            Assert.IsTrue(Plan(steady, on, line, road));
            Assert.AreEqual(freshCount + 1, steady.Candidates, "on its predicted path the carried plan is rolled");
        }

        [Test]
        public void Plan_NearEqualPlans_KeepsTheCarriedOne()
        {
            // drifting on a gentle bend: the carried plan, moved on 0.1 s, switches and releases at times no fresh plan has
            var line = Bend(5f, 15f, 30f, 60f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState start = Drifting(At(0f, 0f, 20f, 25f, 0f), 1, 15f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, start, line, road));
            ScooterState on = Follow(planner, start, 0.1f);

            Assert.IsTrue(Plan(planner, on, line, road));
            Assert.IsTrue(planner.KeptCarried, Top(planner));
            float carriedRaw = planner.Score - BotPlanner.KEEP_BONUS;

            // the best of the fresh plans alone, from a planner with nothing carried
            var fresh = new BotPlanner();
            Assert.IsTrue(Plan(fresh, on, line, road));
            Assert.Greater(fresh.Score, carriedRaw - BotPlanner.KEEP_BONUS, "a fresh plan is near-equal to the carried one" + Top(planner));
        }

        [Test]
        public void Plan_RespectsLateralOffset()
        {
            // starting 3 m left of the line: with no offset that is on the free band, with the line moved 3 m right it is 6 m off
            var line = Straight(200f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState s = At(-3f, 10f, 15f, 0f);

            var still = new BotPlanner();
            Assert.IsTrue(Plan(still, s, line, road, 1f, 0f));
            List<Vector2> plain = Rollout(still, s);

            var passing = new BotPlanner();
            Assert.IsTrue(Plan(passing, s, line, road, 1f, 3f));
            List<Vector2> moved = Rollout(passing, s);

            float plainEnd = plain[plain.Count - 1].x, movedEnd = moved[moved.Count - 1].x;
            Assert.Greater(movedEnd, plainEnd + 1f, Top(passing));
            Assert.GreaterOrEqual(movedEnd, 3f - BotPlanner.OFF_LINE_FREE - 0.5f, "ends near the moved line" + Top(passing));
        }

        [Test]
        public void Plan_CandidateCount_IsAtMost40()
        {
            var line = Straight(200f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState charged = At(0f, 10f, 15f, 0f);
            charged.BoostRechargeLeft = 0f;
            ScooterState drifting = Drifting(At(0f, 10f, 20f, 15f, 0f), 1, 40f);
            foreach (ScooterState s in new[] { charged, drifting })
            {
                var planner = new BotPlanner();
                Assert.IsTrue(Plan(planner, s, line, road));
                Assert.IsTrue(Plan(planner, Follow(planner, s, 0.1f), line, road)); // with the carried plan
                Assert.LessOrEqual(planner.Candidates, 40);
                Assert.Greater(planner.Candidates, 10);
            }
        }

        [Test]
        public void Plan_NoCandidateBrakes()
        {
            // the model's braking is unfitted (ScooterModel.BRAKE_DECAY), so no plan may use the brake
            var line = Bend(15f, 90f, BotBends.ARC, 60f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState fast = At(0f, 0f, 24f, 0f);
            fast.BoostRechargeLeft = 0f;
            foreach (ScooterState s in new[] { fast, Drifting(At(0f, 0f, 20f, 15f, 0f), 1, 40f) })
                foreach (float strength in new[] { 0f, 0.4f, 1f })
                {
                    var planner = new BotPlanner();
                    Plan(planner, s, line, road, strength);
                    for (int i = 0; i < planner.Candidates; i++)
                        Assert.AreEqual(0f, planner.ShapeOf(i).Brake, "candidate " + i);
                }
        }

        [Test]
        public void Plan_AllocatesNothing()
        {
            var line = Bend(15f, 90f, BotBends.ARC, 60f);
            Func<Vector3, Vector3, RoadHit> road = (from, to) => to.x < -6f ? RoadHit.Water : RoadHit.Clear;
            ScooterState s = At(0f, 0f, 20f, 0f);
            s.BoostRechargeLeft = 0f;
            var planner = new BotPlanner();
            Plan(planner, s, line, road); // warm up: buffers sized, bend speed function made
            Plan(planner, s, line, road);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++)
                Plan(planner, s, line, road);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated);
            // and Unity's own allocation check (the profiler's count), in case the runtime's byte count is not kept
            Assert.That(() => { Plan(planner, s, line, road); }, UnityEngine.TestTools.Constraints.Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void Plan_Timing_Logged()
        {
            // reports the time, asserts none: the budget (about 3 ms a call at most, ideally under 1) is checked on the bench.
            // The road check is a trivial one, so this is the planner's own time; the game's NavMesh checks come on top
            var line = Bend(15f, 90f, BotBends.ARC, 60f);
            Func<Vector3, Vector3, RoadHit> road = (from, to) => to.x < -6f ? RoadHit.Water : RoadHit.Clear;
            ScooterState s = At(0f, 0f, 20f, 0f);
            s.BoostRechargeLeft = 0f;
            var planner = new BotPlanner();
            Plan(planner, s, line, road);
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < 200; i++)
                Plan(planner, s, line, road);
            clock.Stop();
            Assert.Pass("BotPlanner.Plan: " + (clock.Elapsed.TotalMilliseconds / 200.0).ToString("F3") + " ms a call over 200 calls, "
                + planner.Candidates + " candidates");
        }
    }
}
