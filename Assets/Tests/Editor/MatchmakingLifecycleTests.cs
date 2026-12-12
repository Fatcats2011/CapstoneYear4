using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// The lobby's life around matchmaking, over the simulated Steam (SteamSim): a friend or stranger still connecting
    /// while the host moves on, the lobby closing for a match and opening again, invites during a search, and the seats
    /// the tags show. The breaks found here (playtest, 2026-12-12) are fixed, and their tests run with the rest. What
    /// OnlineGame and Netcode do (the start vote's countdown, bots) isn't
    /// modelled here: the pure rules around them are at the bottom
    /// </summary>
    public class MatchmakingLifecycleTests
    {
        SteamSim sim;

        SimMachine Add(ulong id)
        {
            return sim.Add(id);
        }

        void StartAll(params SimMachine[] machines)
        {
            foreach (SimMachine m in machines)
                m.StartOnline();
            sim.RunUntil(sim.Now + 2);
            foreach (SimMachine m in machines)
                Assert.IsTrue(m.Lobby.IsHost, m.Me + " hosts its own lobby");
        }

        // Every machine given is in one session, in one lobby
        static bool InOneSession(params SimMachine[] machines)
        {
            SimMachine host = Array.Find(machines, m => m.Session.Role == NetworkRole.Host && m.Lobby.IsHost);
            if (host == null)
                return false;
            foreach (SimMachine m in machines)
            {
                if (m == host)
                    continue;
                if (m.Session.Role != NetworkRole.Client || m.Session.HostMachine != host || m.Lobby.Current != host.Lobby.Current)
                    return false;
            }
            return true;
        }

        static string Story(params SimMachine[] machines)
        {
            List<string> all = new List<string>();
            foreach (SimMachine m in machines)
            {
                all.AddRange(m.Events);
                all.Add("notices " + m.Me + ": " + string.Join(" | ", m.Notices));
            }
            all.Sort((x, y) => string.CompareOrdinal(x, y));
            return "\n" + string.Join("\n", all);
        }

        // OnlinePlay.AnswerRequest: why this machine can't answer an invite now (null: it can)
        static string BusyFor(SimMachine m)
        {
            return LobbyRules.Busy(GameState.PlayerSelect, m.Session.Role != NetworkRole.Offline,
                m.Lobby.IsHost && m.Lobby.Current != 0, m.Clients.Count);
        }

        string OpenTag(ulong lobby)
        {
            SteamSim.SimLobby live = sim.Lobby(lobby);
            string tag;
            return live != null && live.Data.TryGetValue(MatchRules.OPEN_KEY, out tag) ? tag : null;
        }

        // ---- A friend (or stranger) who has entered the host's lobby but isn't connected to its session yet -------------

        // The host's Find, or a lone Fill host's search again, moves it away when no machine is connected yet: a friend
        // who entered its lobby a moment ago, and is still connecting over Steam's relay, is dropped with it.
        // Fixed 2026-12-12: OnlineLobby and Matchmaker count Steam lobby members, not only connected machines (HasCompany)
        [Test]
        public void FriendStillConnecting_HostPressesFind_FriendIsNotDropped()
        {
            sim = new SteamSim { ConnectDelay = 4.0 };
            SimMachine a = Add(700);
            SimMachine b = Add(600);
            SimMachine c = Add(500);
            StartAll(a, b, c);
            c.Lobby.SetFill(true);
            sim.RunUntil(sim.Now + 3);

            ulong aLobby = a.Lobby.Current;
            b.Lobby.Answer(aLobby, null);          // the friend accepts A's invite
            sim.RunUntil(sim.Now + 0.8);           // entered A's lobby; its session join is still on its way
            a.PressF();                            // A, with nobody connected yet, looks for a match
            sim.RunUntil(sim.Now + 25, () => InOneSession(a, b));

            Assert.IsTrue(a.Lobby.IsHost && a.Lobby.Current == aLobby, "A is still the host of the lobby its friend entered" + Story(a, b, c));
            Assert.IsTrue(InOneSession(a, b), "the friend ends up in A's session" + Story(a, b, c));
        }

        // A pair in an open lobby (a host and the friend it invited, who pressed Find so the lobby opened) and a lone
        // open host with the LOWER Steam ID. The Steam ID tie-break (MatchRules.MayYieldTo) is only between two lone hosts:
        // a lobby with company is the bigger side, so the lone host moves into the pair's whatever the IDs (before
        // 2026-12-12 it waited alone for ever). With the lone host's ID higher it moved before too (the control)
        [Test]
        public void LoneOpenHostWithLowerId_AndAnOpenPair_Meet()
        {
            LoneOpenHostAndAnOpenPair(500);
            Assert.IsTrue(InOneSession(pairHost, pairFriend, lone), "all three in one lobby within 90 s" + Story(pairHost, pairFriend, lone));
        }

        [Test]
        public void LoneOpenHostWithHigherId_AndAnOpenPair_Meet()
        {
            LoneOpenHostAndAnOpenPair(800);
            Assert.IsTrue(InOneSession(pairHost, pairFriend, lone), "all three in one lobby within 90 s" + Story(pairHost, pairFriend, lone));
        }

        SimMachine pairHost, pairFriend, lone;

        void LoneOpenHostAndAnOpenPair(ulong loneId)
        {
            sim = new SteamSim();
            pairHost = Add(700);
            pairFriend = Add(600);
            lone = Add(loneId);
            StartAll(pairHost, pairFriend, lone);
            lone.PressF();                              // finds nobody: open to anyone, alone
            sim.RunUntil(sim.Now + 3);
            Assert.IsTrue(lone.Lobby.Filling && lone.Lobby.IsHost, "the lone host is open");
            pairFriend.Lobby.Answer(pairHost.Lobby.Current, null);
            sim.RunUntil(sim.Now + 6, () => SimMachine.Together(pairHost, pairFriend));
            Assert.IsTrue(SimMachine.Together(pairHost, pairFriend), "the friend joined" + Story(pairHost, pairFriend, lone));
            pairHost.PressF();                          // friends in: no search, the lobby opens to anyone
            Assert.IsTrue(pairHost.Lobby.Filling);
            sim.RunUntil(sim.Now + 90, () => InOneSession(pairHost, pairFriend, lone));
        }

        // ---- The lobby closing for a match and opening again --------------------------------------------------------------

        // A started match closes the lobby (SetJoinable false), the leavers' seats show free once it's back in the menus,
        // and a lone searcher then finds it again
        [Test]
        public void AfterTheMatch_LeaversSeatsShowFree_AndTheLobbyIsFoundAgain()
        {
            sim = new SteamSim();
            SimMachine a = Add(700);
            SimMachine b = Add(600);
            SimMachine c = Add(650);
            SimMachine d = Add(800);
            StartAll(a, b, c, d);
            a.Lobby.SetFill(true);
            sim.RunUntil(sim.Now + 2);
            ulong lobby = a.Lobby.Current;
            b.Lobby.Answer(lobby, null);
            c.Lobby.Answer(lobby, null);
            sim.RunUntil(sim.Now + 10, () => InOneSession(a, b, c));
            Assert.IsTrue(InOneSession(a, b, c), "B and C joined A" + Story(a, b, c));
            Assert.AreEqual("1", OpenTag(lobby), "one seat left while they sit there");

            // The match starts: the lobby closes. B leaves in the middle of it
            a.Lobby.ShowState(GameState.Begin);
            sim.RunUntil(sim.Now + 3);
            Assert.IsFalse(sim.Lobby(lobby).Joinable, "closed while the match runs");
            b.Session.Leave();
            sim.RunUntil(sim.Now + 2);

            // Back in player select (rematch declined: back to the lobby)
            a.Lobby.ShowState(GameState.PlayerSelect);
            sim.RunUntil(sim.Now + 3);
            Assert.IsTrue(sim.Lobby(lobby).Joinable, "open again");
            Assert.AreEqual("2", OpenTag(lobby), "B's seat shows free");

            d.PressF();
            sim.RunUntil(sim.Now + 30, () => InOneSession(a, c, d));
            Assert.IsTrue(InOneSession(a, c, d), "D found the lobby again" + Story(a, c, d));
        }

        // A search that lists a lobby already in its match (Steam's index is late) fails to enter it: the searcher keeps
        // its own lobby, which opens, and tells the player none was found
        [Test]
        public void StaleListingOfAStartedMatch_SearcherKeepsItsLobby()
        {
            sim = new SteamSim { IndexDelay = 8.0 };
            SimMachine a = Add(500);
            SimMachine d = Add(700);
            StartAll(a, d);
            a.Lobby.SetFill(true);
            sim.RunUntil(sim.Now + 9);               // listed
            a.Lobby.ShowState(GameState.Begin);      // closed now, listed as open for 8 s yet
            sim.RunUntil(sim.Now + 1);
            d.PressF();
            sim.RunUntil(sim.Now + 6);
            Assert.IsTrue(d.Lobby.IsHost && d.Lobby.Current != 0, "D still hosts a lobby" + Story(a, d));
            Assert.IsTrue(d.Lobby.Filling, "which is open to anyone now" + Story(a, d));
            Assert.IsFalse(d.Match.Searching, "and the search is over" + Story(a, d));
            Assert.IsTrue(d.Notices.Contains(MatchRules.NONE_FOUND), "D hears none was found" + Story(a, d));
        }

        // A friend's invite into a lobby whose match has started: Steam refuses the entry (not joinable), and the player
        // hears that the match has started (Steam's answer says it's closed: LobbyRefusal.Closed), not "couldn't join"
        [Test]
        public void InviteIntoAStartedMatch_SaysTheMatchStarted()
        {
            sim = new SteamSim();
            SimMachine a = Add(700);
            SimMachine e = Add(600);
            StartAll(a, e);
            a.Lobby.ShowState(GameState.Begin);
            sim.RunUntil(sim.Now + 1);
            e.Lobby.Answer(a.Lobby.Current, null);
            sim.RunUntil(sim.Now + 3);
            Assert.IsTrue(e.Notices.Contains(JoinRules.STARTED), "E is told the match started: " + string.Join(" | ", e.Notices));
        }

        // ---- Invites during a search ---------------------------------------------------------------------------------------

        // A's Find is under way (it has found open lobby C, and is on its way in or in) when a friend's invite (B's
        // lobby) arrives at any moment: the invite wins and A ends up with B, with no lobby left behind, unless A is
        // already C's client (then the invite is refused: "already online")
        [Test]
        public void InviteDuringFind_AtAnyMoment_InviteWins([Range(0, 44)] int quarterSeconds)
        {
            sim = new SteamSim();
            SimMachine a = Add(700);
            SimMachine b = Add(600);
            SimMachine c = Add(500);
            StartAll(a, b, c);
            c.Lobby.SetFill(true);
            sim.RunUntil(sim.Now + 3);
            a.PressF();
            sim.RunUntil(sim.Now + quarterSeconds * 0.25);

            string busy = BusyFor(a);
            ulong bLobby = b.Lobby.Current;
            a.Lobby.Answer(bLobby, busy);
            sim.RunUntil(sim.Now + 40, () => busy == null && InOneSession(a, b));
            if (busy != null)
                return;   // already online elsewhere: told to leave first, by design
            Assert.IsTrue(InOneSession(a, b), "A ends up in B's session" + Story(a, b, c));
            Assert.IsFalse(a.Match.Searching, "and isn't searching any more" + Story(a, b, c));
        }

        // ---- The seat tag ------------------------------------------------------------------------------------------------------

        // A full open lobby isn't found; when a seat frees it's found again by a lone open host that yields to it
        [Test]
        public void SeatFreedInAFullLobby_IsFoundAgain()
        {
            sim = new SteamSim();
            SimMachine a = Add(500);
            SimMachine b = Add(510);
            SimMachine c = Add(520);
            SimMachine d = Add(530);
            SimMachine e = Add(900);
            StartAll(a, b, c, d, e);
            a.Lobby.SetFill(true);
            sim.RunUntil(sim.Now + 2);
            ulong lobby = a.Lobby.Current;
            b.Lobby.Answer(lobby, null);
            c.Lobby.Answer(lobby, null);
            d.Lobby.Answer(lobby, null);
            sim.RunUntil(sim.Now + 12, () => InOneSession(a, b, c, d));
            Assert.IsTrue(InOneSession(a, b, c, d), "four seats taken" + Story(a, b, c, d));
            sim.RunUntil(sim.Now + 3);   // Steam's list catches up (the sim's host never refuses a full lobby, so a stale listing would let E in)
            Assert.AreEqual("0", OpenTag(lobby));
            Assert.AreEqual("", sim.Lobby(lobby).Data[MatchRules.MM_KEY], "a full lobby leaves the search results (2026-12-12)");

            e.PressF();
            sim.RunUntil(sim.Now + 8);
            Assert.IsFalse(InOneSession(a, e), "E is not let in a full lobby" + Story(a, e));
            Assert.IsTrue(e.Lobby.IsHost && e.Lobby.Filling, "E is open to anyone instead" + Story(a, e));

            d.Session.Leave();
            sim.RunUntil(sim.Now + 40, () => InOneSession(a, b, c, e));
            Assert.IsTrue(InOneSession(a, b, c, e), "E moved into the freed seat" + Story(a, b, c, e));
        }

        // ---- Find pressed again quickly -------------------------------------------------------------------------------------

        // F while looking stops it; F again within SEARCH_GAP of the last search waits for the gap and searches then, shown
        // as searching meanwhile (before 2026-12-12 it did nothing at all)
        [Test]
        public void StopLookingThenFindAgainAtOnce_SearchesAgain()
        {
            sim = new SteamSim();
            SimMachine a = Add(700);
            StartAll(a);
            a.PressF();                       // finds nobody, opens to anyone
            sim.RunUntil(sim.Now + 1.5);
            Assert.IsTrue(a.Lobby.Filling);
            a.PressF();                       // stop looking
            Assert.IsFalse(a.Lobby.Filling);
            sim.RunUntil(sim.Now + 0.5);
            a.PressF();                       // find again
            Assert.IsTrue(a.Match.Searching, "a search runs, or the player is told why not");
        }

        // ---- Pure rules ------------------------------------------------------------------------------------------------------

        // The host's lobby is joinable exactly while the game is in the menus, and a host lets a player in exactly then
        [Test]
        public void JoinableLobby_AndJoinRules_AgreeOnEveryState()
        {
            foreach (GameState state in Enum.GetValues(typeof(GameState)))
            {
                string refusal = JoinRules.RefusalNotice("1.0", "1.0", 1, state);
                Assert.AreEqual(LobbyRules.InTheMenus(state), refusal == null, state.ToString());
            }
        }

        // Public lobbies never get bots, private ones do, whatever else is on
        [Test]
        public void Bots_NeverInAPublicLobby_AlwaysInAPrivateOne()
        {
            foreach (int seated in new[] { 1, 2, 3, 4 })
            {
                Assert.AreEqual(0, BotFill.Needed(seated, BotFill.On(true, true, true)), "public, " + seated);
                Assert.AreEqual(Constants.MAX_PLAYERS - seated, BotFill.Needed(seated, BotFill.On(true, true, false)), "private, " + seated);
            }
        }

        // The start vote and the full lobby: the thresholds, as a queue sees them seat by seat
        [Test]
        public void QueueCounting_ByTheSeat()
        {
            Assert.IsFalse(MatchRules.QueueCounting(1, 1), "a lone player can't start a queue");
            Assert.IsFalse(MatchRules.QueueCounting(2, 1));
            Assert.IsTrue(MatchRules.QueueCounting(2, 2));
            Assert.IsFalse(MatchRules.QueueCounting(3, 1));
            Assert.IsTrue(MatchRules.QueueCounting(3, 2));
            Assert.IsFalse(MatchRules.QueueCounting(4 - 1, 0));
            Assert.IsTrue(MatchRules.QueueCounting(Constants.MAX_PLAYERS, 0), "a full lobby counts without a vote");
        }

        // The countdown with players arriving and leaving: a join doesn't move it, a vote lost drops it, and a
        // seat given up in a full lobby drops it too (a fresh AUTO_START the next time it holds)
        [Test]
        public void AutoStartClock_ArrivalsAndLeavers()
        {
            AutoStartClock clock = new AutoStartClock();
            double at = clock.StartAt(true, 2, 2, 10);
            Assert.AreEqual(10 + MatchRules.AUTO_START, at);
            Assert.AreEqual(at, clock.StartAt(true, 3, 2, 30), "a third player arriving doesn't move it");
            Assert.AreEqual(at, clock.StartAt(true, 4, 2, 40), "nor a full lobby");
            Assert.AreEqual(0, clock.StartAt(true, 3, 0, 50), "a seat leaves a full lobby with no vote left: dropped");
            Assert.AreEqual(55 + MatchRules.AUTO_START, clock.StartAt(true, 4, 0, 55), "full again: a fresh count");
        }

        // ---- Lobbies that failed, and another build (playtest, 2026-12-12) ----------------------------------------------

        // A lobby that banned this player is never tried again in the session, by Find or by the quiet search, though its
        // host has the lower Steam ID and is the one this lone host would yield to
        [Test]
        public void BannedFromALobby_NeverTriedAgain()
        {
            sim = new SteamSim();
            SimMachine a = Add(500);
            SimMachine d = Add(700);
            StartAll(a, d);
            a.Lobby.SetFill(true);
            sim.RunUntil(sim.Now + 3);
            sim.Bans.Add((a.Lobby.Current, d.Me));

            d.PressF();
            sim.RunUntil(sim.Now + 6);
            Assert.IsTrue(d.Lobby.IsHost && d.Lobby.Filling, "D keeps its own lobby, open" + Story(a, d));
            sim.RunUntil(sim.Now + MatchRules.FORGET_FAILED + 60);
            Assert.AreEqual(1, d.Lobbies.Entering.Count(l => l == a.Lobby.Current), "tried once only" + Story(a, d));
            Assert.IsFalse(InOneSession(a, d), Story(a, d));
        }

        // A dead listing (a lobby whose match has started, still listed) on this build and an open lobby on another build:
        // the player hears none was found, not that a player is on another build
        [Test]
        public void ThisBuildsLobbyFailed_AnotherBuildsFound_NotBlamedOnTheBuild()
        {
            sim = new SteamSim { IndexDelay = 8.0 };
            SimMachine a = Add(500);
            SimMachine x = Add(600);
            SimMachine d = Add(700);
            StartAll(a, x, d);
            a.Lobby.SetFill(true);
            x.Lobby.SetFill(true);
            sim.Set(x.Lobby.Current, x.Me, l => l.Data[LobbyRules.BUILD_KEY] = "0.9/older");
            sim.RunUntil(sim.Now + 9);              // both listed
            a.Lobby.ShowState(GameState.Begin);     // A's match starts: closed, listed as open for 8 s yet
            sim.RunUntil(sim.Now + 1);

            d.PressF();
            sim.RunUntil(sim.Now + 6);

            Assert.IsTrue(d.Notices.Contains(MatchRules.NONE_FOUND), Story(a, x, d));
            Assert.IsFalse(d.Notices.Contains(MatchRules.OTHER_BUILD), Story(a, x, d));
        }

        [Test]
        public void OnlyAnotherBuildsLobbyFound_BlamedOnTheBuild()
        {
            sim = new SteamSim();
            SimMachine x = Add(600);
            SimMachine d = Add(700);
            StartAll(x, d);
            x.Lobby.SetFill(true);
            sim.Set(x.Lobby.Current, x.Me, l => l.Data[LobbyRules.BUILD_KEY] = "0.9/older");
            sim.RunUntil(sim.Now + 3);

            d.PressF();
            sim.RunUntil(sim.Now + 3);

            CollectionAssert.AreEqual(new[] { MatchRules.OTHER_BUILD }, d.Notices, Story(x, d));
        }
    }
}
