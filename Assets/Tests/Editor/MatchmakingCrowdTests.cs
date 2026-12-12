using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// Crowds and races over the simulated Steam (SteamSim): three and four players pressing F at once or staggered,
    /// parties (a host with friends opens its lobby instead of searching) next to lone searchers, the last seat raced
    /// for, chains of hosts yielding to one another, a host leaving or crashing while another moves in. Players who
    /// should share a match must end up in one session, never more than four, without hosting again and again.
    /// The breaks this suite found (playtest, 2026-12-12) are fixed, and their tests run with the rest
    /// </summary>
    public class MatchmakingCrowdTests
    {
        SteamSim sim;
        readonly List<SimMachine> all = new List<SimMachine>();

        [TearDown]
        public void Clear()
        {
            all.Clear();
            sim = null;
        }

        // ---------- helpers ----------

        SteamSim NewSim(double indexDelay = 1.0, double latency = 0.3, double connect = 0.5)
        {
            all.Clear();
            sim = new SteamSim { IndexDelay = indexDelay, Latency = latency, ConnectDelay = connect, SeatCap = true };
            return sim;
        }

        // Each machine goes online (hosts its own friends-only lobby) in the order given: lobby ids follow that order
        List<SimMachine> Online(params ulong[] ids)
        {
            List<SimMachine> made = new List<SimMachine>();
            foreach (ulong id in ids)
            {
                SimMachine m = sim.Add(id);
                all.Add(m);
                made.Add(m);
                m.StartOnline();
                // One frame apart, so the lobby ids follow the order given
                sim.RunUntil(sim.Now + sim.Frame);
            }
            sim.RunUntil(sim.Now + 2);
            foreach (SimMachine m in made)
                Assert.IsTrue(m.Lobby.IsHost, m.Me + " hosts its lobby");
            return made;
        }

        // A friend (not online yet) answers the host's invite and joins its session
        SimMachine Friend(SimMachine host, ulong id)
        {
            SimMachine f = sim.Add(id);
            all.Add(f);
            f.Lobby.Answer(host.Lobby.Current, null);
            sim.RunUntil(sim.Now + 5, () => f.Session.HostMachine == host && f.Session.Role == NetworkRole.Client);
            Assert.AreEqual(host, f.Session.HostMachine, f.Me + " joined " + host.Me + Story());
            return f;
        }

        // The machine whose session this one plays in (itself when hosting; null when offline)
        static SimMachine HostOf(SimMachine m)
        {
            if (m.Session.Role == NetworkRole.Host && m.Lobby.IsHost)
                return m;
            if (m.Session.Role == NetworkRole.Client && m.Session.HostMachine != null
                && m.Session.HostMachine.Lobby.Current == m.Lobby.Current)
                return m.Session.HostMachine;
            return null;
        }

        static bool AllTogether(IList<SimMachine> group)
        {
            SimMachine host = HostOf(group[0]);
            return host != null && group.All(m => HostOf(m) == host);
        }

        // How the machines are split up now: each host's seats, plus those offline
        string Split()
        {
            List<string> parts = new List<string>();
            foreach (SimMachine h in all.Where(m => HostOf(m) == m))
                parts.Add("[" + string.Join(",", all.Where(m => HostOf(m) == h).Select(m => m.Me.ToString())) + "]"
                    + (h.Lobby.Filling ? " open" : " friends"));
            List<ulong> offline = all.Where(m => HostOf(m) == null).Select(m => m.Me).ToList();
            if (offline.Count > 0)
                parts.Add("offline: " + string.Join(",", offline));
            return string.Join("  ", parts);
        }

        string Story()
        {
            List<string> lines = new List<string>();
            foreach (SimMachine m in all)
                lines.AddRange(m.Events);
            lines.Sort((x, y) => double.Parse(x.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)
                .CompareTo(double.Parse(y.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)));
            string notices = string.Join("\n", all.Select(m => "notices " + m.Me + ": " + string.Join(" | ", m.Notices)));
            return "\nsplit: " + Split() + "\n" + string.Join("\n", lines) + "\n" + notices;
        }

        // Never more than four in one session: checked every frame
        bool NoneOverFour()
        {
            foreach (SimMachine m in all)
                Assert.LessOrEqual(m.Session.Clients.Count + 1, Constants.MAX_PLAYERS, m.Me + " holds over four" + Story());
            return false;
        }

        void Run(double seconds, Func<bool> done = null)
        {
            sim.RunUntil(sim.Now + seconds, () => { NoneOverFour(); return done != null && done(); });
        }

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

        void AssertNoChurn()
        {
            foreach (SimMachine m in all)
                Assert.LessOrEqual(MostHostsWithin(m.Session.HostedAt, 30), 2, m.Me + " hosts again and again" + Story());
        }

        void AssertMeetWithin(double seconds, IList<SimMachine> group)
        {
            Run(seconds, () => AllTogether(group));
            Assert.IsTrue(AllTogether(group), "together within " + seconds + " s" + Story());
        }

        // Every lobby id order (the order they went online) against every Steam ID order, for three players
        static readonly ulong[][] Orders3 =
        {
            new ulong[] { 500, 600, 700 }, new ulong[] { 500, 700, 600 }, new ulong[] { 600, 500, 700 },
            new ulong[] { 600, 700, 500 }, new ulong[] { 700, 500, 600 }, new ulong[] { 700, 600, 500 },
        };

        // ---------- three and four lone players ----------

        // Three lone players press F in the same frame: nothing is open yet, so all three open their own lobbies, and
        // the quiet search again (every 15 s, only towards a lower Steam ID) has to merge them
        [Test]
        public void ThreeFindAtOnce_AllMeet([Values(0, 1, 2, 3, 4, 5)] int order)
        {
            NewSim();
            List<SimMachine> m = Online(Orders3[order]);
            foreach (SimMachine x in m)
                x.PressF();
            AssertMeetWithin(90, m);
            AssertNoChurn();
        }

        // As above, F a few seconds apart: the later ones should find the first one's open lobby
        [Test]
        public void ThreeFindStaggered_AllMeet([Values(0, 1, 2, 3, 4, 5)] int order, [Values(3.0, 8.0, 16.0)] double gap)
        {
            NewSim();
            List<SimMachine> m = Online(Orders3[order]);
            foreach (SimMachine x in m)
            {
                x.PressF();
                Run(gap);
            }
            AssertMeetWithin(90, m);
            AssertNoChurn();
        }

        // Four lone players at once, every Steam ID order a seed picks: one full lobby of four
        [Test]
        public void FourFindAtOnce_AllMeet([Range(1, 24)] int seed)
        {
            Random random = new Random(seed);
            NewSim();
            ulong[] ids = { 500, 600, 700, 800 };
            ids = ids.OrderBy(_ => random.Next()).ToArray();
            List<SimMachine> m = Online(ids);
            foreach (SimMachine x in m)
                x.PressF();
            AssertMeetWithin(120, m);
            AssertNoChurn();
        }

        // Three or four lone players press F at random moments with a slow Steam: they always end in one session (before
        // 2026-12-12 about one run in four ended split for good: 1 + 3, 1 + 2 or 2 + 2)
        [Test]
        public void Crowd_SlowSteam_Sweep_AllMeet([Range(1, 40)] int seed)
        {
            CrowdRun(seed);
        }

        // Four lone players, seed 29 of the sweep: two pairs form ([500,700] and [600,800]), and the open pairs merge
        [Test]
        public void FourLone_TwoPairsForm_StillAllMeet()
        {
            CrowdRun(29);
        }

        void CrowdRun(int seed)
        {
            Random random = new Random(seed);
            NewSim(random.NextDouble() * 8, 0.1 + random.NextDouble() * 1.5, 0.3 + random.NextDouble() * 3);
            int n = 3 + random.Next(2);
            ulong[] ids = Enumerable.Range(0, n).Select(i => (ulong)(500 + 100 * i)).OrderBy(_ => random.Next()).ToArray();
            List<SimMachine> m = Online(ids);
            foreach (SimMachine x in m.OrderBy(_ => random.Next()).ToList())
            {
                x.PressF();
                Run(random.NextDouble() * 10);
            }
            string setup = " n " + n + ", index " + sim.IndexDelay + ", latency " + sim.Latency + ", connect " + sim.ConnectDelay;
            Run(120, () => AllTogether(m));
            Assert.IsTrue(AllTogether(m), "together" + setup + Story());
        }

        // ---------- the found cases, pinned ----------

        // A (lowest Steam ID) and B open their lobbies together, B's lobby made first. C finds both open (3 seats each)
        // and takes the lower lobby id, B's, before B's quiet search yields to A. Now B has company, so A, alone, moves
        // into B's lobby whatever the Steam IDs (the smaller side moves; before 2026-12-12 A sat alone for good)
        [Test]
        public void LowestIdJoinsTheLobbyWithTwo_WhenThirdPicksTheOtherLobby()
        {
            NewSim();
            List<SimMachine> m = Online(600, 500); // B (600) made its lobby first: the lower lobby id
            SimMachine b = m[0], a = m[1];
            a.PressF();
            b.PressF();
            Run(12, () => a.Lobby.Filling && b.Lobby.Filling);
            SimMachine c = Online(700)[0];
            c.PressF();
            Run(4, () => HostOf(c) == b);
            Assert.AreEqual(b, HostOf(c), "C moved into B's lobby (the lower lobby id)" + Story());
            AssertMeetWithin(120, new[] { a, b, c });
        }

        // A lone open host (Fill) and a party (host and friend, opened by F: no search) meet when the lone host has the
        // lower Steam ID too: a lobby with company is always the bigger side, so the lone host moves
        [Test]
        public void LoneOpenHost_PartyWithHigherIdHost_Meet()
        {
            NewSim();
            SimMachine lone = Online(500)[0];
            lone.PressF();
            Run(12, () => lone.Lobby.Filling);
            SimMachine host = Online(700)[0];
            SimMachine friend = Friend(host, 800);
            host.PressF();
            Assert.IsTrue(host.Lobby.Filling, "the party's lobby is open");
            AssertMeetWithin(120, new[] { lone, host, friend });
        }

        // The same with the lone host's ID higher: its quiet search moves it into the party (holds)
        [Test]
        public void LoneOpenHost_PartyWithLowerIdHost_Meet()
        {
            NewSim();
            SimMachine lone = Online(900)[0];
            lone.PressF();
            Run(12, () => lone.Lobby.Filling);
            SimMachine host = Online(700)[0];
            SimMachine friend = Friend(host, 800);
            host.PressF();
            AssertMeetWithin(40, new[] { lone, host, friend });
        }

        // Two parties of two, both open (F): four players, four seats. Each host searches quietly for room for its party;
        // the same size, so only the higher Steam ID's party moves, its host leading it (friends first, host last)
        [Test]
        public void TwoPartiesOfTwo_Merge()
        {
            NewSim();
            List<SimMachine> hosts = Online(500, 600);
            SimMachine f1 = Friend(hosts[0], 700);
            SimMachine f2 = Friend(hosts[1], 800);
            hosts[0].PressF();
            hosts[1].PressF();
            AssertMeetWithin(120, new[] { hosts[0], f1, hosts[1], f2 });
        }

        // A lone searcher moving in around the moment the lone open host's quiet search leaves (the searcher already a
        // member of the host's Steam lobby but not in its session yet, otherMachines() == 0): all three still end up
        // together, without hosting again and again
        [Test]
        public void SearcherArrivesAsHostYields_StillMeet([Values(0.0, 0.2, 0.4, 0.6, 0.8, 1.0, 1.5)] double offset)
        {
            NewSim(connect: 2.0);
            List<SimMachine> m = Online(500, 700);
            SimMachine low = m[0], high = m[1];
            // Both open, with no search between them yet: the high one's quiet search comes RESEARCH after its F
            high.PressF();
            Run(1);
            low.PressF();
            Run(12, () => low.Lobby.Filling && high.Lobby.Filling);
            Assert.IsFalse(AllTogether(m), "not together yet" + Story());
            SimMachine s = Online(800)[0];
            // Time S's F so its move lands near the high host's quiet search (RESEARCH after its F)
            double researchAt = 2.0 + 2 * sim.Frame + MatchRules.RESEARCH; // not exact: swept by offset
            Run(Math.Max(0, researchAt - sim.Now - 2 + offset));
            s.PressF();
            AssertMeetWithin(90, new[] { low, high, s });
            AssertNoChurn();
        }

        // ---------- parties and lone searchers ----------

        // A party of three (open) and a lone searcher: the searcher takes the 4th seat
        [Test]
        public void PartyOfThree_LoneSearcher_FillsIt([Values(500UL, 900UL)] ulong searcherId)
        {
            NewSim();
            SimMachine host = Online(700)[0];
            SimMachine f1 = Friend(host, 710);
            SimMachine f2 = Friend(host, 720);
            host.PressF();
            Run(3);
            SimMachine s = Online(searcherId)[0];
            s.PressF();
            AssertMeetWithin(30, new[] { host, f1, f2, s });
        }

        // A party of three and a party of two, both open, plus a lone searcher: the searcher takes the fullest (the
        // party of three's last seat), the parties never mix and nobody is ever over four
        [Test]
        public void PartyOfThree_PartyOfTwo_LoneSearcher_NeverOverFour([Values(400UL, 650UL, 900UL)] ulong searcherId)
        {
            NewSim();
            List<SimMachine> hosts = Online(500, 600);
            SimMachine a1 = Friend(hosts[0], 510), a2 = Friend(hosts[0], 520);
            SimMachine b1 = Friend(hosts[1], 610);
            hosts[0].PressF();
            hosts[1].PressF();
            Run(3);
            SimMachine s = Online(searcherId)[0];
            s.PressF();
            AssertMeetWithin(30, new[] { hosts[0], a1, a2, s });
            Run(60);
            Assert.IsTrue(AllTogether(new[] { hosts[0], a1, a2, s }), "the party of three stays full" + Story());
            Assert.IsTrue(AllTogether(new[] { hosts[1], b1 }), "the party of two stays together" + Story());
        }

        // ---------- the last seat ----------

        // A party of three is open with one seat. Two lone searchers press F in the same frame and both move in: the
        // first to reach the host takes the seat, the other is turned away (full), isn't over four, and ends up hosting
        // an open lobby of its own, told so
        [Test]
        public void LastSeat_TwoSearchersAtOnce_OneGetsIt_OtherOpens([Values(500UL, 900UL)] ulong firstId,
            [Values(0.0, 0.1, 0.5)] double gap)
        {
            NewSim(connect: 1.5);
            SimMachine host = Online(700)[0];
            SimMachine f1 = Friend(host, 710);
            SimMachine f2 = Friend(host, 720);
            host.PressF();
            Run(3);
            List<SimMachine> s = Online(firstId, 800);
            s[0].PressF();
            Run(gap);
            s[1].PressF();
            Run(30, () => s.Count(x => HostOf(x) == host) == 1 && s.All(x => HostOf(x) != null));
            Assert.AreEqual(1, s.Count(x => HostOf(x) == host), "one searcher took the last seat" + Story());
            SimMachine other = s.First(x => HostOf(x) != host);
            Run(15, () => other.Lobby.IsHost && other.Lobby.Filling);
            Assert.IsTrue(other.Lobby.IsHost && other.Lobby.Filling, "the other hosts an open lobby" + Story());
            Assert.IsTrue(other.Notices.Contains(MatchRules.NONE_FOUND), "and was told so" + Story());
            AssertNoChurn();
        }

        // Two lobbies with a seat each, two searchers: whatever the race, nobody over four and both searchers seated
        // within a minute (in one of the two lobbies or together)
        [Test]
        public void LastSeats_TwoLobbiesTwoSearchers_NobodyLeftOut([Range(1, 12)] int seed)
        {
            Random random = new Random(seed);
            NewSim(random.NextDouble() * 4, 0.1 + random.NextDouble(), 0.3 + random.NextDouble() * 2);
            List<SimMachine> hosts = Online(300, 310);
            Friend(hosts[0], 320); Friend(hosts[0], 330);
            Friend(hosts[1], 340); Friend(hosts[1], 350);
            hosts[0].PressF();
            hosts[1].PressF();
            Run(3 + sim.IndexDelay);
            List<SimMachine> s = Online(800, 900);
            s[0].PressF();
            Run(random.NextDouble() * 2);
            s[1].PressF();
            Run(60, () => s.All(x => HostOf(x) != null && HostOf(x) != x));
            Assert.IsTrue(s.All(x => HostOf(x) != null && HostOf(x) != x), "both searchers seated" + Story());
        }

        // ---------- chains, hosts leaving and crashing ----------

        // B quietly yields to A while A's host leaves (B to the title screen): B's move fails and B hosts an open lobby
        // again, once, and C, searching later, still meets B
        [Test]
        public void LowerHostLeavesAsHigherYields_HigherReopens_ThirdMeetsIt([Values(0.0, 0.3, 0.6, 1.0)] double leaveAfter)
        {
            NewSim(connect: 1.0);
            List<SimMachine> m = Online(500, 600);
            SimMachine a = m[0], b = m[1];
            a.PressF();
            b.PressF();
            Run(12, () => a.Lobby.Filling && b.Lobby.Filling);
            // B's quiet search starts RESEARCH after its lobby opened
            Run(30, () => b.Match.ResearchingQuietly);
            Assert.IsTrue(b.Match.ResearchingQuietly, "B searches again" + Story());
            Run(leaveAfter);
            a.Match.Cancel();
            a.Session.Leave();
            all.Remove(a);
            Run(20, () => b.Lobby.IsHost && b.Lobby.Filling && !b.Match.ResearchingQuietly);
            Assert.IsTrue(b.Lobby.IsHost && b.Lobby.Filling, "B hosts an open lobby" + Story());
            SimMachine c = Online(700)[0];
            c.PressF();
            AssertMeetWithin(40, new[] { b, c });
            AssertNoChurn();
        }

        // A host crashed: its lobby stays listed (open, one seat free: the fullest), but its session is gone. Two lone
        // searchers still meet each other, and neither hosts again and again because of it
        [Test]
        public void CrashedHostStillListed_SearchersStillMeet([Values(650UL, 900UL)] ulong crashedId)
        {
            CrashedHostRun(crashedId);
        }

        // As above, the crashed host's Steam ID lower than both searchers': the dead lobby (the fullest) draws each search
        // once; its failure is remembered, so later searches pass it and the two meet without hosting again and again
        [Test]
        public void CrashedLowIdHostStillListed_SearchersStillMeet()
        {
            CrashedHostRun(400);
        }

        void CrashedHostRun(ulong crashedId)
        {
            NewSim(connect: 3.0);
            SimMachine ghost = Online(crashedId)[0];
            ghost.PressF();
            Run(12, () => ghost.Lobby.Filling);
            ghost.Lobby.ShowOpenSeats(1); // shows as nearly full: everyone's first pick
            // The game stops answering: no more frames, its session unreachable, its lobby still listed
            sim.Machines.Remove(ghost);
            all.Remove(ghost);
            List<SimMachine> m = Online(500, 600);
            m[0].PressF();
            Run(2);
            m[1].PressF();
            AssertMeetWithin(90, m);
            AssertNoChurn();
        }

        // A lone open host (lowest Steam ID: it never searches anyone) stops looking (F again: friends only) just after
        // a stranger's search listed it as open. Steam's list lags, so the stranger still enters the now friends-only
        // lobby by id, but reads its matchmaking tag gone once in, and keeps its own lobby (and a host that isn't open lets
        // only friends and players it let in before connect). Sim: every player can enter any lobby by id, as Steam lets
        // anyone with the id enter a friends-only lobby (to confirm on real Steam)
        [Test]
        public void HostStopsLooking_StrangerDoesntJoin()
        {
            NewSim(indexDelay: 3.0);
            SimMachine host = Online(500)[0];
            host.PressF();
            Run(15, () => host.Lobby.Filling);
            Run(4); // listed as open
            SimMachine s = Online(800)[0];
            s.PressF();
            Run(0.1);
            host.PressF(); // STOP LOOKING: friends only
            Assert.IsFalse(host.Lobby.Filling, "the host's lobby is friends only");
            Run(20);
            Assert.AreNotEqual(host, HostOf(s), "a stranger sits in a friends-only lobby" + Story());
        }

        // Three lone open hosts that went open together: chains (C into B while B into A) must still end in one session
        [Test]
        public void ChainOfYields_ThreeOpenTogether_AllMeet([Values(0, 1, 2, 3, 4, 5)] int order,
            [Values(0.5, 3.0)] double indexDelay)
        {
            NewSim(indexDelay);
            List<SimMachine> m = Online(Orders3[order]);
            // Each opens its lobby straight away (no search): Fill on as the quiet search's fallback leaves it
            foreach (SimMachine x in m)
                x.Lobby.SetFill(true);
            AssertMeetWithin(90, m);
            AssertNoChurn();
        }

        // ---------- open parties merging (playtest, 2026-12-12) ----------

        // Two parties of two, either host first, F together or apart, Steam's list fast or slow: the higher host's party
        // moves (its friend first, the host last), into the other's lobby, and nobody hosts again
        [Test]
        public void TwoPartiesOfTwo_Merge_IntoTheLowerHostsLobby([Values(0, 1)] int order, [Values(0.5, 4.0)] double indexDelay,
            [Values(0.0, 7.0)] double fGap)
        {
            NewSim(indexDelay);
            List<SimMachine> hosts = Online(order == 0 ? new ulong[] { 500, 600 } : new ulong[] { 600, 500 });
            SimMachine low = hosts.First(h => h.Me == 500), high = hosts.First(h => h.Me == 600);
            SimMachine lowFriend = Friend(low, 700), highFriend = Friend(high, 800);
            hosts[0].PressF();
            Run(fGap);
            hosts[1].PressF();
            AssertMeetWithin(120, new[] { low, lowFriend, high, highFriend });
            Assert.AreEqual(low, HostOf(high), "the higher host's party moved" + Story());
            Assert.AreEqual(1, high.Session.HostedAt.Count, "nobody hosted again" + Story());
            Assert.IsEmpty(highFriend.Session.HostedAt, Story());
            AssertNoChurn();
        }

        // A party of three and a party of two can't share four seats: both stay whole and open, and nobody moves
        [Test]
        public void PartyOfThree_PartyOfTwo_NeverMerge()
        {
            NewSim();
            List<SimMachine> hosts = Online(500, 600);
            SimMachine a1 = Friend(hosts[0], 510), a2 = Friend(hosts[0], 520);
            SimMachine b1 = Friend(hosts[1], 610);
            hosts[0].PressF();
            hosts[1].PressF();
            Run(90);
            Assert.IsTrue(AllTogether(new[] { hosts[0], a1, a2 }), Story());
            Assert.IsTrue(AllTogether(new[] { hosts[1], b1 }), Story());
            Assert.IsTrue(hosts[0].Lobby.Filling && hosts[1].Lobby.Filling, "both still open" + Story());
            foreach (SimMachine m in all)
                Assert.LessOrEqual(m.Session.Joins, 1, m.Me + " never moved" + Story());
        }

        // A friend's machine can't follow (Steam never answers its enter): the host waits SEARCH_TIMEOUT, then stays with it;
        // the next try, which it can follow, merges the parties
        [Test]
        public void PartyMove_FriendCantFollow_HostStays_ThenMergesLater()
        {
            NewSim();
            List<SimMachine> hosts = Online(500, 600);
            SimMachine f1 = Friend(hosts[0], 700), f2 = Friend(hosts[1], 800);
            f2.Lobbies.SilentJoins = 1;
            hosts[0].PressF();
            hosts[1].PressF();
            Run(60, () => hosts[1].Match.ResearchingQuietly && hosts[1].Lobby.Leading);
            Assert.IsTrue(hosts[1].Lobby.Leading, "600 leads its party" + Story());
            Run(MatchRules.SEARCH_TIMEOUT + 1);
            Assert.IsTrue(AllTogether(new[] { hosts[1], f2 }), "600 stayed with the friend who couldn't follow" + Story());
            Assert.IsTrue(hosts[1].Lobby.Filling, "and its lobby is open again" + Story());
            AssertMeetWithin(60, new[] { hosts[0], f1, hosts[1], f2 });
            AssertNoChurn();
        }

        // A friend's join of the new lobby's host fails after it left its own: it hosts a lobby again, open, is told, and
        // later moves in by itself (the smaller side)
        [Test]
        public void PartyMove_FollowersJoinFails_ItHostsOpen_ThenMovesIn()
        {
            NewSim();
            List<SimMachine> hosts = Online(500, 600);
            SimMachine f1 = Friend(hosts[0], 700), f2 = Friend(hosts[1], 800);
            f2.Session.FailJoins = 1;
            hosts[0].PressF();
            hosts[1].PressF();
            Run(60, () => f2.Lobby.IsHost);
            Assert.IsTrue(f2.Lobby.IsHost && f2.Lobby.Filling, "the friend hosts an open lobby" + Story());
            Assert.Contains(MatchRules.NONE_FOUND, f2.Notices, Story());
            AssertMeetWithin(60, new[] { hosts[0], f1, hosts[1], f2 });
            AssertNoChurn();
        }

        // Two open parties of two and two lone searchers, at random moments with a random Steam: nobody is ever over four,
        // and once it settles everybody is seated in a session, in at most two of them
        [Test]
        public void TwoPartiesOfTwo_AndLoneSearchers_NobodyLeftOut([Range(1, 16)] int seed)
        {
            Random random = new Random(seed);
            NewSim(random.NextDouble() * 4, 0.1 + random.NextDouble(), 0.3 + random.NextDouble() * 2);
            List<SimMachine> hosts = Online(500, 600);
            Friend(hosts[0], 510);
            Friend(hosts[1], 610);
            hosts[0].PressF();
            Run(random.NextDouble() * 5);
            hosts[1].PressF();
            List<SimMachine> lone = Online(400, 700);
            foreach (SimMachine s in lone.OrderBy(_ => random.Next()).ToList())
            {
                Run(random.NextDouble() * 20);
                s.PressF();
            }
            Run(150);
            Assert.IsTrue(all.All(m => HostOf(m) != null), "everyone seated" + Story());
            Assert.LessOrEqual(all.Count(m => HostOf(m) == m), 2, "in two sessions at most" + Story());
            AssertNoChurn();
        }
    }
}
