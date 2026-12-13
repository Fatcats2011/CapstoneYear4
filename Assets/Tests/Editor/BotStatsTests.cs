using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>A CPU driver's round in a log line (BotStats), to check the personalities really play apart</summary>
    public class BotStatsTests
    {
        [Test]
        public void Line_AveragesAndCounts()
        {
            BotStats stats = new BotStats();
            stats.PickedUp(55, 20f);
            stats.PickedUp(80, 60f);
            stats.Tried();
            stats.Stole();

            Assert.AreEqual("Bot seat 2 Thief: 1 steal tries, 1 steals, 2 pickups, avg value 68, avg pickup 40 m", stats.Line(BotKind.Thief, 2));
        }

        [Test]
        public void Line_NothingYet_ZeroAverages()
        {
            Assert.AreEqual("Bot seat 1 Courier: 0 steal tries, 0 steals, 0 pickups, avg value 0, avg pickup 0 m", new BotStats().Line(BotKind.Courier, 1));
        }

        [Test]
        public void PlannerLine_SharesAndCost()
        {
            BotStats stats = new BotStats();
            for (int i = 0; i < 6; i++)
                stats.Frame(true, false, true);
            stats.Frame(false, true, false);
            stats.Frame(false, false, true);
            stats.Frame(false, false, false);
            stats.Frame(false, false, false);
            long ms = System.Diagnostics.Stopwatch.Frequency / 1000;
            stats.Planned(true, 2 * ms);
            stats.Planned(true, 2 * ms);
            stats.Planned(false, 1 * ms);
            stats.Planned(true, 3 * ms);

            // 10 frames: 60% planner, 10% for a target, 10% the planner wanted but found nothing or was off the road;
            // 4 plans, 1 found nothing, 8 ms in all: 2 a plan, 0.8 a frame
            Assert.AreEqual("Bot seat 3 planner: 10 frames, 60.0% planner, 10.0% for a target, 10.0% planner wanted but old block, "
                + "4 plans, 25.0% found nothing, 2.000 ms a plan, 0.800 ms a frame", stats.PlannerLine(3));
        }

        [Test]
        public void DrivenByLine_SharesSpeedsAndDriftDecisions()
        {
            BotStats stats = new BotStats();
            stats.Frame(true, false, true);
            stats.DrivenBy(0, 20f, 1f);
            stats.Frame(true, false, true);
            stats.DrivenBy(0, 30f, 0.5f);
            stats.Frame(false, false, false);
            stats.DrivenBy(3, 10f, 0f);
            stats.Frame(false, false, false);
            stats.DrivenBy(3, 10f, 1f);
            stats.Decided(true, true, false, false);
            stats.Decided(true, false, true, false);
            stats.Decided(true, false, false, false);
            stats.Decided(false, false, false, true);
            stats.Decided(false, false, false, false);
            stats.Candidates(30, 10);
            stats.Candidates(10, 0);
            stats.LetGoBy(0.5f);
            stats.LetGoBy(4f);

            Assert.AreEqual("Bot seat 1 driven by: planner 50.0% 25.0 m/s 75% throttle; target 0.0% 0.0 m/s 0% throttle; "
                + "no plan 0.0% 0.0 m/s 0% throttle; last leg 50.0% 10.0 m/s 50% throttle; off line 0.0% 0.0 m/s 0% throttle; "
                + "jump 0.0% 0.0 m/s 0% throttle; backing 0.0% 0.0 m/s 0% throttle; planner last leg 0.0% 0.0 m/s 0% throttle; "
                + "drift plans 3, kept 1, let go with every keep ruled out 1, drifts pressed 1; candidates ruled out 25.0%; "
                + "let go by <1 m 1, 1-3 m 0, 3-10 m 1, 10+ m 0; targets passed without reaching them 0; "
                + "no plan: off the NavMesh 0, every plan ruled out 0, no line ahead 0, in the air 0, waiting 0", stats.DrivenByLine(1));
        }

        [Test]
        public void DrivenByLine_PlannerOnTheLastLeg_AndTargetsPassed()
        {
            BotStats stats = new BotStats();
            stats.Frame(true, false, true);
            stats.DrivenBy(BotStats.PLANNER_LAST_LEG, 24f, 1f);
            stats.Frame(true, false, true);
            stats.DrivenBy(0, 20f, 1f);
            stats.PassedTarget();
            stats.PassedTarget();
            StringAssert.Contains("planner last leg 50.0% 24.0 m/s 100% throttle;", stats.DrivenByLine(2));
            StringAssert.Contains("; targets passed without reaching them 2;", stats.DrivenByLine(2));
        }

        [Test]
        public void DrivenByLine_WhyThereWasNoPlan()
        {
            BotStats stats = new BotStats();
            stats.NoPlan(BotStats.NoPlanWhy.OffTheNavMesh);
            stats.NoPlan(BotStats.NoPlanWhy.AllRuledOut);
            stats.NoPlan(BotStats.NoPlanWhy.AllRuledOut);
            stats.NoPlan(BotStats.NoPlanWhy.NoLineAhead);
            stats.NoPlan(BotStats.NoPlanWhy.InTheAir);
            stats.NoPlan(BotStats.NoPlanWhy.Waiting);
            StringAssert.EndsWith("; no plan: off the NavMesh 1, every plan ruled out 2, no line ahead 1, in the air 1, waiting 1", stats.DrivenByLine(0));
        }

        [Test]
        public void PlannerLine_NothingYet_Zeros()
        {
            Assert.AreEqual("Bot seat 0 planner: 0 frames, 0.0% planner, 0.0% for a target, 0.0% planner wanted but old block, "
                + "0 plans, 0.0% found nothing, 0.000 ms a plan, 0.000 ms a frame", new BotStats().PlannerLine(0));
        }
    }
}
