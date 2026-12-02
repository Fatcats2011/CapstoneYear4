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
        public void PlannerLine_NothingYet_Zeros()
        {
            Assert.AreEqual("Bot seat 0 planner: 0 frames, 0.0% planner, 0.0% for a target, 0.0% planner wanted but old block, "
                + "0 plans, 0.0% found nothing, 0.000 ms a plan, 0.000 ms a frame", new BotStats().PlannerLine(0));
        }
    }
}
