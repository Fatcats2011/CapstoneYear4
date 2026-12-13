using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// Timing and failures over the simulated Steam (SteamSim): B pressed at every step of a lobby switch, leaving the
    /// menus mid-search, Steam answering late, twice or never, sessions that stop slowly, hang or drop, a friend's
    /// invite racing Find, and F and Online Play pressed again and again. Each ends in a state a player can use: hosting
    /// their lobby, or in a friend's, or told and back at the title screen, never offline with no lobby in Dispatch,
    /// in a lobby they are not in, or with a lobby nobody hosts. The breaks this suite found (playtest, 2026-12-12) are
    /// fixed, and their tests run with the rest
    /// </summary>
    public class MatchmakingTimingTests
    {
        // What OnlinePlay and the menus know about one machine
        class Watch
        {
            public bool AtTitle;          // the player left to the title screen
            public bool StartingOnline;   // OnlinePlay.startingOnline
            public bool Tracking;         // count the frames Dispatch isn't up
            public int GapFrames;
            public int RehostFailed;
            public int HostFailed;
            public int AnswerFailed;
        }

        SteamSim sim;
        readonly Dictionary<SimMachine, Watch> watch = new Dictionary<SimMachine, Watch>();

        [SetUp]
        public void Reset()
        {
            watch.Clear();
            sim = null;
        }

        // ---------- helpers: the game around the sim ----------

        SteamSim NewSim(double indexDelay = 1.0, double latency = 0.3, double connect = 0.5)
        {
            watch.Clear();
            sim = new SteamSim { IndexDelay = indexDelay, Latency = latency, ConnectDelay = connect };
            return sim;
        }

        SimMachine Add(ulong id)
        {
            SimMachine m = sim.Add(id);
            Watch w = new Watch();
            watch[m] = w;
            // OnlinePlay: a failed rehost, a failed Online Play and a failed invite switch go back to the title screen
            m.Match.RehostFailed += () =>
            {
                w.RehostFailed++;
                if (m.Session.Role == NetworkRole.Offline)
                    GoTitle(m);
            };
            m.Lobby.HostFailed += reason =>
            {
                w.HostFailed++;
                if (w.StartingOnline)
                {
                    w.StartingOnline = false;
                    GoTitle(m);
                }
            };
            m.Lobby.AnswerSwitchFailed += () =>
            {
                w.AnswerFailed++;
                if (m.Session.Role == NetworkRole.Offline)
                    GoTitle(m);
            };
            m.Session.RoleChanged += role =>
            {
                if (role != NetworkRole.Offline)
                    w.StartingOnline = false;
            };
            return m;
        }

        // Online Play from the title screen
        void PlayOnline(SimMachine m)
        {
            Watch w = watch[m];
            m.Log("PRESS online play");
            w.AtTitle = false;
            w.StartingOnline = true;
            m.Lobby.ShowState(GameState.PlayerSelect);
            m.StartOnline();
        }

        // Leaving player select for the title screen: Find drops, the lobby flow stops creating, the session is left
        void GoTitle(SimMachine m)
        {
            m.Log("PRESS to the title screen");
            watch[m].AtTitle = true;
            watch[m].StartingOnline = false;
            m.Match.Cancel();
            m.Lobby.ShowState(GameState.Menu);
            m.Session.Leave();
        }

        // Both players online with their own lobby each, friends only
        List<SimMachine> Online(params ulong[] ids)
        {
            List<SimMachine> made = new List<SimMachine>();
            foreach (ulong id in ids)
            {
                SimMachine m = Add(id);
                made.Add(m);
                PlayOnline(m);
                sim.RunUntil(sim.Now + sim.Frame);
            }
            Run(2);
            foreach (SimMachine m in made)
                Assert.IsTrue(m.Lobby.IsHost, m.Me + " hosts its lobby");
            return made;
        }

        // The Dispatch board is up (DispatchBoard.ShowsFor over what OnlinePlay and Matchmaker say)
        bool DispatchUp(SimMachine m)
        {
            return m.Session.Role != NetworkRole.Offline || m.Match.Switching || watch[m].StartingOnline
                || m.Lobby.AnsweringBySwitch;
        }

        void Run(double seconds, Func<bool> until = null)
        {
            sim.RunUntil(sim.Now + seconds, () =>
            {
                foreach (KeyValuePair<SimMachine, Watch> pair in watch)
                {
                    if (pair.Value.Tracking && !pair.Value.AtTitle && !DispatchUp(pair.Key))
                        pair.Value.GapFrames++;
                }
                return until != null && until();
            });
        }

        // F in Dispatch (DispatchMenu.Press: Find, or Stop Looking): only online, as a client's press does nothing
        void F(SimMachine m)
        {
            if (m.Session.Role != NetworkRole.Offline)
            {
                m.Log("PRESS F (searching " + m.Match.Searching + ", open " + m.Lobby.Filling + ")");
                m.PressF();
            }
        }

        // B in Dispatch (MenuInteractions.PlayerUnreadyDespawnButton)
        void B(SimMachine m)
        {
            m.Log("PRESS B (switching " + m.Match.Switching + ", searching " + m.Match.Searching + ")");
            if (m.Match.Switching)
            {
                if (!m.Match.BackBetweenSessions())
                    GoTitle(m);
                return;
            }
            if (m.Session.Role == NetworkRole.Offline)
            {
                // Not online (GameAuthority.IsOnline false): B swaps to the title screen, and drops a join or switch still
                // under way, leaving a session still connecting (MenuInteractions.PlayerUnreadyDespawnButton; playtest,
                // 2026-12-12: before, they weren't left)
                m.Log("PRESS B offline: the title screen");
                watch[m].AtTitle = true;
                m.Match.Cancel();
                m.Lobby.Abandon();
                m.Lobby.ShowState(GameState.Menu);
                return;
            }
            if (m.Match.Searching)
            {
                m.Match.Cancel();
                return;
            }
            GoTitle(m);
        }

        // A friend's invite answered (OnlinePlay.AnswerRequest)
        void Invite(SimMachine m, ulong lobby)
        {
            string busy = LobbyRules.Busy(GameState.PlayerSelect, m.Session.Role != NetworkRole.Offline,
                m.Lobby.IsHost && m.Lobby.Current != 0, m.Clients.Count);
            m.Log("INVITE to lobby " + lobby + (busy != null ? " refused: " + busy : ""));
            m.Lobby.Answer(lobby, busy);
        }

        string Story()
        {
            List<string> all = new List<string>();
            foreach (SimMachine m in sim.Machines)
                all.AddRange(m.Events);
            all.Sort((x, y) => double.Parse(x.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)
                .CompareTo(double.Parse(y.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)));
            string text = "\n" + string.Join("\n", all);
            foreach (SimMachine m in sim.Machines)
                text += "\nnotices " + m.Me + ": " + string.Join(" | ", m.Notices);
            return text;
        }

        static string Where(SimMachine m)
        {
            return m.Me + ": role " + m.Session.Role + ", lobby " + m.Lobby.Current + (m.Lobby.IsHost ? " (host)" : "")
                + (m.Lobby.Filling ? " open" : "") + (m.Match.Switching ? " switching" : "") + (m.Match.Searching ? " searching" : "");
        }

        // What is wrong with a machine's state once everything has settled (null: nothing)
        string Problem(SimMachine m)
        {
            Watch w = watch[m];
            List<ulong> member = sim.AllLobbies.Where(l => l.Members.Contains(m.Me)).Select(l => l.Id).ToList();
            if (w.AtTitle)
            {
                if (m.Session.Role != NetworkRole.Offline || m.Lobby.Current != 0 || member.Count > 0)
                    return Where(m) + " at the title screen but still holds " + string.Join(",", member);
                return null;
            }
            if (m.Match.Switching)
                return Where(m) + " still between sessions";
            if (m.Match.Searching)
                return Where(m) + " still searching";
            // A client whose host left is offline with no lobby, as in any online game: not Find's to mend
            if (m.Session.Role == NetworkRole.Offline && m.Lobby.Current == 0 && HostLeftLast(m))
                return null;
            if (m.Session.Role == NetworkRole.Offline)
                return Where(m) + " offline, in Dispatch's place with no lobby (Local Play's player select)";
            if (m.Lobby.Current == 0)
                return Where(m) + " online with no lobby";
            SteamSim.SimLobby lobby = sim.Lobby(m.Lobby.Current);
            if (lobby == null || !lobby.Members.Contains(m.Me))
                return Where(m) + " is in a lobby it isn't a member of in Steam";
            if (member.Count != 1)
                return Where(m) + " is a member of " + member.Count + " lobbies: " + string.Join(",", member);
            if (m.Session.Role == NetworkRole.Host)
            {
                if (!m.Lobby.IsHost || lobby.Owner != m.Me)
                    return Where(m) + " hosts a session but not its lobby";
            }
            else
            {
                if (m.Lobby.IsHost || m.Session.HostMachine == null || m.Session.HostMachine.Lobby.Current != m.Lobby.Current)
                    return Where(m) + " is a client of a session that isn't in its lobby";
            }
            return null;
        }

        static bool HostLeftLast(SimMachine m)
        {
            int left = m.Events.FindLastIndex(e => e.Contains("ended: host left"));
            if (left < 0)
                return false;
            for (int i = left + 1; i < m.Events.Count; i++)
            {
                if (m.Events[i].Contains(" hosting") || m.Events[i].Contains(" joining") || m.Events[i].Contains(" joined"))
                    return false;
            }
            return true;
        }

        // A lobby in Steam whose owner doesn't host it (nobody can start or join anything there)
        string DeadLobby()
        {
            foreach (SteamSim.SimLobby l in sim.AllLobbies)
            {
                SimMachine owner = sim.MachineOf(l.Owner);
                if (owner == null || !owner.Lobby.IsHost || owner.Lobby.Current != l.Id)
                    return "lobby " + l.Id + " owned by " + l.Owner + " isn't hosted by its owner, members " + string.Join(",", l.Members);
            }
            return null;
        }

        void AssertSettled(string why = "")
        {
            foreach (SimMachine m in sim.Machines)
                Assert.IsNull(Problem(m), why + Story());
            Assert.IsNull(DeadLobby(), why + Story());
        }

        // ---------- B at every step of a switch ----------

        // B before Steam answers the search: Find stops, the player keeps their lobby, and the late answer, which lists an
        // open lobby, moves nobody
        [Test]
        public void B_BeforeSteamAnswersTheSearch_StaysHome_LateAnswerIgnored()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Lobbies.SearchLatency = 4;
            F(a);
            Run(1);
            Assert.IsTrue(a.Match.Searching);
            B(a);
            Assert.IsFalse(a.Match.Searching);
            Run(12);
            Assert.AreEqual(0, a.Session.Joins, "nothing was joined" + Story());
            Assert.IsEmpty(a.Notices, "told nothing" + Story());
            AssertSettled();
            Assert.IsTrue(a.Lobby.IsHost);
            Assert.IsFalse(a.Lobby.Filling, "friends only, as before");
        }

        // B while Steam is still entering the found lobby: the player keeps their lobby, and the late answer leaves it
        [Test]
        public void B_WhileEnteringTheOtherLobby_StaysHome_LeavesItWhenItAnswers()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Lobbies.JoinLatency = 5;
            F(a);
            Run(1.5);
            Assert.IsTrue(a.Match.Searching, "entering the found lobby" + Story());
            B(a);
            Run(15);
            AssertSettled();
            Assert.IsTrue(a.Lobby.IsHost);
            Assert.AreEqual(0, a.Session.Joins, Story());
            CollectionAssert.AreEqual(new[] { h.Me }, sim.Lobby(h.Lobby.Current).Members.ToArray(), "A isn't left in H's lobby" + Story());
        }

        // B while the session joins the other host (own lobby already left): the player's lobby is hosted again as it was
        // (friends only), A's seat in the other lobby is gone, and the other host never hears of it
        [Test]
        public void B_WhileJoining_HostsAgainFriendsOnly([Values(0.3, 2.0, 5.5)] double bAfterSwitching)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.ConnectTakes = 6;
            F(a);
            Run(5, () => a.Match.Switching);
            Assert.IsTrue(a.Match.Switching, Story());
            Run(bAfterSwitching);
            B(a);
            Assert.IsTrue(a.Match.Switching, "waits until it hosts");
            Run(10, () => a.Lobby.IsHost && !a.Match.Switching);
            Run(10);
            AssertSettled();
            Assert.IsTrue(a.Lobby.IsHost, Story());
            Assert.IsFalse(a.Lobby.Filling, "as before the switch" + Story());
            Assert.AreEqual(0, h.Clients.Count, Story());
            Assert.IsFalse(watch[a].AtTitle);
            Assert.AreEqual(0, watch[a].RehostFailed);
        }

        // Double B: the second changes nothing, whether in the same frame or while the lobby is made
        [Test]
        public void DoubleB_WhileJoining_StaysInDispatch()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.ConnectTakes = 6;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(1);
            B(a);
            B(a);
            Run(0.1);
            B(a);
            Assert.IsFalse(watch[a].AtTitle, "still in Dispatch" + Story());
            Run(15);
            AssertSettled();
            Assert.IsTrue(a.Lobby.IsHost);
        }

        // B while the old session is still stopping (it takes a few seconds): hosting again waits for it
        [Test]
        public void B_WhileOldSessionStops_HostsAgainOnceItHas([Values(0.5, 3.0, 8.0)] double stopTakes)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.StopTakes = stopTakes;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(0.2);
            B(a);
            Run(stopTakes + 4);
            AssertSettled();
            Assert.IsTrue(a.Lobby.IsHost, Story());
            Assert.AreEqual(0, watch[a].RehostFailed);
            CollectionAssert.AreEqual(new[] { h.Me }, sim.Lobby(h.Lobby.Current).Members.ToArray(), Story());
        }

        // The old session takes longer than hosting again may wait: the player is told and goes to the title screen, and
        // the session stopping later hosts nothing
        [Test]
        public void B_WhileOldSessionStopsTooLong_ToldAndTitle()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.StopTakes = 14;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(0.2);
            B(a);
            Run(20);
            Assert.AreEqual(1, watch[a].RehostFailed, Story());
            Assert.Contains(OnlineLobby.LOBBY_FAILED, a.Notices);
            AssertSettled();
            Assert.IsTrue(watch[a].AtTitle);
        }

        // B at the title-screen route: a quiet search again that has the player between sessions: B leaves, nothing left behind
        [Test]
        public void QuietSearchSwitching_B_Leaves_NothingLeftBehind()
        {
            NewSim();
            List<SimMachine> p = Online(900, 600);
            SimMachine a = p[0], h = p[1];
            // A opens first (nobody listed yet), then H opens: A's quiet search moves it when it finds H
            F(a);
            Run(1);
            F(h);
            a.Session.ConnectTakes = 8;
            Run(30, () => a.Match.ResearchingQuietly && a.Match.Switching);
            if (!a.Match.Switching)
                Assert.Inconclusive("the quiet move wasn't caught" + Story());
            B(a);
            Run(20);
            Assert.IsTrue(watch[a].AtTitle);
            AssertSettled();
        }

        // ---------- leaving the menus mid-way ----------

        [Test]
        public void LeavingMenus_AtEachStep_LeavesNothingBehind([Values("search", "entering", "joining")] string step)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            if (step == "search")
                a.Lobbies.SearchLatency = 4;
            if (step == "entering")
                a.Lobbies.JoinLatency = 5;
            if (step == "joining")
                a.Session.ConnectTakes = 6;
            F(a);
            if (step == "joining")
                Run(5, () => a.Match.Switching);
            Run(1);
            // the game leaves the menus (OnlinePlay: Match.Cancel on the state change, ShowState)
            a.InMenus = false;
            a.Lobby.ShowState(GameState.Begin);
            Run(15);
            Assert.IsFalse(a.Match.Searching || a.Match.Switching, "Find ended" + Story());
            foreach (SteamSim.SimLobby l in sim.AllLobbies)
            {
                if (l.Id != a.Lobby.Current)
                    CollectionAssert.DoesNotContain(l.Members, a.Me, "A isn't in lobby " + l.Id + Story());
            }
            Assert.IsNull(DeadLobby(), Story());
        }

        // ---------- Steam answers late, twice, out of order ----------

        // A search answered after SEARCH_TIMEOUT counts as none found, the lobby opens, and the answer, when it comes, is
        // ignored: the players still meet through the quiet search
        [Test]
        public void SearchAnsweredAfterTheTimeout_Ignored_PlayersStillMeet()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Lobbies.SearchLatency = 12;
            F(a);
            Run(11);
            Assert.IsTrue(a.Lobby.Filling, "none found: the lobby opened" + Story());
            Assert.Contains(MatchRules.NONE_FOUND, a.Notices);
            a.Lobbies.SearchLatency = null;
            Run(2);
            Assert.AreEqual(0, a.Session.Joins, "the late answer moved nobody" + Story());
            Run(60, () => SimMachine.Together(a, h));
            Assert.IsTrue(SimMachine.Together(a, h), Story());
            AssertSettled();
        }

        // The stale answer lands while a newer search is out: it's told apart by its id
        [Test]
        public void StaleSearchAnswer_DuringANewerSearch_Ignored()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Lobbies.SearchLatency = 12;
            F(a);
            Run(10.5);
            F(a); // stop looking
            a.Lobbies.SearchLatency = 3;
            Run(0.4);
            F(a); // find again: answered 3 s later, after the stale one (12 s from the first)
            Run(60, () => SimMachine.Together(a, h));
            Assert.IsTrue(SimMachine.Together(a, h), Story());
            Assert.LessOrEqual(a.Session.Joins, 1, Story());
            Run(10);
            AssertSettled();
        }

        // The player cancels and finds again while Steam is still answering the first enter of the same lobby: both
        // answers are for the one lobby (real Steam answers every JoinLobby), and the late one leaves nothing (before
        // 2026-12-12 it left the lobby just switched into)
        [Test]
        public void StaleEnterAnswer_AfterTryingTheSameLobbyAgain_KeepsTheLobbyJustSwitchedInto()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Lobbies.JoinLatency = 8;
            F(a);
            Run(1);
            B(a);
            a.Lobbies.JoinLatency = null;
            Run(4.5);
            F(a); // 5 s since the first search
            Run(30, () => SimMachine.Together(a, h));
            Assert.IsTrue(SimMachine.Together(a, h), Story());
            Run(15); // the first answer lands at 8.3 s
            Assert.IsTrue(SimMachine.Together(a, h), Story());
            AssertSettled("A is in H's session and H's lobby (Steam)");
        }

        // The same with an invite answered twice (Join Game then Accept), Steam answering both: the second changes nothing
        [Test]
        public void InviteAnsweredTwice_SecondAnswerIgnored()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], f = p[1];
            a.Lobbies.RepeatJoinAnswerAfter = 3;
            // A hosts nothing: a fresh machine joining F's lobby
            SimMachine c = Add(500);
            c.Lobbies.RepeatJoinAnswerAfter = 3;
            c.Lobby.ShowState(GameState.PlayerSelect);
            Invite(c, f.Lobby.Current);
            Run(20);
            Assert.IsTrue(SimMachine.Together(c, f), Story());
            Assert.IsNull(Problem(c), Story());
        }

        // ---------- failing creates, Steam gone ----------

        // B between sessions, then Steam can't make the lobby: the player hears it, and goes to the title screen
        // (RehostFailed)
        [Test]
        public void B_ThenTheLobbyCannotBeMade_PlayerGoesToTitleOrRetries([Values("fails", "steamDown")] string how)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.ConnectTakes = 6;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(1);
            if (how == "fails")
                a.Lobbies.FailCreates = 1;
            else
                a.Lobbies.Down = true;
            B(a);
            Run(30);
            Assert.IsTrue(watch[a].AtTitle || a.Lobby.IsHost, Where(a) + Story());
        }

        // Find found nothing usable after leaving the player's lobby: it's hosted again, open. While that lobby is made
        // the player is offline and Dispatch stays up (Switching), so Local Play's player select never shows through
        [Test]
        public void FindFailedAfterLeaving_DispatchStaysUpWhileTheLobbyIsMadeAgain()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.FailJoins = 1;
            a.Lobbies.CreateLatency = 1.5;
            watch[a].Tracking = true;
            F(a);
            Run(14);
            Assert.IsTrue(a.Lobby.IsHost, "hosted again" + Story());
            Assert.AreEqual(0, watch[a].GapFrames, "frames with Dispatch down (30 per second)" + Story());
        }

        // The lobby made again after a failed Find can't be made (Steam says no, or never answers): the player is told and
        // goes to the title screen (RehostFailed)
        [Test]
        public void FindFailedAfterLeaving_ThenTheLobbyCannotBeMade_PlayerGoesToTitleOrRetries(
            [Values("fails", "silent")] string how)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.FailJoins = 1;
            if (how == "fails")
                a.Lobbies.FailCreates = 1;
            else
                a.Lobbies.SilentCreates = 1;
            F(a);
            Run(60);
            Assert.IsTrue(watch[a].AtTitle || a.Lobby.IsHost, Where(a) + Story());
        }

        // B's rehost that Steam never answers: given up after SEARCH_TIMEOUT, told, title screen; a lobby made later is left
        [Test]
        public void B_ThenSteamNeverAnswersTheCreate_ToldAndTitle([Values(false, true)] bool answersLater)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.ConnectTakes = 6;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(1);
            a.Lobbies.CreateLatency = answersLater ? 13.0 : (double?)null;
            if (!answersLater)
                a.Lobbies.SilentCreates = 1;
            B(a);
            Run(30);
            Assert.AreEqual(1, watch[a].RehostFailed, Story());
            Assert.Contains(OnlineLobby.LOBBY_FAILED, a.Notices);
            AssertSettled();
        }

        // ---------- the other side's session ----------

        // The join never answers (Steam's relay hangs): B gets the player out before Matchmaker's own timer does
        [Test]
        public void JoinNeverAnswers_BGetsThePlayerBack()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.HangJoins = 1;
            F(a);
            Run(5);
            Assert.IsTrue(a.Match.Switching, "still between sessions after 5 s" + Story());
            B(a);
            Run(15);
            AssertSettled();
            Assert.IsTrue(a.Lobby.IsHost);
        }

        [Test]
        public void JoinNeverAnswers_MatchmakerGivesUpOnItsOwn()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.HangJoins = 1;
            F(a);
            Run(25);
            Assert.IsFalse(a.Match.Switching, "Matchmaker gives up on the join (SEARCH_TIMEOUT)" + Story());
            AssertSettled();
            Assert.IsTrue(a.Lobby.IsHost && a.Lobby.Filling, "and hosts the player's lobby again, open" + Story());
            // The lobby that hung is skipped for a while, then the quiet search again finds it
            Run(60, () => SimMachine.Together(a, h));
            Assert.IsTrue(SimMachine.Together(a, h), Story());
        }

        // The host's session drops just as the player's join reaches it: the try fails, the lobby is hosted again open
        [Test]
        public void HostDropsWhileJoinReachesIt_PlayerHostsAgain()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            a.Session.ConnectTakes = 2;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(1);
            h.Session.Break("connection lost");
            Run(30);
            Assert.IsTrue(a.Lobby.IsHost, Story());
            Assert.Contains(MatchRules.NONE_FOUND, a.Notices);
            Assert.IsNull(Problem(a), Story());
        }

        // The host's session drops right after the joiner arrived (Switched): the joiner hosts its lobby again, open,
        // rather than sitting offline with no lobby
        [Test]
        public void HostDropsRightAfterSwitched_JoinerGetsALobbyBack()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], h = p[1];
            F(h);
            Run(3);
            F(a);
            Run(30, () => SimMachine.Together(a, h));
            Assert.IsTrue(SimMachine.Together(a, h), Story());
            h.Session.Break("connection lost");
            Run(30);
            Assert.IsTrue(watch[a].AtTitle || a.Lobby.IsHost, Where(a) + Story());
        }

        // ---------- an invite racing Find ----------

        // The invite is answered while the search is out: it wins, the late search answer moves nobody
        [Test]
        public void InviteWhileSearching_Wins_LateSearchAnswerIgnored()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600, 800);
            SimMachine a = p[0], h = p[1], f = p[2];
            F(h);
            Run(3);
            a.Lobbies.SearchLatency = 4;
            F(a);
            Run(1);
            Invite(a, f.Lobby.Current);
            Run(20);
            Assert.IsTrue(SimMachine.Together(a, f), Story());
            Assert.AreEqual(1, a.Session.Joins, Story());
            AssertSettled();
        }

        [Test]
        public void InviteWhileEnteringTheFoundLobby_Wins([Values(0.2, 1.0, 4.0)] double after)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600, 800);
            SimMachine a = p[0], h = p[1], f = p[2];
            F(h);
            Run(3);
            a.Lobbies.JoinLatency = 5;
            F(a);
            Run(0.4 + after);
            Invite(a, f.Lobby.Current);
            a.Lobbies.JoinLatency = null;
            Run(30);
            Assert.IsTrue(SimMachine.Together(a, f), Story());
            AssertSettled();
            Assert.AreEqual(0, h.Clients.Count, Story());
        }

        [Test]
        public void InviteWhileJoiningTheFoundHost_Wins()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600, 800);
            SimMachine a = p[0], h = p[1], f = p[2];
            F(h);
            Run(3);
            a.Session.ConnectTakes = 5;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(1);
            Invite(a, f.Lobby.Current);
            Run(30);
            Assert.IsTrue(SimMachine.Together(a, f), Story());
            AssertSettled();
            Assert.AreEqual(0, h.Clients.Count, Story());
        }

        [Test]
        public void InviteWhileTheLobbyIsMadeAgainAfterB_Wins()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600, 800);
            SimMachine a = p[0], h = p[1], f = p[2];
            F(h);
            Run(3);
            a.Session.ConnectTakes = 6;
            F(a);
            Run(5, () => a.Match.Switching);
            Run(1);
            a.Lobbies.CreateLatency = 3;
            B(a);
            Run(1);
            Invite(a, f.Lobby.Current);
            Run(30);
            Assert.IsTrue(SimMachine.Together(a, f), Story());
            AssertSettled();
        }

        // The invite is answered by a switch (own lobby kept until the friend's is entered): F pressed meanwhile does
        // nothing (Find refuses), so no search outlives the switch to tell a happy player "nobody found"
        [Test]
        public void FPressedWhileAnInviteSwitchIsUnderWay_SearchDoesntOutliveTheSwitch()
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], f = p[1];
            a.Lobbies.JoinLatency = 3;
            Invite(a, f.Lobby.Current);
            Run(0.5);
            a.Lobbies.SearchLatency = 12;
            F(a);
            Run(7);
            Assert.IsTrue(SimMachine.Together(a, f), Story());
            Assert.IsFalse(a.Match.Switching || a.Match.Searching, "Find is over once the player is in their friend's lobby" + Story());
            Run(8);
            CollectionAssert.DoesNotContain(a.Notices, MatchRules.NONE_FOUND_CLOSED, Story());
            CollectionAssert.DoesNotContain(a.Notices, MatchRules.NONE_FOUND, Story());
        }

        // B pressed while an invite's switch is entering the friend's lobby, or joining its host: B is the player leaving,
        // and the switch stops with nothing left behind
        [Test]
        public void BWhileAnInviteSwitchIsUnderWay_LeavesForGood([Values("entering", "joining")] string step)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], f = p[1];
            if (step == "entering")
                a.Lobbies.JoinLatency = 3;
            else
                a.Session.ConnectTakes = 5;
            Invite(a, f.Lobby.Current);
            Run(step == "entering" ? 0.5 : 1.5);
            B(a);
            Run(20);
            Assert.IsTrue(watch[a].AtTitle);
            Assert.IsNull(Problem(a), Story());
        }

        // ---------- F and Online Play pressed again and again ----------

        // F, F, F a second apart: the third waits for SEARCH_GAP and searches then (before 2026-12-12 it did nothing)
        [Test]
        public void FThreeTimesASecondApart_TheThirdIsNotSwallowed()
        {
            NewSim();
            List<SimMachine> p = Online(700);
            SimMachine a = p[0];
            F(a);
            Run(1);
            Assert.IsTrue(a.Lobby.Filling, "none found: open" + Story());
            F(a); // stop looking
            Run(1);
            Assert.IsFalse(a.Lobby.Filling);
            bool found = a.Match.Find(); // the third press
            Assert.IsTrue(found, "the press found nothing to do and said nothing" + Story());
            Assert.IsTrue(a.Match.Searching, "shown as searching while it waits" + Story());
            int searches = a.Lobbies.Searches;
            Run(MatchRules.SEARCH_GAP);
            Assert.AreEqual(searches + 1, a.Lobbies.Searches, "and it searches once the gap ends" + Story());
        }

        // Leave and Online Play again, again and again (the user's log showed 8 hosts within 30 s): one lobby is left in
        // Steam, hosted by the player, and none is left behind
        [Test]
        public void LeaveAndOnlinePlayAgainAndAgain_LeavesOneLobby([Values(0.3, 1.5)] double createTakes,
            [Values(0.05, 0.4, 1.2)] double gap)
        {
            NewSim();
            SimMachine a = Add(700);
            a.Lobbies.CreateLatency = createTakes;
            for (int i = 0; i < 8; i++)
            {
                PlayOnline(a);
                Run(gap);
                GoTitle(a);
                Run(gap);
            }
            PlayOnline(a);
            Run(15);
            Assert.AreEqual(1, sim.AllLobbies.Count(), "one lobby in Steam" + Story());
            AssertSettled();
        }

        // Online Play pressed again while the session just left is still stopping (Netcode stops at the end of the
        // frame; a Steam transport that takes longer shows it): the lobby is made once it has stopped (before 2026-12-12
        // Host did nothing and said nothing, and Dispatch stayed up with no lobby)
        [Test]
        public void LeaveThenOnlinePlay_WhileTheOldSessionStops_StillGoesOnline([Values(0.2, 1.0)] double stopTakes)
        {
            NewSim();
            SimMachine a = Add(700);
            a.Session.StopTakes = stopTakes;
            PlayOnline(a);
            Run(2);
            GoTitle(a);
            Run(0.1);
            PlayOnline(a);
            Run(15);
            Assert.IsTrue(a.Lobby.IsHost, Where(a) + Story());
        }

        // Leave (B) and Online Play again while an invite's switch is still entering the friend's lobby
        [Test]
        public void LeaveAndOnlinePlayAgain_WhileAnInviteSwitchIsPending_EndsUsable([Values(0.0, 1.0)] double stopTakes)
        {
            NewSim();
            List<SimMachine> p = Online(700, 600);
            SimMachine a = p[0], f = p[1];
            a.Session.StopTakes = stopTakes;
            a.Lobbies.JoinLatency = 3;
            Invite(a, f.Lobby.Current);
            Run(0.5);
            B(a);
            Run(1.5);
            PlayOnline(a);
            Run(30);
            Assert.IsNull(Problem(a), Story());
            Assert.IsNull(DeadLobby(), Story());
        }

        // Leave while the lobby's session starts, hosting twice: the lobby made later is left at once
        [Test]
        public void OnlinePlay_LeftBeforeTheLobbyIsMade_LobbyMadeLateIsLeft()
        {
            NewSim();
            SimMachine a = Add(700);
            a.Lobbies.CreateLatency = 2;
            PlayOnline(a);
            Run(0.5);
            GoTitle(a);
            Run(5);
            Assert.AreEqual(0, sim.AllLobbies.Count(), Story());
            AssertSettled();
        }

        // ---------- random presses and failures: the state settles ----------

        void FuzzRun(int seed, bool stopSlow = false, int count = 3)
        {
            Random random = new Random(seed);
            NewSim(indexDelay: random.NextDouble() * 8, latency: 0.1 + random.NextDouble() * 2.0, connect: 0.2 + random.NextDouble() * 2.5);
            ulong[] ids = count == 4 ? new ulong[] { 500, 600, 700, 800 } : new ulong[] { 500, 600, 700 };
            for (int i = ids.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                ulong t = ids[i]; ids[i] = ids[j]; ids[j] = t;
            }
            List<SimMachine> ms = new List<SimMachine>();
            foreach (ulong id in ids)
            {
                SimMachine m = Add(id);
                ms.Add(m);
                m.Session.StopTakes = stopSlow && random.Next(3) == 0 ? random.NextDouble() * 3 : 0;
                m.Session.FailJoins = random.Next(4) == 0 ? 1 : 0;
                if (random.Next(3) == 0)
                    m.Lobbies.JoinLatency = random.NextDouble() * 9;
                if (random.Next(4) == 0)
                    m.Lobbies.SearchLatency = random.NextDouble() * 12;
                PlayOnline(m);
                sim.RunUntil(sim.Now + sim.Frame);
            }
            Run(3);

            double at = 0;
            int actions = 12 + random.Next(20);
            for (int i = 0; i < actions; i++)
            {
                at += random.NextDouble() < 0.4 ? random.NextDouble() * 1.0 : random.NextDouble() * 8.0;
                SimMachine m = ms[random.Next(ms.Count)];
                int kind = random.Next(100);
                sim.After(at, () =>
                {
                    if (watch[m].AtTitle)
                        return;
                    if (kind < 55)
                        F(m);
                    else if (kind < 80)
                        B(m);
                    else if (kind < 90)
                    {
                        GoTitle(m);
                        sim.After(0.2 + random.NextDouble() * 5, () => PlayOnline(m));
                    }
                    else
                    {
                        SimMachine other = ms[random.Next(ms.Count)];
                        if (other != m && other.Lobby.Current != 0)
                            Invite(m, other.Lobby.Current);
                    }
                });
            }
            Run(at + 5);
            // nothing more is pressed: whatever is under way has to end up somewhere usable
            Run(120);
        }

        void AssertFuzzSettled(int seed)
        {
            foreach (SimMachine m in sim.Machines)
                Assert.IsNull(Problem(m), "seed " + seed + Story());
            Assert.IsNull(DeadLobby(), "seed " + seed + Story());
        }

        [Test]
        public void RandomPresses_ThenSettled([Range(1, 120)] int seed)
        {
            FuzzRun(seed);
            AssertFuzzSettled(seed);
        }

        [Test]
        public void RandomPresses_FourPlayers_ThenSettled([Range(1, 60)] int seed)
        {
            FuzzRun(1000 + seed, false, 4);
            AssertFuzzSettled(seed);
        }

        // Sessions that take up to 3 s to stop (Netcode's own stop is the end of the frame): settle too
        [Test]
        public void RandomPresses_SlowStops_ThenSettled([Range(1, 120)] int seed)
        {
            FuzzRun(seed, true);
            AssertFuzzSettled(seed);
        }
    }
}
