using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    public class ScooterModelTests
    {
        const float DT = 0.02f;

        static ScooterState Cruising(float speed, float heading = 0f)
        {
            float r = heading * Mathf.Deg2Rad;
            return new ScooterState { Heading = heading, Velocity = new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * speed };
        }

        static ScooterState Drifting(int side, float speed, float points = 0f)
        {
            ScooterState s = Cruising(speed);
            s.DriftSide = side;
            s.DriftHeld = true;
            s.DriftPoints = points;
            return s;
        }

        static float AlongHeading(in ScooterState s)
        {
            float r = s.Heading * Mathf.Deg2Rad;
            return Vector2.Dot(s.Velocity, new Vector2(Mathf.Sin(r), Mathf.Cos(r)));
        }

        /// <summary>Seconds a drift held with this stick takes to reach the tier, from a drift already started at 24 m/s</summary>
        static float TimeToTier(float stick, int tier, int side = 1)
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Drifting(side, 24f);
            var input = new ScooterInput { Steer = stick, Accelerate = 1f, Drift = true };
            for (int i = 1; i <= 400; i++)
            {
                ScooterModel.Step(ref s, input, t, ScooterFit.Default, DT);
                if (ScooterModel.Tier(s.DriftPoints, t.DriftBoostThreshold) >= tier)
                    return i * DT;
            }
            return float.PositiveInfinity;
        }

        [Test]
        public void DriftStrength_FullIn_Neutral_Counter()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            Assert.AreEqual(1.4f, ScooterModel.DriftStrength(1f, 1, t), 1e-4f);
            Assert.AreEqual(0.85f, ScooterModel.DriftStrength(0f, 1, t), 1e-4f);
            Assert.AreEqual(0.3f, ScooterModel.DriftStrength(-1f, 1, t), 1e-4f);
            Assert.AreEqual(1.4f, ScooterModel.DriftStrength(-1f, -1, t), 1e-4f);
            Assert.AreEqual(0.85f, ScooterModel.DriftStrength(0f, -1, t), 1e-4f);
            Assert.AreEqual(0.3f, ScooterModel.DriftStrength(1f, -1, t), 1e-4f);
        }

        [Test]
        public void Step_DriftCharge_ReachesTiersOnTime()
        {
            Assert.That(TimeToTier(1f, 1), Is.InRange(0.50f, 0.56f));
            Assert.That(TimeToTier(1f, 3), Is.InRange(1.55f, 1.61f));
            Assert.That(TimeToTier(0f, 1), Is.InRange(0.83f, 0.89f));
            Assert.That(TimeToTier(-1f, 1), Is.InRange(2.24f, 2.32f));
            Assert.That(TimeToTier(-1f, 1, -1), Is.InRange(0.50f, 0.56f), "side -1 mirrors");
        }

        [TestCase(8f)]
        [TestCase(16f)]
        [TestCase(24f)]
        public void Step_TurnRate_FollowsSpeedCurve(float v)
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Cruising(v);
            var input = new ScooterInput { Steer = 1f };
            const int steps = 25;
            for (int i = 0; i < steps; i++)
            {
                float r = s.Heading * Mathf.Deg2Rad;
                s.Velocity = new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * v; // hold the speed
                ScooterModel.Step(ref s, input, t, ScooterFit.Default, DT);
            }
            float p = v / 16.45f;
            float expectedRate = 170f * (1.65f * p / ((2f * p - 1f) * (2f * p - 1f) + 1f));
            Assert.AreEqual(expectedRate * steps * DT, s.Heading, expectedRate * steps * DT * 0.02f);
        }

        [Test]
        public void Step_Boosting_CutsSteeringTo40Percent()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            t.BoostingSteerModifier = 0.4f;
            const float v = 16f;
            var input = new ScooterInput { Steer = 1f };
            ScooterState plain = Cruising(v);
            ScooterState boosted = Cruising(v);
            boosted.BoostLeft = 1.5f;
            for (int i = 0; i < 10; i++)
            {
                plain.Velocity = new Vector2(Mathf.Sin(plain.Heading * Mathf.Deg2Rad), Mathf.Cos(plain.Heading * Mathf.Deg2Rad)) * v;
                boosted.Velocity = new Vector2(Mathf.Sin(boosted.Heading * Mathf.Deg2Rad), Mathf.Cos(boosted.Heading * Mathf.Deg2Rad)) * v;
                ScooterModel.Step(ref plain, input, t, ScooterFit.Default, DT);
                ScooterModel.Step(ref boosted, input, t, ScooterFit.Default, DT);
            }
            // The boost also widens the curve's top speed (+ boostPower x 0.35), so compare with the curve as the game has it
            float top = t.TopSpeed;
            float plainRate = 170f * RangeMutations.Map_SpeedToSteering(v, top);
            float boostRate = 170f * 0.4f * RangeMutations.Map_SpeedToSteering(v, top + 60f * 0.35f);
            Assert.AreEqual(plainRate * 0.2f, plain.Heading, plainRate * 0.2f * 0.02f);
            Assert.AreEqual(boostRate * 0.2f, boosted.Heading, boostRate * 0.2f * 0.02f);
        }

        [Test]
        public void Step_DriftRelease_WithTier_CutsSpeedThenAdds()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Drifting(1, 24f, 31f); // tier 1
            Assert.AreEqual(1, ScooterModel.Tier(s.DriftPoints, t.DriftBoostThreshold));
            ScooterModel.Step(ref s, new ScooterInput { Accelerate = 1f, Drift = false }, t, ScooterFit.Default, DT);
            Assert.AreEqual(0, s.DriftSide);
            Assert.AreEqual(0f, s.DriftPoints);
            Assert.AreEqual(31.6f, AlongHeading(s), 0.5f);

            ScooterState none = Drifting(1, 24f, 10f); // tier 0
            ScooterModel.Step(ref none, new ScooterInput { Accelerate = 1f, Drift = false }, t, ScooterFit.Default, DT);
            Assert.AreEqual(0, none.DriftSide);
            Assert.AreEqual(24f, AlongHeading(none), 1f);
        }

        [Test]
        public void Step_Drift_EndsUnderSixMetresASecond()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Drifting(1, 4f, 100f); // tier 3, but too slow
            ScooterModel.Step(ref s, new ScooterInput { Steer = 1f, Accelerate = 1f, Drift = true }, t, ScooterFit.Default, DT);
            Assert.AreEqual(0, s.DriftSide);
            Assert.Less(s.Velocity.magnitude, 5f, "no boost paid");
        }

        [Test]
        public void Step_Drift_EndsWhenThrottleLifted()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Drifting(1, 24f, 100f);
            ScooterModel.Step(ref s, new ScooterInput { Steer = 1f, Accelerate = 0.03f, Drift = true }, t, ScooterFit.Default, DT);
            Assert.AreEqual(0, s.DriftSide);
            Assert.Less(s.Velocity.magnitude, 25f, "no boost paid");
        }

        [Test]
        public void Step_DriftNeedsStickOffCentre()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Cruising(24f);
            var held = new ScooterInput { Steer = 0f, Accelerate = 1f, Drift = true };
            for (int i = 0; i < 5; i++)
                ScooterModel.Step(ref s, held, t, ScooterFit.Default, DT);
            Assert.AreEqual(0, s.DriftSide);

            held.Steer = -1f; // the request was waiting for a direction
            ScooterModel.Step(ref s, held, t, ScooterFit.Default, DT);
            Assert.AreEqual(-1, s.DriftSide);

            held.Steer = 1f; // the side does not change while held
            for (int i = 0; i < 10; i++)
                ScooterModel.Step(ref s, held, t, ScooterFit.Default, DT);
            Assert.AreEqual(-1, s.DriftSide);

            ScooterState right = Cruising(24f);
            ScooterModel.Step(ref right, new ScooterInput { Steer = 1f, Accelerate = 1f, Drift = true }, t, ScooterFit.Default, DT);
            Assert.AreEqual(1, right.DriftSide);
        }

        [TestCase(1f, 0f)]   // boosting
        [TestCase(0f, 0.5f)] // the wheelie's tail after the boost has ended
        public void Step_Wheelie_PushesAlongHeadingNotModelYaw(float boostLeft, float wheelieLeft)
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = new ScooterState { ModelYaw = 10f, BoostLeft = boostLeft, WheelieLeft = Mathf.Max(wheelieLeft, boostLeft) + 1f };
            ScooterModel.Step(ref s, new ScooterInput { Accelerate = 1f }, t, ScooterFit.Default, DT);
            Assert.AreEqual(0f, s.Velocity.x, 1e-4f);
            Assert.Greater(s.Velocity.y, 0f);

            ScooterState plain = new ScooterState { ModelYaw = 10f };
            ScooterModel.Step(ref plain, new ScooterInput { Accelerate = 1f }, t, ScooterFit.Default, DT);
            Assert.Greater(plain.Velocity.x, 1e-3f, "off the wheelie the push follows the model yaw");
        }

        [Test]
        public void Step_NoBoostWhileDrifting()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Drifting(1, 24f);
            ScooterModel.Step(ref s, new ScooterInput { Steer = 1f, Accelerate = 1f, Drift = true, Boost = true }, t, ScooterFit.Default, DT);
            Assert.AreEqual(0f, s.BoostLeft);
        }

        [Test]
        public void Step_NoDriftWhileBoosting()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Cruising(24f);
            s.BoostLeft = 1f;
            for (int i = 0; i < 5; i++)
                ScooterModel.Step(ref s, new ScooterInput { Steer = 1f, Accelerate = 1f, Drift = true }, t, ScooterFit.Default, DT);
            Assert.AreEqual(0, s.DriftSide);
        }

        [Test]
        public void Step_Boost_LastsItsDurationThenRecharges()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState s = Cruising(20f);
            var input = new ScooterInput { Accelerate = 1f, Boost = true }; // boost held down throughout
            float time = 0f, boostEnd = -1f, secondStart = -1f;
            bool wasBoosting = false;
            for (int i = 0; i < 400 && secondStart < 0f; i++)
            {
                ScooterModel.Step(ref s, input, t, ScooterFit.Default, DT);
                time += DT;
                bool boosting = s.BoostLeft > 0f;
                if (wasBoosting && !boosting && boostEnd < 0f)
                    boostEnd = time;
                if (!wasBoosting && boosting && boostEnd > 0f)
                    secondStart = time;
                wasBoosting = boosting;
            }
            // the game starts the recharge only after the end-wheelie (two WHEELIE_TIME halves from the boost's start)
            Assert.AreEqual(1.6f, boostEnd, 0.05f);
            Assert.Greater(secondStart, 1.6f + 3f + 0.5f, "not available at duration + recharge");
            Assert.AreEqual(2f * BallDriving.WHEELIE_TIME + 3f, secondStart, 0.1f);
        }

        [Test]
        public void Step_SpeedScale_RaisesTopSpeedAndTurn()
        {
            ScooterTuning one = ScooterTestTuning.Prefab();
            ScooterTuning scaled = ScooterTestTuning.Prefab();
            scaled.SpeedScale = 1.5f;
            scaled.ForceScale = 1.5f;
            Assert.AreEqual(16.45f, one.TopSpeed, 1e-3f);
            Assert.AreEqual(24.675f, scaled.TopSpeed, 1e-3f);

            ScooterState a = new ScooterState(), b = new ScooterState();
            var flatOut = new ScooterInput { Accelerate = 1f };
            for (int i = 0; i < 600; i++)
            {
                ScooterModel.Step(ref a, flatOut, one, ScooterFit.Default, DT);
                ScooterModel.Step(ref b, flatOut, scaled, ScooterFit.Default, DT);
            }
            Assert.Greater(b.Velocity.magnitude, a.Velocity.magnitude * 1.3f);

            // at the same speed a higher top speed puts the car lower on the steering curve's peak side, so it turns more
            ScooterState ta = Cruising(24f), tb = Cruising(24f);
            var steer = new ScooterInput { Steer = 1f };
            ScooterModel.Step(ref ta, steer, one, ScooterFit.Default, DT);
            ScooterModel.Step(ref tb, steer, scaled, ScooterFit.Default, DT);
            Assert.Greater(tb.Heading, ta.Heading);
        }

        [Test]
        public void Step_LongDt_MatchesManySmallSteps()
        {
            ScooterTuning t = ScooterTestTuning.Prefab();
            ScooterState whole = Drifting(1, 24f, 31f);
            ScooterState parts = whole;
            var input = new ScooterInput { Steer = 0.5f, Accelerate = 1f, Drift = false };
            ScooterModel.Step(ref whole, input, t, ScooterFit.Default, 0.25f);
            for (int i = 0; i < 25; i++) // half-size sub-steps, a different split from 12 x 0.02 + 0.01
                ScooterModel.Step(ref parts, input, t, ScooterFit.Default, 0.01f);
            Assert.Less((whole.Position - parts.Position).magnitude, 0.05f);
            Assert.AreEqual(parts.Heading, whole.Heading, 0.5f);
        }
    }
}
