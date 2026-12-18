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
    /// check over a simple corridor: walls or water 6 m either side of the line. Some tests plan once from a set state; the
    /// closed-loop ones drive the model with the planner's inputs, re-planning every 0.1 s, as the game will. Which plan wins
    /// rests on the scoring weights (starting values that Task 7 tunes), so the tests that pick a manoeuvre say so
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

        // A line from the origin along +z made of pieces, each a straight run then an arc turning (degrees, positive right)
        // over arc metres; a point every 2 m
        static List<Vector3> Track(params float[] pieces)
        {
            float total = 0f;
            for (int i = 0; i + 2 < pieces.Length; i += 3)
                total += pieces[i] + pieces[i + 2];
            var line = new List<Vector3> { Vector3.zero };
            Vector2 p = Vector2.zero;
            for (float d = BotLine.SAMPLE; d <= total + 0.001f; d += BotLine.SAMPLE)
            {
                // each 2 m step runs along the average of its ends' headings: the chord of an arc
                float mid = (HeadingAt(pieces, d - BotLine.SAMPLE) + HeadingAt(pieces, d)) * 0.5f;
                p += new Vector2(Mathf.Sin(mid * Mathf.Deg2Rad), Mathf.Cos(mid * Mathf.Deg2Rad)) * BotLine.SAMPLE;
                line.Add(new Vector3(p.x, 0f, p.y));
            }
            return line;
        }

        // The heading (degrees) d metres along a Track's pieces
        static float HeadingAt(float[] pieces, float d)
        {
            float heading = 0f, start = 0f;
            for (int i = 0; i + 2 < pieces.Length; i += 3)
            {
                float straight = pieces[i], turn = pieces[i + 1], arc = pieces[i + 2];
                if (arc > 0f)
                    heading += turn * Mathf.Clamp01((d - start - straight) / arc);
                start += straight + arc;
            }
            return heading;
        }

        // Straight along +z for lead metres, then an arc turning right through turn degrees over arc metres, then straight
        // out for tail metres
        static List<Vector3> Bend(float lead, float turn, float arc, float tail)
        {
            return Track(lead, turn, arc, tail, 0f, 0f);
        }

        // Signed distance (metres, positive right of the line's direction) from the line to p, on the ground, and the arc
        // length of the nearest point
        static float Lateral(List<Vector3> line, Vector2 p, out float along)
        {
            float best = float.MaxValue, signed = 0f, run = 0f;
            along = 0f;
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
                    along = run + ab.magnitude * u;
                }
                run += ab.magnitude;
            }
            return signed;
        }

        static float Lateral(List<Vector3> line, Vector2 p)
        {
            float along;
            return Lateral(line, p, out along);
        }

        // The road check over a corridor half wide either side of the line: what lies beyond the left and right edges, and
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

        // Drift points 5 short of tier 1 (30). With 15 a drift on the gentle bend cannot reach tier 1 counter-steering (13 points
        // a second) before it runs wide, so the model lets it go: see the task 5 report
        const float NEAR_TIER_1 = 25f;

        // Mid right-hand drift pointed straight down the line (+z) with the slide still carrying it 15 degrees left: where a
        // release sends the boost along the line. Pointed 15 degrees off the line instead, a tier 3 boost (32 m/s along the
        // heading) runs into the 6 m corridor's wall and the model lets go at once: see the task 5 report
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
                         float strength = 1f, float lateral = 0f, int from = 0)
        {
            int nearest = BotLine.Nearest(line, new Vector3(s.Position.x, 0f, s.Position.y), from);
            return planner.Plan(s, ScooterTestTuning.Prefab(), ScooterFit.Default, line, nearest, lateral, Bends(), road, strength, ROAD_Y);
        }

        // The chosen plan's predicted path, from now to the horizon
        static List<Vector2> Predicted(BotPlanner planner)
        {
            var path = new List<Vector2>();
            for (int k = 0; k <= planner.PathSteps; k++)
                path.Add(planner.PathPoint(k));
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

        /// <summary>What a closed-loop drive did</summary>
        class Drive
        {
            public float Seconds, Distance, FurthestOff, EndOff, DriftSeconds, CounterSeconds, LongestDrift;
            /// <summary>The furthest left (most negative lateral) it went</summary>
            public float MostLeft;
            public int Failures, Plans;
            public readonly List<int> ReleaseTiers = new List<int>();
            public float AverageSpeed => Distance / Seconds;
            public int Boosts => ReleaseTiers.FindAll(t => t > 0).Count;

            public override string ToString()
            {
                return string.Format("{0:F1} m in {1:F1} s ({2:F1} m/s), furthest off {3:F1} m, ends {4:F1} m off, drifting {5:F1} s "
                    + "(counter-steering {6:F1} s, longest {7:F2} s), releases at tiers [{8}], {9} of {10} plans failed",
                    Distance, Seconds, AverageSpeed, FurthestOff, EndOff, DriftSeconds, CounterSeconds, LongestDrift,
                    string.Join(",", ReleaseTiers), Failures, Plans);
            }
        }

        // Drives the model with the planner for this long, re-planning every REPLAN_FAST (as the game will at strength 1)
        static Drive DriveLoop(List<Vector3> line, Func<Vector3, Vector3, RoadHit> road, ScooterState s, float seconds, float strength = 1f)
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            var planner = new BotPlanner();
            var drive = new Drive { Seconds = seconds };
            // progress is measured on the line's own points, followed from where it was (a lap's line passes the same place twice)
            var arcs = new List<float> { 0f };
            for (int i = 1; i < line.Count; i++)
                arcs.Add(arcs[i - 1] + (line[i] - line[i - 1]).magnitude);
            int nearest = BotLine.Nearest(line, new Vector3(s.Position.x, 0f, s.Position.y), 0), first = nearest, steps = Mathf.RoundToInt(seconds / BotPlanner.STEP);
            int replanEvery = Mathf.RoundToInt(planner.ReplanEvery(strength) / BotPlanner.STEP);
            float since = 0f, driftFor = 0f;
            for (int k = 0; k < steps; k++)
            {
                nearest = BotLine.Nearest(line, new Vector3(s.Position.x, 0f, s.Position.y), nearest);
                if (k % replanEvery == 0)
                {
                    drive.Plans++;
                    if (nearest >= line.Count - 1 || !planner.Plan(s, tuning, ScooterFit.Default, line, nearest, 0f, Bends(), road, strength, ROAD_Y))
                        drive.Failures++;
                    since = 0f;
                }
                ScooterInput input = planner.Input(since);
                if (s.DriftSide != 0)
                {
                    drive.DriftSeconds += BotPlanner.STEP;
                    driftFor += BotPlanner.STEP;
                    drive.LongestDrift = Mathf.Max(drive.LongestDrift, driftFor);
                    if (input.Steer * s.DriftSide < -0.2f)
                        drive.CounterSeconds += BotPlanner.STEP;
                }
                int sideBefore = s.DriftSide;
                float pointsBefore = s.DriftPoints;
                ScooterModel.Step(ref s, input, tuning, ScooterFit.Default, BotPlanner.STEP);
                if (sideBefore != 0 && s.DriftSide == 0)
                {
                    driftFor = 0f;
                    if (!input.Drift)
                        drive.ReleaseTiers.Add(ScooterModel.Tier(pointsBefore, tuning.DriftBoostThreshold));
                }
                float lateral = Lateral(line, s.Position);
                drive.FurthestOff = Mathf.Max(drive.FurthestOff, Mathf.Abs(lateral));
                drive.MostLeft = Mathf.Min(drive.MostLeft, lateral);
                since += BotPlanner.STEP;
            }
            drive.EndOff = Mathf.Abs(Lateral(line, s.Position));
            drive.Distance = arcs[BotLine.Nearest(line, new Vector3(s.Position.x, 0f, s.Position.y), nearest)] - arcs[first];
            return drive;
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
                text.AppendFormat(" [{0:F2}: drift {1} at {2} let go at tier {3}, opening {4} for {5}, boost {6}]", planner.ScoreOf(order[n]),
                    p.DriftSide, p.DriftAt, p.ReleaseTier, p.OpeningSteer, p.OpeningFor, p.Boost);
            }
            return text.ToString();
        }

        // The most the chosen plan steers out of a drift on this side (most negative stick times side) while still drifting,
        // over the inputs kept for the driver (REPLAN_SLOW and a step): the tail picks in, neutral or counter step by step
        static float MostCounter(BotPlanner planner, int side)
        {
            float most = 0f;
            for (int k = 0; k < BotPlanner.KeptSteps; k++)
            {
                ScooterInput input = planner.Input(k * BotPlanner.STEP);
                if (input.Drift)
                    most = Mathf.Min(most, input.Steer * side);
            }
            return most;
        }

        static float Nz(float v)
        {
            return float.IsNaN(v) ? float.NegativeInfinity : v;
        }

        // The best score among the candidates that drift (or do not)
        static float BestWhere(BotPlanner planner, bool drifting)
        {
            return BestWhere(planner, p => (p.DriftSide != 0) == drifting);
        }

        // The best score among the candidates whose decision passes the test
        static float BestWhere(BotPlanner planner, Func<PlanShape, bool> which)
        {
            float best = float.NegativeInfinity;
            for (int i = 0; i < planner.Candidates; i++)
                if (which(planner.ShapeOf(i)))
                    best = Mathf.Max(best, Nz(planner.ScoreOf(i)));
            return best;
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
            for (int i = 0; i < planner.Candidates; i++)
                if (planner.ShapeOf(i).Boost)
                    Assert.IsTrue(float.IsNaN(planner.ScoreOf(i)), "the boost plan is ruled out by the water straight on");
            foreach (Vector2 p in Predicted(planner))
                Assert.Less(p.y, 60f, "the chosen plan itself stays short of the pond");
        }

        [Test]
        public void Plan_Gate_IsDrivenThrough_NotJustPast()
        {
            // an order 2 m to the right of a straight line, the scooter 2 m left of it: without the gate it goes by too far off
            var line = Straight(200f);
            Vector2 gate = new Vector2(2f, 35f);
            var planner = new BotPlanner { Gate = gate, GateReach = 2.5f };
            Assert.IsTrue(Plan(planner, At(-2f, 10f, 22f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            float nearest = float.MaxValue;
            foreach (Vector2 p in Predicted(planner))
                nearest = Mathf.Min(nearest, (p - gate).magnitude);
            Assert.LessOrEqual(nearest, 2.7f, "through the gate" + Top(planner));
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
        public void Plan_SharpBend_HoldsDriftThroughIt_AndReleasesOnTheExit()
        {
            var line = Bend(40f, 90f, BotBends.ARC, 80f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            Drive drive = DriveLoop(line, road, At(0f, 0f, 24f, 0f), 4f);
            string text = drive.ToString();
            Assert.GreaterOrEqual(drive.LongestDrift, 0.5f, "held a drift for half a second or more: " + text);
            Assert.IsTrue(drive.ReleaseTiers.Exists(t => t >= 1), "a drift boost was paid: " + text);
            Assert.LessOrEqual(drive.FurthestOff, HALF_WIDTH, "never left the corridor: " + text);
            Assert.LessOrEqual(drive.EndOff, 3f, "exits on the line: " + text);
        }

        [Test]
        public void Plan_GentleBend_StartsADrift()
        {
            // a drift is planned on a gentle bend too, not only a sharp one: 30 degrees over 30 m at 20 m/s. Weight-sensitive
            var line = Bend(10f, 30f, 30f, 60f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, At(0f, 0f, 20f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            Assert.AreEqual(1, planner.Chosen.DriftSide, Top(planner));
        }

        [Test]
        public void Plan_MidDrift_GentleBend_CounterSteers()
        {
            // weight-sensitive (W_CHARGE against the heading and off-line costs). Drifting right, turned 25 degrees in, on a
            // line that bends 15 degrees right over 30 m
            var line = Bend(5f, 15f, 30f, 60f);
            ScooterState s = Drifting(At(0f, 0f, 20f, 25f, 0f), 1, NEAR_TIER_1);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, s, line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            ScooterInput input = planner.Input(0f);
            string top = Top(planner);
            Assert.IsTrue(input.Drift, top);
            Assert.Less(MostCounter(planner, 1), -0.2f, "counter-steers within REPLAN_SLOW: " + top);
        }

        [Test]
        public void Plan_MidDrift_GentleBend_NotOverTurned_KeepsTheDrift()
        {
            // drifting right on a line that bends 15 degrees right over 30 m, turned 15 degrees in, 5 points short of tier 1: it
            // keeps the drift for its boost rather than letting go. (Not turned too far, so the tail holds the stick neutral or
            // in, not counter: the drift's push is 18 degrees outside its heading.) Weight-sensitive (W_CHARGE)
            var line = Bend(5f, 15f, 30f, 60f);
            ScooterState s = Drifting(At(0f, 0f, 20f, 15f, 0f), 1, NEAR_TIER_1);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, s, line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            string top = Top(planner) + " held " + BestWhere(planner, true) + " let go " + BestWhere(planner, false);
            Assert.IsTrue(planner.Input(0f).Drift, "keeps the drift: " + top);
            Assert.AreEqual(1, planner.Chosen.DriftSide, top);
        }

        [Test]
        public void Plan_MidDrift_FewPoints_GentleBend_ReleasesRatherThanRunWide()
        {
            // the same bend turned 25 degrees in with only 15 points: counter-steering charges 13 points a second and still turns
            // the heading 34 degrees a second at 20 m/s, so a held drift runs wide into the wall before tier 1. The model lets go
            var line = Bend(5f, 15f, 30f, 60f);
            ScooterState s = Drifting(At(0f, 0f, 20f, 25f, 0f), 1, 15f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, s, line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            float held = BestWhere(planner, true), letGo = BestWhere(planner, false);
            string text = "held " + held.ToString("F2") + ", let go " + letGo.ToString("F2") + Top(planner);
            Assert.IsFalse(planner.Input(0f).Drift, text);
            Assert.Greater(letGo, held, text);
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
        public void ClosedLoop_LongStraight_DoesNotDrift_BecauseItDoesNotPay()
        {
            // the person drifts on near-straights (34% of their drifts turn under 30 degrees). In the model it does not pay on a
            // dead straight: 6 s from 20 m/s in a wide corridor, the planner never drifts, and covers at least as much ground as
            // a scripted drift chain (drift in, hold to tier 1, let go, straighten, the other way, repeat)
            var line = Straight(400f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall, null, 15f);
            ScooterState start = At(0f, 10f, 20f, 0f);
            Drive drive = DriveLoop(line, road, start, 6f);
            float chained;
            int boosts;
            DriftChain(start, 6f, out chained, out boosts);
            string text = "planner " + drive + "; scripted drift chain " + chained.ToString("F1") + " m with " + boosts + " drift boosts";
            Assert.AreEqual(0f, drive.DriftSeconds, text);
            Assert.GreaterOrEqual(drive.Distance, chained, text);
        }

        // A scripted drift chain down a straight along +z: press a drift with the stick in, hold the stick in (counter past 20
        // degrees) until tier 1, let go, steer straight for 0.4 s, then the same the other way. Out: metres gained along +z
        static void DriftChain(ScooterState s, float seconds, out float distance, out int boosts)
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            float startZ = s.Position.y, phase = 0f;
            int side = 1;
            bool drifting = true;
            boosts = 0;
            for (int k = 0; k < Mathf.RoundToInt(seconds / BotPlanner.STEP); k++)
            {
                var input = new ScooterInput { Accelerate = 1f };
                if (drifting)
                {
                    input.Drift = true;
                    input.Steer = s.DriftSide == 0 || side * Mathf.DeltaAngle(0f, s.Heading) < 20f ? side : -side;
                    if (s.DriftSide != 0 && ScooterModel.Tier(s.DriftPoints, tuning.DriftBoostThreshold) >= 1)
                    {
                        input.Drift = false;
                        drifting = false;
                        phase = 0f;
                        boosts++;
                    }
                }
                else
                {
                    input.Steer = Mathf.Clamp((-Mathf.DeltaAngle(0f, s.Heading) - 2f * s.Position.x) / 25f, -1f, 1f);
                    phase += BotPlanner.STEP;
                    if (phase >= 0.4f)
                    {
                        drifting = true;
                        side = -side;
                    }
                }
                ScooterModel.Step(ref s, input, tuning, ScooterFit.Default, BotPlanner.STEP);
            }
            distance = s.Position.y - startZ;
        }

        [Test]
        public void Margin_GrowsWithTime_NotWithThePlansHorizon()
        {
            // the model's errors were measured at 1.5 s, so a check t seconds in widens by error x t / 1.5 whatever the plan's
            // own horizon (strength 0 looks ahead 0.6 s, strength 1 1.5 s). Seen from the road check: on the line, straight on,
            // the first check (0.3 s in) of the first plan is widened by the median margin for 0.3 s at either strength
            Assert.AreEqual(ScooterFit.MEDIAN_ERROR * 0.3f / ScooterFit.TRUSTED_HORIZON, BotPlanner.Margin(0.3f, false), 1e-6f);
            Assert.AreEqual(ScooterFit.RELEASE_ERROR * 0.3f / ScooterFit.TRUSTED_HORIZON, BotPlanner.Margin(0.3f, true), 1e-6f);
            var line = Straight(200f);
            foreach (float strength in new[] { 1f, 0f })
            {
                float first = float.NaN;
                Func<Vector3, Vector3, RoadHit> road = (from, to) =>
                {
                    if (float.IsNaN(first))
                        first = to.x;
                    return RoadHit.Clear;
                };
                var planner = new BotPlanner();
                Assert.IsTrue(Plan(planner, At(0f, 10f, 20f, 0f), line, road, strength));
                Assert.AreEqual(BotPlanner.Margin(BotPlanner.ROAD_CHECK_EVERY, false), Mathf.Abs(first), 1e-4f, "strength " + strength);
            }
        }

        [Test]
        public void Plan_ReleasingADriftNearWater_IsRuledOut_WhereHoldingOrNotDriftingIsNot()
        {
            // a right-hand bend with water a varying distance outside the line (left) and a wall 6 m inside. Somewhere, a plan
            // that lets go of a drift is ruled out though its own path keeps more than the median margin (the most a plan that
            // does not let go is widened by) clear of the water, while a held drift or no drift is still allowed: the release
            // margin is what ruled it out. The chosen plan is never one ruled out
            var line = Bend(20f, 90f, 20f, 60f);
            ScooterState s = Drifting(At(0f, 6f, 22f, 15f, 0f), 1, 80f);
            string found = null;
            for (float water = 3f; water <= 15f && found == null; water += 0.25f)
            {
                float edge = water;
                Func<Vector3, Vector3, RoadHit> road = (from, to) =>
                {
                    RoadHit worst = RoadHit.Clear;
                    Vector2 a = new Vector2(from.x, from.z), b = new Vector2(to.x, to.z);
                    int samples = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude));
                    for (int n = 1; n <= samples; n++)
                    {
                        float lateral = Lateral(line, Vector2.Lerp(a, b, (float)n / samples));
                        RoadHit hit = lateral < -edge ? RoadHit.Water : lateral > HALF_WIDTH ? RoadHit.Wall : RoadHit.Clear;
                        if (hit > worst)
                            worst = hit;
                    }
                    return worst;
                };
                var planner = new BotPlanner();
                if (!Plan(planner, s, line, road))
                    continue;
                bool otherAllowed = false;
                for (int i = 0; i < planner.Candidates; i++)
                {
                    PlanShape p = planner.ShapeOf(i);
                    if (!float.IsNaN(planner.ScoreOf(i)) && (p.DriftSide == 0 && p.OpeningFor == 0f && p.LiftFor == 0f || p.ReleaseTier == PlanShape.NEVER))
                        otherAllowed = true;
                }
                for (int i = 0; i < planner.Candidates && otherAllowed; i++)
                {
                    PlanShape p = planner.ShapeOf(i);
                    if (p.DriftSide != 1 || p.ReleaseTier == PlanShape.NEVER || !float.IsNaN(planner.ScoreOf(i)))
                        continue;
                    float clearance = float.MaxValue;
                    for (int k = 0; k <= planner.StepsOf(i); k++)
                        clearance = Mathf.Min(clearance, edge + Lateral(line, planner.PathPointOf(i, k)));
                    if (clearance > BotPlanner.Margin(BotPlanner.HORIZON, false))
                        found = "water " + edge + " m out: plan " + i + " (let go at tier " + p.ReleaseTier + ") ruled out with "
                            + clearance.ToString("F2") + " m clear" + Top(planner);
                }
                Assert.IsFalse(float.IsNaN(planner.Score));
            }
            Assert.IsNotNull(found, "no water distance where only the release margin rules a release out");
        }

        [Test]
        public void ClosedLoop_BendWithWaterOutside_NeverLeavesTheRoad()
        {
            // 50 seeded starts driven closed-loop for 3 s through a right-hand bend with water 6 m outside (left) and a wall
            // inside: the simulated scooter, not the planner's prediction, never goes into the water
            var line = Bend(20f, 90f, 20f, 60f);
            var road = Corridor(line, RoadHit.Water, RoadHit.Wall);
            var random = new System.Random(20261202);
            for (int n = 0; n < 50; n++)
            {
                int index = random.Next(0, 10);
                Vector3 on = line[index], next = line[index + 1];
                Vector2 dir = new Vector2(next.x - on.x, next.z - on.z).normalized;
                Vector2 right = new Vector2(dir.y, -dir.x);
                Vector2 p = new Vector2(on.x, on.z) + right * (float)(random.NextDouble() * 4.0 - 2.0);
                float travel = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + (float)(random.NextDouble() * 20.0 - 10.0);
                ScooterState s = At(p.x, p.y, 12f + (float)random.NextDouble() * 14f, travel);
                if (random.NextDouble() < 0.5)
                    s.BoostRechargeLeft = 0f;
                if (random.NextDouble() < 0.3)
                {
                    s = Drifting(s, 1, (float)random.NextDouble() * 60f);
                    s.Heading += 20f;
                }
                Drive drive = DriveLoop(line, road, s, 3f);
                Assert.GreaterOrEqual(drive.MostLeft, -HALF_WIDTH, "start " + n + ": " + drive);
            }
        }

        [Test]
        public void Plan_Lift_ChosenWhenTooFastForANearBend()
        {
            // 30 m/s with a 90 degree bend over 8 m 10 m ahead: lifting now (not only when the bend speeds say) is the best plan
            var line = Track(10f, 90f, 8f, 60f, 0f, 0f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, At(0f, 0f, 30f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            string text = "best without a lift " + BestWhere(planner, p => p.LiftFor == 0f).ToString("F2") + Top(planner);
            Assert.Greater(planner.Chosen.LiftFor, 0f, text);
            Assert.AreEqual(0f, planner.Input(0f).Accelerate, text);
        }

        [Test]
        public void Plan_DelayedPress_ChosenWhenTheBendIsFurther()
        {
            // 30 m/s with the same bend 45 m ahead: a drift into it, pressed later rather than now, is the best plan
            var line = Track(45f, 90f, 8f, 60f, 0f, 0f);
            var planner = new BotPlanner();
            Assert.IsTrue(Plan(planner, At(0f, 0f, 30f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            string text = "best pressed now " + BestWhere(planner, p => p.DriftSide != 0 && p.DriftAt == 0f).ToString("F2") + Top(planner);
            Assert.AreEqual(1, planner.Chosen.DriftSide, text);
            Assert.Greater(planner.Chosen.DriftAt, 0f, text);
            Assert.IsFalse(planner.Input(0f).Drift, text);
        }

        // The map's streets where the bots drive (Task 7b, BotDriverPlayTests.Road_Widths_WhereTheBotsDrive over three bench
        // matches, 614 samples): the Scooter NavMesh square to the way a bot was going is 11.2 m wide at the 10th
        // percentile, 12.8 m at the 25th, 23.3 m at the median. The NavMesh stops the agent's radius (1 m) short of a kerb or
        // wall, so the street itself is 2 m wider. The lap's corridor is the 25th percentile street: its road check meets a
        // wall at the NavMesh's edge, LAP_ROAD_HALF either side, and the scooter has left the street past LAP_STREET_HALF
        const float LAP_ROAD_HALF = 6.4f, LAP_STREET_HALF = 7.4f;

        [Test]
        public void ClosedLoop_Lap_BeatsOpenLoopBaseline()
        {
            // a square circuit (four 90 degree bends, 15 m arcs, 60 m straights) driven for 20 s from 20 m/s, on a street as
            // wide as a narrow one of the map's (LAP_ROAD_HALF). It never leaves the street and beats 20 m/s. The line runs
            // on for 2.5 laps (780 m), past where 20 s at 30 m/s and a plan's reach take it: at its end the planner has
            // nothing to follow. The person averages 24.3 m/s overall and 23.8 in sharp turns
            var line = Track(30f, 90f, 15f, 60f, 90f, 15f, 60f, 90f, 15f, 60f, 90f, 15f, 60f, 90f, 15f, 60f, 90f, 15f,
                60f, 90f, 15f, 60f, 90f, 15f, 60f, 90f, 15f, 60f, 90f, 15f, 60f, 0f, 0f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall, null, LAP_ROAD_HALF);
            Drive drive = DriveLoop(line, road, At(0f, 2f, 20f, 0f), 20f);
            string text = drive + ", drift boosts a minute " + (drive.Boosts * 3f).ToString("F1")
                + ", counter-steering " + (drive.DriftSeconds > 0f ? drive.CounterSeconds / drive.DriftSeconds * 100f : 0f).ToString("F0") + "% of drift time";
            Assert.Greater(drive.AverageSpeed, 20f, text);
            Assert.LessOrEqual(drive.FurthestOff, LAP_STREET_HALF, text);
            Assert.Pass(text);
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
                foreach (Vector2 q in Predicted(planner))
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

        // A road up a steady slope: a check whose points are 3 m or more off its height reads as water, as the game's does
        static Func<Vector3, Vector3, RoadHit> Slope(float rise)
        {
            return (from, to) => Mathf.Abs(from.y - from.z * rise) > 3f || Mathf.Abs(to.y - to.z * rise) > 3f ? RoadHit.Water : RoadHit.Clear;
        }

        [Test]
        public void Plan_OnAHill_DrivesOn_WithHills([Values(0.25f, -0.25f)] float rise)
        {
            var line = Straight(200f);
            for (int i = 0; i < line.Count; i++)
                line[i] += Vector3.up * (line[i].z * rise);
            ScooterState s = At(0f, 0f, 20f, 0f);
            // as it was: every plan that drives on is ruled out, and what is left (if anything) lifts
            var before = new BotPlanner();
            if (Plan(before, s, line, Slope(rise)))
                Assert.AreEqual(0f, before.Input(0f).Accelerate, Top(before));
            var planner = new BotPlanner { Hills = true };
            Assert.IsTrue(Plan(planner, s, line, Slope(rise)));
            Assert.AreEqual(1f, planner.Input(0f).Accelerate, Top(planner));
        }

        [Test]
        public void Plan_OnlyCoastingLeft_IsNoPlan_WithHills()
        {
            // water 12 m ahead all across an open road: only coasting to a stop survives, and the line runs on past it
            var line = Straight(200f);
            Func<Vector3, Vector3, RoadHit> road = (from, to) => to.z > 6f ? RoadHit.Water : RoadHit.Clear;
            ScooterState s = At(0f, 0f, 7f, 0f);
            var before = new BotPlanner();
            bool found = Plan(before, s, line, road);
            float ends = found ? (before.PathPoint(before.PathSteps) - before.PathPoint(before.PathSteps - 1)).magnitude / BotPlanner.STEP : 0f;
            var planner = new BotPlanner { Hills = true };
            Assert.IsFalse(Plan(planner, s, line, road), "before: found " + found + ", ending at " + ends + " m/s" + Top(planner));
            Assert.IsFalse(planner.HasPlan);
        }

        [Test]
        public void Plan_Throttle_FlatOutIsAlwaysAChoice()
        {
            // faster than the bend ahead allows: without the trial every plan lifts at once
            var line = Track(10f, 120f, 8f, 60f, 0f, 0f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState s = At(0f, 0f, 34f, 0f);
            var before = new BotPlanner();
            Plan(before, s, line, road);
            for (int i = 0; i < before.Candidates; i++)
                Assert.Less(before.InputOf(i, 0).Accelerate, 1f, "candidate " + i);
            var planner = new BotPlanner { Throttle = true };
            Assert.IsTrue(Plan(planner, s, line, road));
            bool flatOut = false;
            for (int i = 0; i < planner.Candidates; i++)
                flatOut |= planner.ShapeOf(i).DriftSide == 0 && !planner.ShapeOf(i).Boost && planner.InputOf(i, 0).Accelerate == 1f;
            Assert.IsTrue(flatOut, "flat out is there to choose" + Top(planner));
        }

        [Test]
        public void Plan_Drifts_DryVergeCosts_WaterStillRulesOut()
        {
            // the road ends 1 m left of the line, and the scooter is heading over that edge
            var line = Straight(200f);
            ScooterState s = At(0f, 10f, 20f, -20f);
            var dry = new BotPlanner { Drifts = true };
            Assert.IsTrue(Plan(dry, s, line, Corridor(line, RoadHit.Verge, RoadHit.Wall, null, 1f)), "over dry ground it drives on");
            var wet = new BotPlanner { Drifts = true };
            bool found = Plan(wet, s, line, Corridor(line, RoadHit.Water, RoadHit.Wall, null, 1f));
            Assert.IsTrue(!found || float.IsNaN(wet.ScoreOf(0)), "over water it does not");
            Assert.AreEqual(0, CountRuledOut(dry), "nothing ruled out over dry ground");
            Assert.Greater(CountRuledOut(wet), 0);
        }

        static int CountRuledOut(BotPlanner planner)
        {
            int ruled = 0;
            for (int i = 0; i < planner.Candidates; i++)
                if (float.IsNaN(planner.ScoreOf(i)))
                    ruled++;
            return ruled;
        }

        [Test]
        public void Plan_Drifts_NonePressedNow_TooSlowForTheGame()
        {
            var line = Bend(10f, 90f, BotBends.ARC, 60f);
            var planner = new BotPlanner { Drifts = true };
            Assert.IsTrue(Plan(planner, At(0f, 0f, 5f, 0f), line, Corridor(line, RoadHit.Wall, RoadHit.Wall)));
            for (int i = 0; i < planner.Candidates; i++)
                Assert.IsTrue(planner.ShapeOf(i).DriftSide == 0 || planner.ShapeOf(i).DriftAt > 0f, "candidate " + i);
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
            // on the line, with it moved 3 m right (passing a rival on the left) and 3 m left: the tail follows the moved line
            var line = Straight(200f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState s = At(0f, 10f, 15f, 0f);

            var right = new BotPlanner();
            Assert.IsTrue(Plan(right, s, line, road, 1f, 3f));
            List<Vector2> toRight = Predicted(right);
            var left = new BotPlanner();
            Assert.IsTrue(Plan(left, s, line, road, 1f, -3f));
            List<Vector2> toLeft = Predicted(left);

            Assert.Greater(toRight[toRight.Count - 1].x, 1f, "ends right of the line" + Top(right));
            Assert.Less(toLeft[toLeft.Count - 1].x, -1f, "ends left of the line" + Top(left));
        }

        [Test]
        public void Plan_CandidateCount_IsAtMost40()
        {
            var line = Straight(200f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState charged = At(0f, 10f, 15f, 0f);
            charged.BoostRechargeLeft = 0f;
            ScooterState drifting = Drifting(At(0f, 10f, 20f, 15f, 0f), 1, 10f);
            foreach (ScooterState s in new[] { charged, drifting })
            {
                var planner = new BotPlanner();
                Assert.IsTrue(Plan(planner, s, line, road));
                Assert.IsTrue(Plan(planner, Follow(planner, s, 0.1f), line, road)); // with the carried plan
                Assert.LessOrEqual(planner.Candidates, 40);
                Assert.Greater(planner.Candidates, 5);
            }
        }

        [Test]
        public void Plan_NoCandidateBrakes()
        {
            // the model's braking is unfitted (ScooterModel.BRAKE_DECAY), so no plan may use the brake
            var line = Bend(15f, 90f, BotBends.ARC, 60f);
            var road = Corridor(line, RoadHit.Wall, RoadHit.Wall);
            ScooterState fast = At(0f, 0f, 30f, 0f);
            fast.BoostRechargeLeft = 0f;
            foreach (ScooterState s in new[] { fast, Drifting(At(0f, 0f, 28f, 15f, 0f), 1, 40f) })
                foreach (float strength in new[] { 0f, 0.4f, 1f })
                {
                    var planner = new BotPlanner();
                    Plan(planner, s, line, road, strength);
                    for (int i = 0; i < planner.Candidates; i++)
                        for (int k = 0; k < BotPlanner.KeptSteps; k++)
                            Assert.AreEqual(0f, planner.InputOf(i, k).Brake, "candidate " + i + " step " + k);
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
                + planner.Candidates + " candidates, " + planner.RoadChecks + " road checks");
        }
    }
}
