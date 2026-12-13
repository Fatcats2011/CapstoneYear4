using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// Two players, each alone in their own Dispatch lobby, use Find over one simulated Steam (SteamSim) that answers
    /// late and lists a lobby's changes late. They must end up in one session within a minute, without hosting again and
    /// again. Playtest, 2026-12-11: two players in Ottawa and Hamilton never found each other
    /// </summary>
    public class MatchmakingSimTests
    {
        const double LIMIT = 60;

        SteamSim sim;
        SimMachine a;
        SimMachine b;

        void Make(ulong idA, ulong idB, double indexDelay = 1.0, double latency = 0.3)
        {
            sim = new SteamSim { IndexDelay = indexDelay, Latency = latency };
            a = sim.Add(idA);
            b = sim.Add(idB);
            a.StartOnline();
            b.StartOnline();
            sim.RunUntil(2);
            Assert.IsTrue(a.Lobby.IsHost && b.Lobby.IsHost, "both host their own lobby");
        }

        bool Together()
        {
            return SimMachine.Together(a, b);
        }

        string Story()
        {
            List<string> all = new List<string>(a.Events);
            all.AddRange(b.Events);
            all.Sort((x, y) => double.Parse(x.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)
                .CompareTo(double.Parse(y.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)));
            return "\n" + string.Join("\n", all) + "\nnotices A: " + string.Join(" | ", a.Notices) + "\nnotices B: "
                + string.Join(" | ", b.Notices);
        }

        // Hosts started within any window of the length given, the most
        static int MostHostsWithin(List<double> at, double window)
        {
            int most = 0;
            for (int i = 0; i < at.Count; i++)
            {
                int n = 0;
                for (int j = i; j < at.Count && at[j] - at[i] <= window; j++)
                    n++;
                most = Math.Max(most, n);
            }
            return most;
        }

        void AssertMeet(double from)
        {
            sim.RunUntil(from + LIMIT, Together);
            Assert.IsTrue(Together(), "together within " + LIMIT + " s" + Story());
            Assert.LessOrEqual(MostHostsWithin(a.Session.HostedAt, 30), 2, "A hosts again and again" + Story());
            Assert.LessOrEqual(MostHostsWithin(b.Session.HostedAt, 30), 2, "B hosts again and again" + Story());
            AssertNoHostWithoutAJoinFirst();
        }

        // Find hosts again only after a switch left the player's lobby, and a switch always starts a join ("Online:
        // joining the host"). So "hosting" lines with nothing between them never come from Find
        void AssertNoHostWithoutAJoinFirst()
        {
            foreach (SimMachine m in new[] { a, b })
                Assert.LessOrEqual(m.Session.HostedAt.Count - 1, m.Session.Joins, m.Me + Story());
        }

        [Test]
        public void BothFind_AFewSecondsApart_Meet(
            [Values(0.0, 2.0, 5.0, 12.0)] double gap,
            [Values(500UL, 700UL)] ulong idA)
        {
            Make(idA, 600);
            a.PressF();
            sim.RunUntil(sim.Now + gap);
            b.PressF();
            AssertMeet(sim.Now);
        }

        [Test]
        public void BothFind_SteamSlowToList_Meet(
            [Values(0.0, 2.0, 5.0, 12.0)] double gap,
            [Values(3.0, 8.0, 20.0)] double indexDelay,
            [Values(500UL, 700UL)] ulong idA)
        {
            Make(idA, 600, indexDelay);
            a.PressF();
            sim.RunUntil(sim.Now + gap);
            b.PressF();
            AssertMeet(sim.Now);
        }

        [Test]
        public void OneAlreadyOpen_TheOtherFinds_Meet([Values(500UL, 700UL)] ulong idA)
        {
            Make(idA, 600);
            a.PressF();
            sim.RunUntil(sim.Now + 20);
            b.PressF();
            AssertMeet(sim.Now);
        }

        [Test]
        public void BothFind_FirstJoinFails_Meet(
            [Values(0.0, 5.0)] double gap,
            [Values(500UL, 700UL)] ulong idA)
        {
            Make(idA, 600);
            a.Session.FailJoins = 1;
            b.Session.FailJoins = 1;
            a.PressF();
            sim.RunUntil(sim.Now + gap);
            b.PressF();
            AssertMeet(sim.Now);
        }

        [Test]
        public void Sweep_SlowSteam_Meet([Range(1, 60)] int seed)
        {
            Random random = new Random(seed);
            sim = new SteamSim
            {
                Latency = 0.1 + random.NextDouble() * 2.5,
                IndexDelay = random.NextDouble() * 15,
                ConnectDelay = 0.2 + random.NextDouble() * 4,
            };
            a = sim.Add(random.Next(2) == 0 ? 500UL : 700UL);
            b = sim.Add(600);
            a.StartOnline();
            b.StartOnline();
            sim.RunUntil(4);
            a.PressF();
            sim.RunUntil(sim.Now + random.NextDouble() * 15);
            b.PressF();
            string setup = " latency " + sim.Latency + ", index " + sim.IndexDelay + ", connect " + sim.ConnectDelay;
            sim.RunUntil(sim.Now + LIMIT, Together);
            Assert.IsTrue(Together(), "together" + setup + Story());
            AssertNoHostWithoutAJoinFirst();
        }

        // Steam's relay never connects them: the higher Steam ID tries again once per RESEARCH (each failed try hosts its
        // lobby again, open), never faster, and every host follows a join that failed (logged as "joining")
        [Test]
        public void JoinsAlwaysFail_HostsAgainOncePerResearch_NeverFaster([Values(500UL, 700UL)] ulong idA)
        {
            Make(idA, 600);
            a.Session.FailJoins = 1000;
            b.Session.FailJoins = 1000;
            a.PressF();
            sim.RunUntil(sim.Now + 3);
            b.PressF();
            sim.RunUntil(sim.Now + 120);
            foreach (SimMachine m in new[] { a, b })
            {
                List<double> again = m.Session.HostedAt.GetRange(1, m.Session.HostedAt.Count - 1);
                Assert.LessOrEqual(MostHostsWithin(again, MatchRules.RESEARCH * 0.9), 1, m.Me + Story());
                Assert.AreEqual(again.Count, m.Session.Joins, "one failed join before each host again" + Story());
            }
            Assert.IsFalse(Together());
        }

        // Pressing F again to "search again" stops looking (the lobby goes friends only), and a third press finds
        [Test]
        public void OnePressesFThreeTimes_Meet([Values(500UL, 700UL)] ulong idA)
        {
            Make(idA, 600, 3.0);
            a.PressF();
            sim.RunUntil(sim.Now + 2);
            b.PressF();
            sim.RunUntil(sim.Now + 4);
            b.PressF();
            sim.RunUntil(sim.Now + 6);
            b.PressF();
            AssertMeet(sim.Now);
        }
    }
}
