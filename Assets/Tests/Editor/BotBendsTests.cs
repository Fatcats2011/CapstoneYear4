using System.Diagnostics;
using System.Reflection;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// How fast a bend can be entered (BotBends), worked out from the scooter model with the prefab's tuning and the fitted
    /// constants (the user takes sharp turns at 23.8 m/s)
    /// </summary>
    public class BotBendsTests
    {
        static BotBends Build(ScooterTuning tuning)
        {
            return new BotBends(tuning, ScooterFit.Default);
        }

        [Test]
        public void SpeedAt_SharperBend_IsNeverFaster()
        {
            BotBends bends = Build(ScooterTestTuning.Prefab());
            float previous = float.MaxValue;
            foreach (float turn in BotBends.TURNS)
            {
                float speed = bends.SpeedAt(turn);
                Assert.LessOrEqual(speed, previous + 1e-4f, "at " + turn + " degrees");
                previous = speed;
            }
        }

        [Test]
        public void SpeedAt_90Degrees_IsAtLeast20()
        {
            BotBends bends = Build(ScooterTestTuning.Prefab());
            UnityEngine.Debug.Log("BotBends speeds: " + string.Join(", ", System.Array.ConvertAll(BotBends.TURNS, t => t + "=" + bends.SpeedAt(t).ToString("F1"))));
            Assert.GreaterOrEqual(bends.SpeedAt(90f), 20f);
        }

        [Test]
        public void SpeedAt_GentleBend_IsTopSpeedOrMore()
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            BotBends bends = Build(tuning);
            Assert.GreaterOrEqual(bends.SpeedAt(10f), tuning.TopSpeed);
            Assert.GreaterOrEqual(bends.SpeedAt(0f), tuning.TopSpeed);
        }

        [Test]
        public void SpeedAt_BetweenTurns_IsBetweenTheirSpeeds_AndEitherWay()
        {
            BotBends bends = Build(ScooterTestTuning.Prefab());
            float between = bends.SpeedAt(75f);
            Assert.LessOrEqual(between, bends.SpeedAt(60f) + 1e-4f);
            Assert.GreaterOrEqual(between, bends.SpeedAt(90f) - 1e-4f);
            Assert.AreEqual(bends.SpeedAt(75f), bends.SpeedAt(-75f), 1e-4f);
            Assert.AreEqual(bends.SpeedAt(180f), bends.SpeedAt(200f), 1e-4f, "past 180 is the 180 speed");
        }

        [Test]
        public void Speeds_TuningChanged_Rebuilds()
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            BotBends bends = Build(tuning);
            Assert.IsTrue(bends.Matches(tuning));

            ScooterTuning stronger = tuning;
            stronger.SpeedScale = 1.5f;
            stronger.ForceScale = 1.5f;
            Assert.IsFalse(bends.Matches(stronger));

            // a sharp bend is limited by shedding speed inside the road, not by the engine, so only that the table differs is
            // asserted (30 degrees came out slightly lower, not higher, with the scaled tuning)
            BotBends rebuilt = Build(stronger);
            bool differs = false;
            foreach (float turn in BotBends.TURNS)
                differs |= System.Math.Abs(rebuilt.SpeedAt(turn) - bends.SpeedAt(turn)) > 1e-3f;
            Assert.IsTrue(differs, "a table built from the scaled tuning differs from the prefab's");
            Assert.IsTrue(rebuilt.Matches(stronger));
        }

        [Test]
        public void Matches_EveryTuningField_IsCompared()
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            BotBends bends = Build(tuning);
            foreach (FieldInfo field in typeof(ScooterTuning).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object boxed = tuning;
                field.SetValue(boxed, (float)field.GetValue(boxed) + 1f);
                Assert.IsFalse(bends.Matches((ScooterTuning)boxed), field.Name + " is not compared by Matches");
            }
        }

        [Test]
        public void SpeedAt_NoScheduleBrakes()
        {
            for (int i = 0; i < BotBends.PlanCount; i++)
                foreach (float turn in BotBends.TURNS)
                    for (float t = 0f; t <= BotBends.HORIZON; t += 0.02f)
                        for (float heading = -10f; heading <= turn + 10f; heading += 5f)
                            Assert.AreEqual(0f, BotBends.PlanInput(i, t, heading, turn).Brake, "schedule " + i + ": the model's brake is unfitted");
        }

        [Test]
        public void Build_IsCheap()
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            Stopwatch watch = Stopwatch.StartNew();
            BotBends bends = Build(tuning);
            watch.Stop();
            UnityEngine.Debug.Log("BotBends build: " + bends.StepsUsed + " model steps, " + watch.ElapsedMilliseconds + " ms");
            Assert.Less(bends.StepsUsed, 250000, "a table is built at match start and whenever the tuning changes");
        }
    }
}
