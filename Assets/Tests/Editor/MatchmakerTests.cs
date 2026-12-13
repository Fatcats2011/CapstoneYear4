using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// Find (Matchmaker) and the lobby switch (OnlineLobby.Switch) over a fake Steam, a fake session and a fake clock.
    /// The player hosts lobby 42, alone, in player select
    /// </summary>
    public class MatchmakerTests
    {
        const string BUILD = "1.2";
        const ulong OWN = 42;

        FakeLobbyService lobbies;
        FakeSessionControl session;
        OnlineLobby lobby;
        Matchmaker match;
        double now;
        int others;
        bool menus;
        List<string> notices;
        List<(ulong lobby, OnlineLobby.SwitchFailure why)> failures;

        double Clock()
        {
            return now;
        }

        int OtherMachines()
        {
            return others;
        }

        bool InMenus()
        {
            return menus;
        }

        void Noticed(string notice)
        {
            notices.Add(notice);
        }

        void SwitchFailed(ulong failed, OnlineLobby.SwitchFailure why)
        {
            failures.Add((failed, why));
        }

        [SetUp]
        public void SetUp()
        {
            now = 100;
            others = 0;
            menus = true;
            lobbies = new FakeLobbyService { Me = 500 };
            session = new FakeSessionControl();
            lobby = new OnlineLobby(lobbies, session, BUILD, Clock, OtherMachines);
            lobby.ShowState(GameState.PlayerSelect);
            match = new Matchmaker(lobbies, lobby, BUILD, Clock, OtherMachines, InMenus);
            notices = new List<string>();
            match.Notice += Noticed;
            failures = new List<(ulong lobby, OnlineLobby.SwitchFailure why)>();
            lobby.SwitchFailed += SwitchFailed;

            lobby.Host(invite: false);
            lobbies.RaiseCreated(OWN);
            Assert.IsTrue(lobby.IsHost);
        }

        // An open lobby of this game and build, found by a search, with its owner and free seats
        void Open(ulong id, ulong owner, int seats)
        {
            lobbies.AddLobby(id, LobbyRules.GAME, BUILD, owner);
            lobbies.SetData(id, MatchRules.MM_KEY, MatchRules.MM_ON);
            lobbies.SetData(id, MatchRules.OPEN_KEY, seats.ToString());
        }

        [Test]
        public void Find_PicksFullest_AndSwitches()
        {
            Open(70, 170, 3);
            Open(71, 171, 1);
            Open(72, 172, 2);

            Assert.IsTrue(match.Find());
            Assert.IsTrue(match.Searching);
            CollectionAssert.AreEqual(new[] { (BUILD, 1) }, lobbies.Searches, "one search, for one seat");
            lobbies.AnswerSearch(70, 71, 72);
            CollectionAssert.AreEqual(new[] { 71UL }, lobbies.Joins, "the fullest that fits");
            CollectionAssert.DoesNotContain(lobbies.Left, OWN, "its own lobby is kept until the new one is entered");

            lobbies.RaiseEntered(71, true);
            CollectionAssert.Contains(lobbies.Left, OWN, "then its own lobby is left");
            Assert.AreEqual(1, session.Leaves, "and its own session");
            CollectionAssert.AreEqual(new[] { 171UL }, session.JoinedHosts, "joins the new lobby's owner");
            Assert.AreEqual(71UL, lobby.Current);
            Assert.IsFalse(lobby.IsHost);
            CollectionAssert.DoesNotContain(lobbies.Left, 71UL, "the new lobby is kept as the old session goes offline");

            session.LetIn();
            Assert.IsFalse(match.Searching, "done once the new host lets it in");
            Assert.IsEmpty(failures);
            Assert.IsEmpty(notices);
        }

        [Test]
        public void Find_AFarLobby_LosesToANearOne_EvenFuller()
        {
            Open(70, 170, 1); // the fullest, but across the world
            Open(71, 171, 2);
            lobbies.SetData(70, MatchRules.LOCATION_KEY, "far");
            lobbies.SetData(71, MatchRules.LOCATION_KEY, "near");
            lobbies.Pings["far"] = MatchRules.MAX_PING + 100;
            lobbies.Pings["near"] = 40;

            Assert.IsTrue(match.Find());
            lobbies.AnswerSearch(70, 71);

            CollectionAssert.AreEqual(new[] { 71UL }, lobbies.Joins, "the near one");
        }

        [Test]
        public void Host_TagsItsLobbyWithWhereItIs_OnceSteamKnows()
        {
            Assert.AreEqual("", lobbies.GetData(OWN, MatchRules.LOCATION_KEY), "Steam doesn't know yet");

            lobbies.MyLocation = "here";
            lobby.ShowLocation();
            Assert.AreEqual("here", lobbies.GetData(OWN, MatchRules.LOCATION_KEY));

            lobbies.MyLocation = "moved";
            lobby.ShowLocation();
            Assert.AreEqual("here", lobbies.GetData(OWN, MatchRules.LOCATION_KEY), "not every tick");
            now += MatchRules.LOCATION_EVERY;
            lobby.ShowLocation();
            Assert.AreEqual("moved", lobbies.GetData(OWN, MatchRules.LOCATION_KEY), "refreshed now and then");
        }

        [Test]
        public void Find_NoneFound_TurnsFillOn_AndTellsNone()
        {
            Assert.IsTrue(match.Find());
            lobbies.AnswerSearch();

            Assert.IsFalse(match.Searching);
            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices);
            Assert.IsTrue(lobby.Filling, "its own lobby opens to anyone");
            CollectionAssert.Contains(lobbies.PublicCalls, (OWN, true));
            Assert.AreEqual(OWN, lobby.Current);
            Assert.IsTrue(lobby.IsHost);
        }

        // Two players in different cities never found each other, and nothing said why (playtest, 2026-12-11): a match
        // open on another build isn't joined, but the player is told to update rather than "no open matches"
        [Test]
        public void Find_OnlyOtherBuilds_NotJoined_TellsToUpdate()
        {
            lobbies.AddLobby(70, LobbyRules.GAME, "1.0/0000000000000001", 170);
            lobbies.SetData(70, MatchRules.MM_KEY, MatchRules.MM_ON);
            lobbies.SetData(70, MatchRules.OPEN_KEY, "3");

            Assert.IsTrue(match.Find());
            lobbies.AnswerSearch(70);

            CollectionAssert.IsEmpty(lobbies.Joins, "another build is never joined");
            CollectionAssert.AreEqual(new[] { MatchRules.OTHER_BUILD }, notices);
            Assert.IsTrue(lobby.Filling, "its own lobby still opens to anyone");
        }

        [Test]
        public void Find_ThreeFailures_StopsAndFills()
        {
            Open(70, 170, 1);
            Open(71, 171, 1);
            Open(72, 172, 2);
            Open(73, 173, 3);

            match.Find();
            lobbies.AnswerSearch(70, 71, 72, 73);
            for (int i = 0; i < 3; i++)
            {
                lobbies.RaiseEntered(lobbies.Joins[lobbies.Joins.Count - 1], false);
                match.Tick();
            }

            CollectionAssert.AreEqual(new[] { 70UL, 71UL, 72UL }, lobbies.Joins, "the fourth is not tried");
            Assert.AreEqual(3, failures.Count);
            Assert.AreEqual(OnlineLobby.SwitchFailure.CouldNotEnter, failures[0].why);
            Assert.IsFalse(match.Searching);
            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices);
            Assert.AreEqual(OWN, lobby.Current, "its own lobby was never left");
            Assert.IsTrue(lobby.Filling);
            Assert.AreEqual(0, session.Leaves);
        }

        [Test]
        public void Find_NoSeat_DoesNotCountATry()
        {
            Open(70, 170, 1);
            Open(71, 171, 1);
            Open(72, 172, 2);
            Open(73, 173, 3);

            match.Find();
            lobbies.AnswerSearch(70, 71, 72, 73);
            lobbies.RaiseEntered(70, true);
            session.TurnAway(JoinRules.FULL); // another took the last seat first
            CollectionAssert.AreEqual(new[] { (70UL, OnlineLobby.SwitchFailure.NoSeat) }, failures);
            Assert.AreEqual(0UL, lobby.Current, "the full lobby is left");
            match.Tick();

            for (int i = 0; i < 3; i++)
            {
                lobbies.RaiseEntered(lobbies.Joins[lobbies.Joins.Count - 1], false);
                match.Tick();
            }

            CollectionAssert.AreEqual(new[] { 70UL, 71UL, 72UL, 73UL }, lobbies.Joins, "three more tries after the full one");
            Assert.IsFalse(match.Searching);
            Assert.IsEmpty(notices, "told once the lobby is open (playtest, 2026-12-12)");
            Assert.AreEqual(2, lobbies.Creates.Count, "its own lobby was left, so it hosts a new one");
            lobbies.RaiseCreated(43);
            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices);
            Assert.AreEqual(43UL, lobby.Current);
            Assert.IsTrue(lobby.IsHost);
            Assert.IsTrue(lobby.Filling, "open to anyone");
            Assert.IsEmpty(lobbies.Invites, "without the invite dialog");
        }

        [Test]
        public void Find_SomeoneJoinsDuringSearch_StaysHost()
        {
            Open(70, 170, 1);

            Assert.IsTrue(match.Find());
            others = 1; // a friend joined
            match.Tick();
            Assert.IsFalse(match.Searching, "the search is cancelled");

            lobbies.AnswerSearch(70);
            Assert.IsEmpty(lobbies.Joins, "and its answer ignored");
            Assert.AreEqual(OWN, lobby.Current);
            Assert.IsTrue(lobby.IsHost);
            Assert.IsFalse(lobby.Filling);
            Assert.IsEmpty(notices);
        }

        [Test]
        public void Find_WithFriends_OpensLobby_NoSearch()
        {
            others = 1;

            Assert.IsTrue(match.Find());
            Assert.IsTrue(lobby.Filling, "the lobby is open to strangers");
            Assert.IsFalse(match.Searching);
            Assert.IsEmpty(lobbies.Searches);
            Assert.IsEmpty(notices);
        }

        [Test]
        public void Find_WithFriends_AlreadyFilling_False()
        {
            others = 1;
            lobby.SetFill(true);

            Assert.IsFalse(match.Find());
            Assert.IsTrue(lobby.Filling);
            Assert.IsEmpty(lobbies.Searches);
            Assert.IsEmpty(notices);
        }

        // Playtest, 2026-12-12: a Find within SEARCH_GAP of the last search waits for the gap, shown as searching, instead of
        // doing nothing at all
        [Test]
        public void Find_TooSoon_WaitsForTheGap()
        {
            Assert.IsTrue(match.Find());
            lobbies.AnswerSearch();
            lobby.SetFill(false);
            now += 2;

            Assert.IsTrue(match.Find(), "a second Find 2 s later waits");
            Assert.IsTrue(match.Searching, "shown as searching meanwhile");
            Assert.IsFalse(match.Find(), "a third does nothing more");
            Assert.AreEqual(1, lobbies.Searches.Count);
            match.Tick();
            Assert.AreEqual(1, lobbies.Searches.Count, "not before the gap ends");

            now += MatchRules.SEARCH_GAP;
            match.Tick();
            Assert.AreEqual(2, lobbies.Searches.Count, "once the gap has passed");
        }

        [Test]
        public void Find_TooSoon_Cancelled_NeverSearches()
        {
            Assert.IsTrue(match.Find());
            lobbies.AnswerSearch();
            lobby.SetFill(false);
            now += 2;
            Assert.IsTrue(match.Find());

            match.Cancel();
            Assert.IsFalse(match.Searching);
            now += MatchRules.SEARCH_GAP;
            match.Tick();
            Assert.AreEqual(1, lobbies.Searches.Count, "B dropped the waiting search");
        }

        [Test]
        public void Tick_FillingAlone_ResearchesEvery15s()
        {
            lobby.SetFill(true);

            now += MatchRules.RESEARCH - 1;
            match.Tick();
            Assert.IsEmpty(lobbies.Searches);

            now += 1;
            match.Tick();
            Assert.AreEqual(1, lobbies.Searches.Count, "a lone Fill host searches again");
            Assert.IsTrue(match.ResearchingQuietly);
            Assert.IsFalse(match.Searching, "quietly: not shown as the player's Find");
            lobbies.AnswerSearch();
            Assert.IsFalse(match.ResearchingQuietly);
            Assert.IsEmpty(notices, "a quiet search: nobody is told nothing was found");

            now += MatchRules.RESEARCH - 1;
            match.Tick();
            Assert.AreEqual(1, lobbies.Searches.Count);
            now += 1;
            match.Tick();
            Assert.AreEqual(2, lobbies.Searches.Count, "every 15 s");

            lobbies.AnswerSearch();
            others = 1;
            now += MatchRules.RESEARCH;
            match.Tick();
            // Playtest, 2026-12-12: open lobbies merge, so a host with company searches too, for room for its whole party
            Assert.AreEqual(3, lobbies.Searches.Count, "with company, a party's search");
            Assert.AreEqual(2, lobbies.Searches[2].seats, "for a lobby with room for both");
        }

        // Two lone open hosts: only the higher Steam ID moves
        [Test]
        public void Tick_YieldsOnlyToLowerId()
        {
            Open(70, 600, 3); // first by id, but its owner's ID is higher: they'd join this lobby instead
            Open(71, 400, 3);
            lobby.SetFill(true);

            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70, 71);

            CollectionAssert.AreEqual(new[] { 71UL }, lobbies.Joins, "only the lower ID's lobby");
        }

        // Steam only tells a member who a lobby's owner is, so a search reads it from the host's own owner tag
        [Test]
        public void Tick_TieBreak_ReadsTheOwnerTag_NotLobbyOwner()
        {
            // Owners stays unset (as on Steam for a lobby not joined yet); only the tag says who hosts
            foreach (var (id, owner) in new[] { (70UL, 600UL), (71UL, 400UL) })
            {
                lobbies.SetData(id, LobbyRules.GAME_KEY, LobbyRules.GAME);
                lobbies.SetData(id, LobbyRules.BUILD_KEY, BUILD);
                lobbies.SetData(id, MatchRules.MM_KEY, MatchRules.MM_ON);
                lobbies.SetData(id, MatchRules.OPEN_KEY, "3"); // lone hosts: the tie-break decides
                lobbies.SetData(id, MatchRules.OWNER_KEY, owner.ToString());
            }
            lobby.SetFill(true);

            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70, 71);

            CollectionAssert.AreEqual(new[] { 71UL }, lobbies.Joins, "yields to the lower ID from its tag only");
        }

        [Test]
        public void Tick_TieBreak_MissingOwnerTag_NeverYields()
        {
            lobbies.SetData(70, LobbyRules.GAME_KEY, LobbyRules.GAME);
            lobbies.SetData(70, LobbyRules.BUILD_KEY, BUILD);
            lobbies.SetData(70, MatchRules.MM_KEY, MatchRules.MM_ON);
            lobbies.SetData(70, MatchRules.OPEN_KEY, "3"); // a lone host: the tie-break decides
            lobbies.Owners[70] = 1; // not readable before joining, so never used
            lobby.SetFill(true);

            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70);

            Assert.IsEmpty(lobbies.Joins, "an unknown owner is never yielded to");
        }

        [Test]
        public void Switch_RefusedTags_KeepsOwnLobby()
        {
            lobbies.AddLobby(77, LobbyRules.GAME, "9.9", 177); // another build

            Assert.IsTrue(lobby.Switch(77));
            lobbies.RaiseEntered(77, true);

            CollectionAssert.AreEqual(new[] { (77UL, OnlineLobby.SwitchFailure.Refused) }, failures);
            CollectionAssert.AreEqual(new[] { 77UL }, lobbies.Left, "only the refused lobby is left");
            Assert.AreEqual(OWN, lobby.Current);
            Assert.IsTrue(lobby.IsHost);
            Assert.AreEqual(0, session.Leaves);
            Assert.IsEmpty(session.JoinedHosts);
        }

        [Test]
        public void Switch_WithOthersInSession_NotAllowed()
        {
            Open(77, 177, 1);
            others = 1;

            Assert.IsFalse(lobby.Switch(77));
            Assert.IsEmpty(lobbies.Joins);
        }

        [Test]
        public void Switch_JoinFailsAfterLeaving_RehostsFilled()
        {
            Open(70, 170, 1);
            session.JoinWorks = false;

            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            CollectionAssert.AreEqual(new[] { (70UL, OnlineLobby.SwitchFailure.JoinFailed) }, failures);
            CollectionAssert.Contains(lobbies.Left, OWN);
            CollectionAssert.Contains(lobbies.Left, 70UL, "the lobby it couldn't play in is left");
            Assert.AreEqual(1, lobbies.Creates.Count, "nothing started while the old session stops");

            match.Tick();
            Assert.IsFalse(match.Searching);
            Assert.IsEmpty(notices, "told once the lobby is open (playtest, 2026-12-12)");
            Assert.AreEqual(2, lobbies.Creates.Count, "a new lobby");
            lobbies.RaiseCreated(43);
            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices);
            Assert.AreEqual(43UL, lobby.Current);
            Assert.IsTrue(lobby.IsHost);
            Assert.IsTrue(lobby.Filling, "open to anyone");
            Assert.IsEmpty(lobbies.Invites);
        }

        [Test]
        public void LateFoundAfterCancel_Ignored()
        {
            Open(70, 170, 1);

            match.Find();
            match.Cancel();
            Assert.IsFalse(match.Searching);
            lobbies.AnswerSearch(70);

            Assert.IsEmpty(lobbies.Joins);
            Assert.IsFalse(lobby.Filling, "a cancelled search changes nothing");
            Assert.IsEmpty(notices);
        }

        [Test]
        public void LateEnteredAfterCancel_Left()
        {
            Open(70, 170, 1);

            match.Find();
            lobbies.AnswerSearch(70);
            match.Cancel();
            lobbies.RaiseEntered(70, true);

            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Left, "the lobby answering late is left");
            Assert.AreEqual(OWN, lobby.Current);
            Assert.IsTrue(lobby.IsHost);
            Assert.IsEmpty(session.JoinedHosts);
        }

        // Finding 1: the player leaving once the old lobby was left
        [Test]
        public void Cancel_AfterLeavingOwnLobby_LeavesTheNewLobbyAndSession()
        {
            Open(70, 170, 1);

            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            Assert.AreEqual(70UL, lobby.Current, "joining the new host");

            match.Cancel();
            Assert.IsFalse(match.Searching);
            Assert.AreEqual(0UL, lobby.Current, "no lobby held");
            CollectionAssert.Contains(lobbies.Left, 70UL);
            Assert.AreEqual(2, session.Leaves, "the joining session is left too");
            Assert.IsFalse(session.IsRunning);

            session.LetIn(); // too late
            match.Tick();
            Assert.IsEmpty(notices, "quietly");
            Assert.AreEqual(1, lobbies.Creates.Count, "no fallback");
            Assert.IsTrue(match.Find() == false, "not hosting any more");
        }

        // Finding 2: leaving the menus while a lobby is being entered
        [Test]
        public void LeavingTheMenusWhileEntering_StopsQuietly()
        {
            Open(70, 170, 1);
            Open(71, 171, 2);

            match.Find();
            lobbies.AnswerSearch(70, 71);
            lobby.ShowState(GameState.Loading);
            menus = false;
            CollectionAssert.AreEqual(new[] { (70UL, OnlineLobby.SwitchFailure.CouldNotEnter) }, failures, "Find hears it");

            match.Tick();
            Assert.IsFalse(match.Searching);
            lobbies.RaiseEntered(70, true);
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins, "the next lobby isn't tried");
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Left, "the late answer is left");
            Assert.AreEqual(OWN, lobby.Current);
            Assert.IsFalse(lobby.Filling, "no fallback");
            Assert.IsEmpty(notices);
        }

        // Finding 2: Steam never answers the search
        [Test]
        public void SearchNeverAnswered_TimesOut_AsNoneFound()
        {
            Open(70, 170, 1);
            match.Find();

            now += MatchRules.SEARCH_TIMEOUT - 1;
            match.Tick();
            Assert.IsTrue(match.Searching);

            now += 1;
            match.Tick();
            Assert.IsFalse(match.Searching);
            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices);
            Assert.IsTrue(lobby.Filling);

            lobbies.AnswerSearch(70);
            Assert.IsEmpty(lobbies.Joins, "a late answer is ignored");
        }

        // A search that timed out answers late, during the next Find: it isn't taken as the new search's answer
        [Test]
        public void TimedOutSearch_AnswersDuringTheNextFind_Ignored()
        {
            Open(70, 170, 1);
            Open(71, 171, 1);
            match.Find();
            int timedOut = lobbies.Searches.Count;
            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();
            Assert.IsFalse(match.Searching);
            notices.Clear();

            Assert.IsTrue(match.Find());
            lobbies.AnswerSearchFor(timedOut, 70);
            Assert.IsEmpty(lobbies.Joins, "the old search's answer is ignored");
            Assert.IsTrue(match.Searching, "the new search still waits for its own");

            lobbies.AnswerSearch(71);
            CollectionAssert.AreEqual(new[] { 71UL }, lobbies.Joins, "the new search's answer is taken");
            Assert.IsEmpty(notices);
        }

        // The same after B: a cancelled search answering during the next Find is ignored
        [Test]
        public void CancelledSearch_AnswersDuringTheNextFind_Ignored()
        {
            Open(70, 170, 1);
            Open(71, 171, 1);
            match.Find();
            int cancelled = lobbies.Searches.Count;
            match.Cancel();
            now += MatchRules.SEARCH_GAP;

            Assert.IsTrue(match.Find());
            lobbies.AnswerSearchFor(cancelled, 70);
            Assert.IsEmpty(lobbies.Joins, "the cancelled search's answer is ignored");
            Assert.IsTrue(match.Searching, "the new search still waits for its own");

            lobbies.AnswerSearch(71);
            CollectionAssert.AreEqual(new[] { 71UL }, lobbies.Joins, "the new search's answer is taken");
            Assert.IsEmpty(notices);
        }

        // Steam (or SteamLobbyService without it) can answer before Search returns: that answer is still this search's
        [Test]
        public void SearchAnsweredBeforeItReturns_Taken()
        {
            lobbies.AnswerSearchAtOnce = true;

            Assert.IsTrue(match.Find());

            Assert.IsFalse(match.Searching);
            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices);
            Assert.IsTrue(lobby.Filling);
        }

        // Finding 3: a lone Fill host outside the menus (in a match) doesn't search or move
        [Test]
        public void NotInMenus_NoFindAndNoResearch()
        {
            lobby.SetFill(true);
            menus = false;

            Assert.IsFalse(match.Find());
            now += MatchRules.RESEARCH * 2;
            match.Tick();
            Assert.IsEmpty(lobbies.Searches);
        }

        // Finding 3: a search answering after the player left the menus
        [Test]
        public void FoundAfterLeavingTheMenus_Ignored()
        {
            Open(70, 170, 1);
            lobby.SetFill(true);
            now += MatchRules.RESEARCH;
            match.Tick();
            Assert.AreEqual(1, lobbies.Searches.Count);

            menus = false;
            lobbies.AnswerSearch(70);
            Assert.IsEmpty(lobbies.Joins);
            Assert.IsFalse(match.ResearchingQuietly);
        }

        // Playtest, 2026-12-11: eight "hosting" lines in a row with nothing between them couldn't be told apart from a
        // player going in and out of Online Play. Every step that leaves or hosts again now says so, in counts only
        [Test]
        public void Switch_JoinFailsAfterLeaving_LogsEachStep()
        {
            Open(70, 170, 1);
            session.JoinWorks = false;

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Log, "Matchmaking: find: searching");
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Log, "Matchmaking: moving into a found match (1 of 1)");
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Log, "Matchmaking: couldn't move into a found match: JoinFailed");
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Log, "Matchmaking: hosting again, open to anyone");
            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            match.Tick();
        }

        [Test]
        public void SearchTimesOut_Logged()
        {
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Log, "Matchmaking: search timed out");
            match.Find();
            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();
        }

        // Finding 4: no retry or fallback once the player left the menus
        [Test]
        public void RetryAfterLeaving_NotInMenus_StopsQuietly()
        {
            Open(70, 170, 1);
            Open(71, 171, 2);
            session.JoinWorks = false;

            match.Find();
            lobbies.AnswerSearch(70, 71);
            lobbies.RaiseEntered(70, true); // JoinFailed after leaving
            menus = false;
            match.Tick();

            Assert.IsFalse(match.Searching);
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins, "the next lobby isn't tried");
            Assert.AreEqual(1, lobbies.Creates.Count, "no lobby hosted again");
            Assert.IsEmpty(notices);
        }

        // Finding 4: a candidate that can't be tried yet isn't skipped
        [Test]
        public void Retry_WhileTheLastSessionStops_WaitsInsteadOfSkipping()
        {
            Open(70, 170, 1);
            Open(71, 171, 2);

            match.Find();
            lobbies.AnswerSearch(70, 71);
            lobbies.RaiseEntered(70, true);
            session.TurnAway(JoinRules.FULL);
            session.IsRunning = true; // still stopping

            match.Tick();
            match.Tick();
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins, "not yet");
            Assert.IsTrue(match.Searching);
            Assert.IsEmpty(notices, "no false \"no open matches\"");

            session.IsRunning = false;
            match.Tick();
            CollectionAssert.AreEqual(new[] { 70UL, 71UL }, lobbies.Joins, "then the next lobby");
        }

        // Finding 4: a session that never stops doesn't keep Find waiting forever
        [Test]
        public void Found_AHugeAnswer_OnlyTheFirstMaxResultsAreRead()
        {
            // Steam's answer is capped in SteamLobbyService; Find doesn't count on it
            ulong[] huge = new ulong[100000];
            for (int i = 0; i < huge.Length; i++)
                huge[i] = 1000 + (ulong)i;

            match.Find();
            lobbies.Reads = 0;
            lobbies.AnswerSearch(huge);

            Assert.LessOrEqual(lobbies.Reads, MatchRules.MAX_RESULTS * 5, "five tags per lobby looked at, the owner's among them");
            Assert.IsFalse(match.Searching, "none of them is this game's: none found");
        }

        [Test]
        public void Found_AgainAfterTheAnswer_IsIgnored()
        {
            // Steam (or a fake answer) repeating itself doesn't start a second round of tries
            Open(70, 170, 1);
            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.AnswerSearch(70);
            lobbies.AnswerSearch(70);

            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins);
        }

        // M-8: the notice says the lobby is open only when it is
        [Test]
        public void Retry_SessionNeverStops_GivesUpAsNoneFound_WithoutClaimingAnOpenLobby()
        {
            Open(70, 170, 1);
            Open(71, 171, 2);

            match.Find();
            lobbies.AnswerSearch(70, 71);
            lobbies.RaiseEntered(70, true);
            session.TurnAway(JoinRules.FULL);
            session.IsRunning = true;
            match.Tick();
            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();

            Assert.IsFalse(match.Searching);
            Assert.AreEqual(1, lobbies.Creates.Count, "no lobby can be hosted while the old session still runs");
            Assert.IsEmpty(notices, "so it isn't said to be open");
            // Playtest, 2026-12-12: the lobby is hosted again with Dispatch up, and given up after SEARCH_TIMEOUT: the
            // player hears it failed and goes back to the title screen (RehostFailed)
            Assert.IsTrue(match.Switching, "Dispatch stays up while it's hosted again");
            int failed = 0;
            match.RehostFailed += () => failed++;
            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();
            Assert.AreEqual(1, failed);
            CollectionAssert.AreEqual(new[] { OnlineLobby.LOBBY_FAILED }, notices);
            Assert.IsFalse(match.Switching);
        }

        // I-1: Fill turned off stops a quiet search: its answer neither opens the lobby again nor moves the host
        [Test]
        public void QuietSearch_FillTurnedOff_StopsAndNeverReopens()
        {
            lobby.SetFill(true);
            now += MatchRules.RESEARCH;
            match.Tick();
            Assert.IsTrue(match.ResearchingQuietly);

            lobby.SetFill(false);
            int publicCalls = lobbies.PublicCalls.Count;
            Assert.IsFalse(match.ResearchingQuietly, "stopped");
            lobbies.AnswerSearch();

            Assert.IsFalse(lobby.Filling);
            Assert.AreEqual(publicCalls, lobbies.PublicCalls.Count, "no new (OWN, true): the lobby isn't made public again");
            Assert.IsEmpty(notices);
        }

        // I-1: Fill turned off while a quiet search enters a stranger's lobby: the host stays
        [Test]
        public void QuietSearch_FillTurnedOffWhileEntering_HostStays()
        {
            Open(70, 400, 1);
            lobby.SetFill(true);
            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70);
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins);

            lobby.SetFill(false);
            lobbies.RaiseEntered(70, true);

            CollectionAssert.Contains(lobbies.Left, 70UL, "the stranger's lobby answering late is left");
            Assert.AreEqual(OWN, lobby.Current);
            Assert.IsTrue(lobby.IsHost);
            Assert.AreEqual(0, session.Leaves, "its own session is kept");
            Assert.IsEmpty(session.JoinedHosts);
            Assert.IsFalse(lobby.Filling);
        }

        // I-1: the same for the player's Find, Fill turned off mid-search
        [Test]
        public void Find_FillTurnedOffMidSearch_StopsAndStaysFriendsOnly()
        {
            lobby.SetFill(true);
            Assert.IsTrue(match.Find());

            lobby.SetFill(false);
            int publicCalls = lobbies.PublicCalls.Count;
            Assert.IsFalse(match.Searching, "stopped");
            lobbies.AnswerSearch();
            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();

            Assert.IsFalse(lobby.Filling);
            Assert.AreEqual(publicCalls, lobbies.PublicCalls.Count, "no fallback opens it");
            Assert.IsEmpty(notices);
        }

        // M-5 with I-1: the switch leaving the host's open lobby (back to friends only) isn't the host turning Fill off
        [Test]
        public void QuietSwitch_LeavingTheOpenLobby_GoesOn()
        {
            Open(70, 400, 1);
            lobby.SetFill(true);
            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);

            Assert.AreEqual((OWN, false), lobbies.PublicCalls[lobbies.PublicCalls.Count - 1], "its own lobby friends only as it's left");
            Assert.IsTrue(match.ResearchingQuietly, "the switch goes on");
            Assert.IsTrue(match.Switching, "between sessions");
            CollectionAssert.AreEqual(new[] { 400UL }, session.JoinedHosts);

            session.LetIn();
            Assert.IsFalse(match.ResearchingQuietly);
            Assert.IsFalse(match.Switching);
            Assert.AreEqual(70UL, lobby.Current);
        }

        // A quiet search that left its lobby and found nothing hosts again, open as the host had it, and says nothing
        [Test]
        public void QuietSwitch_FailsAfterLeaving_HostsAgainOpen_Quietly()
        {
            Open(70, 400, 1);
            session.JoinWorks = false;
            lobby.SetFill(true);
            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true); // can't join its host, after leaving
            match.Tick();

            Assert.IsFalse(match.ResearchingQuietly);
            Assert.AreEqual(2, lobbies.Creates.Count, "hosted again");
            lobbies.RaiseCreated(43);
            Assert.IsTrue(lobby.Filling, "open to anyone, as the host had it");
            Assert.IsEmpty(notices);
        }

        // M-6: Switching covers only the moment between sessions, for the player's Find and a quiet search alike
        [Test]
        public void Switching_OnlyBetweenSessions()
        {
            Open(70, 170, 1);

            match.Find();
            Assert.IsFalse(match.Switching, "searching: still hosting");
            lobbies.AnswerSearch(70);
            Assert.IsFalse(match.Switching, "entering the found lobby: still hosting");
            lobbies.RaiseEntered(70, true);
            Assert.IsTrue(match.Switching, "its own session left, the new host not reached yet");
            Assert.IsTrue(match.Searching);

            session.LetIn();
            Assert.IsFalse(match.Switching);
            Assert.IsFalse(match.Searching);
        }

        // M-7: hosts with no free seat don't count as tries, but no more than MAX_ATTEMPTS lobbies are moved into
        [Test]
        public void Find_NoSeatRefusals_CappedAtMaxAttempts()
        {
            int lobbiesFound = MatchRules.MAX_ATTEMPTS + 2;
            ulong[] found = new ulong[lobbiesFound];
            for (int i = 0; i < lobbiesFound; i++)
            {
                found[i] = 70 + (ulong)i;
                Open(found[i], 170 + (ulong)i, 1);
            }

            match.Find();
            lobbies.AnswerSearch(found);
            for (int i = 0; i < lobbiesFound && match.Searching; i++)
            {
                lobbies.RaiseEntered(lobbies.Joins[lobbies.Joins.Count - 1], true);
                session.TurnAway(JoinRules.FULL); // another took the last seat first
                match.Tick();
            }

            Assert.AreEqual(MatchRules.MAX_ATTEMPTS, lobbies.Joins.Count, "the rest aren't tried");
            Assert.IsFalse(match.Searching);
            Assert.AreEqual(2, lobbies.Creates.Count, "it ends as none found: its own lobby was left, so it hosts again");
            lobbies.RaiseCreated(43);
            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices, "told once the lobby is open");
        }

        // Deferred T5: a found lobby Steam never answers is a failed try after SEARCH_TIMEOUT
        [Test]
        public void FoundLobbyNeverAnswers_TimesOut_AndTheNextIsTried()
        {
            Open(70, 170, 1);
            Open(71, 171, 2);

            match.Find();
            lobbies.AnswerSearch(70, 71);
            now += MatchRules.SEARCH_TIMEOUT - 1;
            match.Tick();
            Assert.IsEmpty(failures, "not yet");

            now += 1;
            match.Tick();
            CollectionAssert.AreEqual(new[] { (70UL, OnlineLobby.SwitchFailure.CouldNotEnter) }, failures);
            match.Tick();
            CollectionAssert.AreEqual(new[] { 70UL, 71UL }, lobbies.Joins, "the next lobby");
            Assert.IsTrue(match.Searching);

            lobbies.RaiseEntered(70, true); // too late
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Left, "the late answer is left");
            Assert.AreEqual(OWN, lobby.Current, "its own lobby kept while 71 is entered");
            Assert.IsTrue(lobby.IsHost);
            Assert.AreEqual(0, session.Leaves);
        }

        // M-4: a friend's invite answered between sessions drops the switch first, then joins the friend
        [Test]
        public void Answer_WhileSwitching_CancelsTheSwitch_ThenJoinsTheFriend()
        {
            Open(70, 170, 1);
            lobbies.AddLobby(9, LobbyRules.GAME, BUILD, 99);

            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            Assert.IsTrue(match.Switching);

            lobby.Answer(9, null); // offline for the moment, so not busy
            Assert.IsFalse(match.Searching, "Find stops");
            Assert.IsFalse(match.Switching);
            CollectionAssert.Contains(lobbies.Left, 70UL, "the switch's lobby is left");
            Assert.AreEqual(2, session.Leaves, "and the session joining its host");
            Assert.AreEqual(9UL, lobbies.Joins[lobbies.Joins.Count - 1], "then the friend's lobby is entered");

            lobbies.RaiseEntered(9, true);
            CollectionAssert.AreEqual(new[] { 170UL, 99UL }, session.JoinedHosts);
            Assert.AreEqual(9UL, lobby.Current);

            session.LetIn();
            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();
            Assert.AreEqual(9UL, lobby.Current, "no switch or fallback takes it out again");
            Assert.AreEqual(1, lobbies.Creates.Count);
            Assert.IsEmpty(notices);
        }

        // M-4: between two tries (no lobby, no session) an invite stops Find before the next lobby is tried
        [Test]
        public void Answer_BetweenTries_NextLobbyNotTried()
        {
            Open(70, 170, 1);
            Open(71, 171, 2);
            lobbies.AddLobby(9, LobbyRules.GAME, BUILD, 99);

            match.Find();
            lobbies.AnswerSearch(70, 71);
            lobbies.RaiseEntered(70, true);
            session.TurnAway(JoinRules.FULL);
            Assert.AreEqual(0UL, lobby.Current);

            lobby.Answer(9, null);
            match.Tick();

            Assert.IsFalse(match.Searching);
            CollectionAssert.AreEqual(new[] { 70UL, 9UL }, lobbies.Joins, "71 isn't tried");
        }

        // M-4: while this machine still hosts its own lobby it's busy: the invite is refused and the switch goes on
        [Test]
        public void Answer_Busy_LeavesTheSwitchAlone()
        {
            Open(70, 170, 1);
            lobbies.AddLobby(9, LobbyRules.GAME, BUILD, 99);

            match.Find();
            lobbies.AnswerSearch(70);
            lobby.Answer(9, LobbyRules.ALREADY_ONLINE);

            Assert.IsTrue(match.Searching);
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins);
            lobbies.RaiseEntered(70, true);
            CollectionAssert.AreEqual(new[] { 170UL }, session.JoinedHosts, "the switch carries on");
        }

        // The player's Find has left lobby 42 for lobby 70's host, who hasn't let this machine in yet
        void FindLeavesForSeventy()
        {
            Open(70, 170, 1);
            Assert.IsTrue(match.Find());
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            Assert.IsTrue(match.Switching, "between sessions");
        }

        // R1: B between sessions on the player's Find hosts their lobby again, friends only as it was and without the
        // invite dialog. Dispatch stays up (Switching) until it hosts
        [Test]
        public void BackBetweenSessions_Find_HostsTheLobbyAgain_AsItWas()
        {
            FindLeavesForSeventy();

            Assert.IsTrue(match.BackBetweenSessions(), "the player stays in Dispatch");
            Assert.IsFalse(match.Searching, "Find stops");
            CollectionAssert.Contains(lobbies.Left, 70UL, "the switch's lobby is left");
            Assert.AreEqual(2, session.Leaves, "and the session joining its host");
            Assert.AreEqual(2, lobbies.Creates.Count, "a lobby is made to host in again");
            Assert.IsTrue(match.Switching, "Dispatch stays up while it's made");

            lobbies.RaiseCreated(43);
            Assert.AreEqual(43UL, lobby.Current);
            Assert.IsTrue(lobby.IsHost, "hosting again");
            Assert.IsFalse(lobby.Filling, "friends only, as it was");
            CollectionAssert.DoesNotContain(lobbies.PublicCalls, (43UL, true));
            Assert.IsEmpty(lobbies.Invites, "without the invite dialog");
            Assert.IsFalse(match.Switching);
            Assert.IsEmpty(notices);
        }

        // R1: an open lobby is hosted again open (Fill as it was when the search began)
        [Test]
        public void BackBetweenSessions_FindFromAnOpenLobby_HostsItAgainOpen()
        {
            lobby.SetFill(true);
            FindLeavesForSeventy();

            Assert.IsTrue(match.BackBetweenSessions());
            lobbies.RaiseCreated(43);

            Assert.IsTrue(lobby.Filling, "open to anyone, as it was");
            CollectionAssert.Contains(lobbies.PublicCalls, (43UL, true));
            Assert.IsEmpty(lobbies.Invites);
        }

        // R1: Fill turned on while the search still held the lobby is the state it had before the switch
        [Test]
        public void BackBetweenSessions_FillTurnedOnMidSearch_HostsItAgainOpen()
        {
            Open(70, 170, 1);
            Assert.IsTrue(match.Find());
            lobby.SetFill(true);
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);

            Assert.IsTrue(match.BackBetweenSessions());
            lobbies.RaiseCreated(43);

            Assert.IsTrue(lobby.Filling);
        }

        // R1: between two tries the last session may still be stopping: the lobby is hosted again once it has
        [Test]
        public void BackBetweenTries_WhileTheLastSessionStops_HostsOnceItHasStopped()
        {
            Open(70, 170, 1);
            Open(71, 171, 2);
            match.Find();
            lobbies.AnswerSearch(70, 71);
            lobbies.RaiseEntered(70, true);
            session.TurnAway(JoinRules.FULL);
            session.IsRunning = true; // still stopping
            Assert.IsTrue(match.Switching, "no lobby and no session: between tries");

            Assert.IsTrue(match.BackBetweenSessions());
            match.Tick();
            Assert.AreEqual(1, lobbies.Creates.Count, "not while the session stops");
            Assert.IsTrue(match.Switching, "Dispatch stays up meanwhile");
            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins, "the next lobby isn't tried");

            session.IsRunning = false;
            match.Tick();
            Assert.AreEqual(2, lobbies.Creates.Count, "then it's hosted again");
            lobbies.RaiseCreated(43);
            Assert.IsTrue(lobby.IsHost);
            Assert.IsFalse(match.Switching);
        }

        // R1: B on a quiet search again between sessions is the leave its ticket's prompt says: nothing is hosted again,
        // and false sends the player to the title screen
        [Test]
        public void BackBetweenSessions_QuietSearch_Leaves()
        {
            Open(70, 400, 1);
            lobby.SetFill(true);
            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            Assert.IsTrue(match.Switching);

            Assert.IsFalse(match.BackBetweenSessions(), "the player leaves");
            Assert.IsFalse(match.ResearchingQuietly);
            Assert.IsFalse(match.Switching);
            CollectionAssert.Contains(lobbies.Left, 70UL);
            match.Tick();
            Assert.AreEqual(1, lobbies.Creates.Count, "no lobby hosted again");
        }

        // R1: B again while the lobby is being made (a double tap, another player's controller) does nothing: the player
        // stays in Dispatch, and the lobby is still hosted. Once it hosts, B is B again
        [Test]
        public void BackAgain_WhileTheLobbyIsMade_DoesNothing()
        {
            FindLeavesForSeventy();
            match.BackBetweenSessions();

            Assert.IsTrue(match.BackBetweenSessions(), "the player stays in Dispatch");
            Assert.IsTrue(match.Switching, "still waiting for the lobby");
            match.Tick();
            Assert.AreEqual(2, lobbies.Creates.Count, "asked for once");
            lobbies.RaiseCreated(43);
            Assert.IsTrue(lobby.IsHost, "hosting again");
            Assert.AreEqual(43UL, lobby.Current);
            Assert.IsFalse(match.Switching);
            Assert.IsEmpty(notices);
        }

        // R1: a lobby Steam never makes isn't waited for longer than SEARCH_TIMEOUT: Dispatch stops waiting, the player
        // hears it failed as Online Play's would, and OnlinePlay takes them to the title screen (RehostFailed). A lobby
        // made late is left
        [Test]
        public void HostingAgain_NeverAnswered_GivesUpAfterTheSearchTimeout()
        {
            int failed = 0;
            match.RehostFailed += () => failed++;
            FindLeavesForSeventy();
            match.BackBetweenSessions();

            now += MatchRules.SEARCH_TIMEOUT - 0.1;
            match.Tick();
            Assert.IsTrue(match.Switching, "still waiting just before the timeout");
            Assert.AreEqual(0, failed);

            now += 0.1;
            match.Tick();
            Assert.IsFalse(match.Switching, "no longer waiting");
            Assert.AreEqual(1, failed, "the player leaves for the title screen");
            CollectionAssert.AreEqual(new[] { OnlineLobby.LOBBY_FAILED }, notices);

            lobby.ShowState(GameState.Menu); // the title screen
            lobbies.RaiseCreated(43);
            CollectionAssert.Contains(lobbies.Left, 43UL, "the lobby made late is left");
            Assert.IsFalse(lobby.IsHost);
            match.Tick();
            Assert.AreEqual(2, lobbies.Creates.Count, "and not made again");
            Assert.AreEqual(1, failed);
        }

        // R1: hosting again can fail like any hosting (OnlinePlay says why): Dispatch stops waiting for it
        [Test]
        public void BackBetweenSessions_HostingAgainFails_StopsWaiting()
        {
            FindLeavesForSeventy();
            match.BackBetweenSessions();

            lobbies.RaiseCreated(0); // Steam couldn't make the lobby
            Assert.IsFalse(match.Switching);
            match.Tick();
            Assert.AreEqual(2, lobbies.Creates.Count, "not tried again");
        }

        // R1 with M-4: a friend's invite answered while the lobby is being made still joins the friend
        [Test]
        public void BackBetweenSessions_ThenAnInvite_JoinsTheFriend()
        {
            lobbies.AddLobby(9, LobbyRules.GAME, BUILD, 99);
            FindLeavesForSeventy();
            match.BackBetweenSessions();
            Assert.AreEqual(2, lobbies.Creates.Count, "a lobby is being made");

            lobby.Answer(9, null); // offline for the moment, so not busy
            Assert.IsFalse(match.Switching, "the invite wins");
            Assert.AreEqual(9UL, lobbies.Joins[lobbies.Joins.Count - 1], "the friend's lobby is entered");
            lobbies.RaiseCreated(43);
            CollectionAssert.Contains(lobbies.Left, 43UL, "the lobby made meanwhile is left");
            lobbies.RaiseEntered(9, true);
            Assert.AreEqual(9UL, lobby.Current);
            Assert.IsFalse(lobby.IsHost);
            Assert.AreEqual(99UL, session.JoinedHosts[session.JoinedHosts.Count - 1], "joins the friend");

            match.Tick();
            Assert.AreEqual(2, lobbies.Creates.Count, "nothing hosted again");
            Assert.AreEqual(9UL, lobby.Current);
        }

        // R1: only B hosts again. Leaving the menus between sessions still stops quietly
        [Test]
        public void LeavingTheMenusBetweenSessions_StopsQuietly_NothingHostedAgain()
        {
            FindLeavesForSeventy();

            menus = false;
            match.Tick();

            Assert.IsFalse(match.Switching);
            Assert.AreEqual(0UL, lobby.Current);
            Assert.AreEqual(1, lobbies.Creates.Count, "no lobby hosted again");
            Assert.IsEmpty(notices);
        }

        // ---- Playtest, 2026-12-12 ----

        // A lone open host moves into a lobby with company whatever the Steam IDs: the Steam ID tie-break is only
        // between two lone hosts
        [Test]
        public void Tick_LoneHost_MovesIntoALobbyWithCompany_WhateverTheIds()
        {
            Open(70, 900, 2);   // two seats taken, its owner's ID higher
            lobby.SetFill(true);

            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70);

            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins);
        }

        [Test]
        public void Tick_LoneHost_LobbyWithAMemberStillConnecting_CountsAsCompany()
        {
            Open(70, 900, 3);   // its tag says lone...
            lobbies.Members[70] = new List<ulong> { 900, 901 };   // ...but a second member is in (Steam's list)
            lobby.SetFill(true);

            now += MatchRules.RESEARCH;
            match.Tick();
            lobbies.AnswerSearch(70);

            CollectionAssert.AreEqual(new[] { 70UL }, lobbies.Joins);
        }

        [Test]
        public void Find_AFriendStillConnecting_OpensInsteadOfSearching()
        {
            lobbies.Members[OWN] = new List<ulong> { 500, 600 };

            Assert.IsTrue(match.Find());

            Assert.IsTrue(lobby.Filling);
            Assert.IsEmpty(lobbies.Searches, "no search moves the host away from its friend");
        }

        [Test]
        public void Find_WhileAnInviteIsAnsweredBySwitching_Refused()
        {
            lobbies.AddLobby(7, LobbyRules.GAME, BUILD, 99);
            lobby.Answer(7, null);
            Assert.IsTrue(lobby.AnsweringBySwitch);

            Assert.IsFalse(match.Find());
            Assert.IsEmpty(lobbies.Searches);
        }

        [Test]
        public void Cancel_StopsAnInviteAnsweredBySwitching()
        {
            lobbies.AddLobby(7, LobbyRules.GAME, BUILD, 99);
            lobby.Answer(7, null);

            match.Cancel();

            Assert.IsFalse(lobby.AnsweringBySwitch);
            lobbies.RaiseEntered(7, true);
            Assert.AreEqual(OWN, lobby.Current, "the friend's lobby answering later is left");
            CollectionAssert.Contains(lobbies.Left, 7UL);
        }

        [Test]
        public void FailedLobby_SkippedByTheNextSearch_ForAWhile()
        {
            Open(70, 170, 1);
            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, false);
            match.Tick();
            Assert.AreEqual(1, lobbies.Joins.Count);
            lobby.SetFill(false);

            now += MatchRules.SEARCH_GAP;
            match.Find();
            lobbies.AnswerSearch(70);
            Assert.AreEqual(1, lobbies.Joins.Count, "not tried again lately");
            lobby.SetFill(false);

            now += MatchRules.FORGET_FAILED_ONCE;
            match.Find();
            lobbies.AnswerSearch(70);
            Assert.AreEqual(2, lobbies.Joins.Count, "tried again later");
        }

        [Test]
        public void BannedLobby_SkippedForTheSession()
        {
            Open(70, 170, 1);
            lobbies.Refusals[70] = LobbyRefusal.Banned;
            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, false);
            match.Tick();
            lobby.SetFill(false);

            now += MatchRules.FORGET_FAILED * 3;
            match.Find();
            lobbies.AnswerSearch(70);
            Assert.AreEqual(1, lobbies.Joins.Count, "never again");
        }

        // Another build is blamed only when nothing on this build was found
        [Test]
        public void OtherBuild_NotBlamed_WhenThisBuildsLobbiesFailedForOtherReasons()
        {
            Open(70, 170, 1);
            lobbies.AddLobby(80, LobbyRules.GAME, "9.9", 180);
            lobbies.SetData(80, MatchRules.MM_KEY, MatchRules.MM_ON);
            lobbies.SetData(80, MatchRules.OPEN_KEY, "2");

            match.Find();
            lobbies.AnswerSearch(70, 80);
            lobbies.RaiseEntered(70, false);
            match.Tick();

            CollectionAssert.AreEqual(new[] { MatchRules.NONE_FOUND }, notices);
        }

        [Test]
        public void OtherBuild_Blamed_WhenOnlyAnotherBuildsLobbiesWereFound()
        {
            lobbies.AddLobby(80, LobbyRules.GAME, "9.9", 180);
            lobbies.SetData(80, MatchRules.MM_KEY, MatchRules.MM_ON);
            lobbies.SetData(80, MatchRules.OPEN_KEY, "2");

            match.Find();
            lobbies.AnswerSearch(80);

            CollectionAssert.AreEqual(new[] { MatchRules.OTHER_BUILD }, notices);
        }

        // The join a switch started is never answered: given up after SEARCH_TIMEOUT, and the lobby is hosted again
        [Test]
        public void JoinNeverLetIn_GivenUp_HostsAgain()
        {
            Open(70, 170, 1);
            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            Assert.AreEqual(70UL, lobby.JoiningSwitch);
            match.Tick();

            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();

            CollectionAssert.AreEqual(new[] { (70UL, OnlineLobby.SwitchFailure.JoinFailed) }, failures);
            Assert.AreEqual(0UL, lobby.JoiningSwitch);
            match.Tick();
            Assert.AreEqual(2, lobbies.Creates.Count, "its own lobby is hosted again");
            Assert.IsTrue(match.Switching, "with Dispatch up meanwhile");
        }

        // Hosting again after a failed move fails: the player goes back to the title screen (RehostFailed)
        [Test]
        public void RehostAfterAFailedMove_Fails_RehostFailed()
        {
            Open(70, 170, 1);
            session.JoinWorks = false;
            int failed = 0;
            match.RehostFailed += () => failed++;

            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            match.Tick();
            Assert.AreEqual(2, lobbies.Creates.Count);
            lobbies.RaiseCreated(0);

            Assert.AreEqual(1, failed);
            Assert.IsFalse(match.Switching);
        }

        // The found match's host drops right after letting the player in: the player's lobby is hosted again, open
        [Test]
        public void HostDropsRightAfterTheMove_HostsAgainOpen()
        {
            Open(70, 170, 1);
            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            session.LetIn();
            Assert.IsFalse(match.Searching);

            now += 2;
            session.Stop("host left");
            match.Tick();

            Assert.AreEqual(2, lobbies.Creates.Count);
            lobbies.RaiseCreated(43);
            Assert.IsTrue(lobby.IsHost && lobby.Filling);
        }

        [Test]
        public void HostDropsLongAfterTheMove_NotFindsToMend()
        {
            Open(70, 170, 1);
            match.Find();
            lobbies.AnswerSearch(70);
            lobbies.RaiseEntered(70, true);
            session.LetIn();

            now += MatchRules.SEARCH_TIMEOUT;
            match.Tick();
            session.Stop("host left");
            match.Tick();

            Assert.AreEqual(1, lobbies.Creates.Count);
        }
    }
}
