using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    public class MatchRulesTests
    {
        private static (ulong lobby, ulong owner, string game, string build, string mm, string open) L(
            ulong lobby, string open, string game = "doa", string build = "b", string mm = "1")
        {
            return (lobby, 100 + lobby, game, build, mm, open);
        }

        [Test]
        public void ParseOpenSeats_Valid()
        {
            Assert.AreEqual(0, MatchRules.ParseOpenSeats("0"));
            Assert.AreEqual(4, MatchRules.ParseOpenSeats("4"));
        }

        [Test]
        public void ParseOwner_Valid()
        {
            Assert.AreEqual(76561198000000001UL, MatchRules.ParseOwner("76561198000000001"));
            Assert.AreEqual(ulong.MaxValue, MatchRules.ParseOwner(ulong.MaxValue.ToString()));
        }

        [Test]
        public void ParseOwner_GarbageHugeOrMissing_IsZero()
        {
            foreach (string tag in new string[] { null, "", "0", "-5", "+5", " 5", "5 ", "12ab", "1.5", "１２",
                "18446744073709551616", new string('9', 10000) })
                Assert.AreEqual(0UL, MatchRules.ParseOwner(tag), tag == null ? "null" : tag.Length > 30 ? "long" : tag);
        }

        [Test]
        public void MayYieldTo_UnknownOwner_NeverYields()
        {
            Assert.IsFalse(MatchRules.MayYieldTo(5, 0));
            Assert.IsFalse(MatchRules.MayYieldTo(ulong.MaxValue, 0));
        }

        [Test]
        public void ParseOpenSeats_Invalid()
        {
            foreach (string tag in new string[] { null, "", "-1", "5", "99", "4abc", " 3", new string('9', 10000) })
                Assert.AreEqual(-1, MatchRules.ParseOpenSeats(tag), tag == null ? "null" : tag.Length > 20 ? "long" : tag);
        }

        [Test]
        public void OnOtherBuild_CountsOpenMatchesWithRoom_OnAnotherBuildOnly()
        {
            var found = new List<(ulong, ulong, string, string, string, string)>
            {
                L(10, "2", build: "old"),           // counts
                L(11, "2"),                         // this build: a candidate, not counted
                L(12, "0", build: "old"),           // full
                L(13, "2", build: "old", mm: "0"),  // friends only
                L(14, "2", game: "x", build: "old"),// another game
                L(99, "2", build: "old"),           // this machine's own
            };

            Assert.AreEqual(1, MatchRules.OnOtherBuild(found, "b", 99, 1));
            Assert.AreEqual(0, MatchRules.OnOtherBuild(null, "b", 99, 1));
        }

        [Test]
        public void Candidates_FullestFirst()
        {
            var found = new List<(ulong, ulong, string, string, string, string)> { L(10, "3"), L(11, "1"), L(12, "2") };

            List<MatchRules.Candidate> result = MatchRules.Candidates(found, "b", 99, 1);

            Assert.AreEqual(3, result.Count);
            Assert.AreEqual(1, result[0].OpenSeats);
            Assert.AreEqual(2, result[1].OpenSeats);
            Assert.AreEqual(3, result[2].OpenSeats);
        }

        [Test]
        public void Candidates_TiesBreakByLobbyId()
        {
            var found = new List<(ulong, ulong, string, string, string, string)> { L(30, "2"), L(20, "2") };

            List<MatchRules.Candidate> result = MatchRules.Candidates(found, "b", 99, 1);

            Assert.AreEqual(20UL, result[0].Lobby);
            Assert.AreEqual(30UL, result[1].Lobby);
        }

        [Test]
        public void Candidates_GarbageTags_Skipped()
        {
            var found = new List<(ulong, ulong, string, string, string, string)>
            {
                L(10, "1", game: "other"), L(11, "1", build: "x"), L(12, "1", mm: ""), L(13, "1", mm: "0"),
                L(14, "-1"), L(15, "99"), L(16, "x"), L(0, "1"), L(17, "1"), L(18, null), L(19, "1", game: null),
            };

            List<MatchRules.Candidate> result = null;
            Assert.DoesNotThrow(() => result = MatchRules.Candidates(found, "b", 17, 1));
            Assert.AreEqual(0, result.Count);
        }

        [Test]
        public void Candidates_NotEnoughSeats_Skipped()
        {
            var found = new List<(ulong, ulong, string, string, string, string)> { L(10, "1") };

            Assert.AreEqual(0, MatchRules.Candidates(found, "b", 99, 2).Count);
        }

        [Test]
        public void Candidates_CapsInput()
        {
            var found = new List<(ulong, ulong, string, string, string, string)>();
            for (ulong i = 1; i <= 200; i++)
                found.Add(L(i, "1"));

            Assert.LessOrEqual(MatchRules.Candidates(found, "b", 999, 1).Count, MatchRules.MAX_RESULTS);
        }

        [Test]
        public void MayYieldTo_HigherOnly()
        {
            Assert.IsTrue(MatchRules.MayYieldTo(5, 3));
            Assert.IsFalse(MatchRules.MayYieldTo(3, 5));
            Assert.IsFalse(MatchRules.MayYieldTo(4, 4));
        }

        [Test]
        public void AutoStartRemaining_Nonsense_Clamped()
        {
            double now = 1000;
            Assert.AreEqual(0f, MatchRules.AutoStartRemaining(double.NaN, now));
            Assert.AreEqual(0f, MatchRules.AutoStartRemaining(double.PositiveInfinity, now));
            Assert.AreEqual(0f, MatchRules.AutoStartRemaining(double.NegativeInfinity, now));
            Assert.AreEqual(0f, MatchRules.AutoStartRemaining(0, now));
            Assert.AreEqual(60f, MatchRules.AutoStartRemaining(now + 1e300, now));
            Assert.AreEqual(0f, MatchRules.AutoStartRemaining(now - 10, now));
            Assert.AreEqual(30f, MatchRules.AutoStartRemaining(now + 30, now));
        }

        [Test]
        public void AutoStartAt_AddsTheDelay()
        {
            Assert.AreEqual(160.0, MatchRules.AutoStartAt(100));
        }

        [Test]
        public void AutoStart_TestOverride_ShortensTheDelayAndTheClamp()
        {
            MatchRules.AutoStartSecondsOverride = 2;
            try
            {
                Assert.AreEqual(102.0, MatchRules.AutoStartAt(100));
                Assert.AreEqual(2f, MatchRules.AutoStartRemaining(1000, 100), "clamped to the shorter delay");
            }
            finally
            {
                MatchRules.AutoStartSecondsOverride = 0;
            }
            Assert.AreEqual(160.0, MatchRules.AutoStartAt(100), "0 = AUTO_START");
        }

        [Test]
        public void StatusLine_Copy()
        {
            Assert.AreEqual("LOOKING FOR A MATCH…", MatchRules.StatusLine(true, true, 10, 2, false));
            Assert.AreEqual("FRIENDS ONLY", MatchRules.StatusLine(false, false, 0, 2, false));
        }

        [Test] public void StatusLine_Filling_ShowsSeats() => Assert.AreEqual("LOOKING FOR PLAYERS · 2/4", MatchRules.StatusLine(true, false, 0, 2, false));
        [Test] public void StatusLine_Counting_ShowsStartsIn() => Assert.AreEqual("STARTS IN 45", MatchRules.StatusLine(true, false, 44.2f, 3, false));
        [Test] public void StatusLine_Nudge() => Assert.AreEqual("NOBODY NEW FOR A WHILE · VOTE TO START", MatchRules.StatusLine(true, false, 0, 2, true));

        [Test] public void VotePassed_OneSeat_False() => Assert.IsFalse(MatchRules.VotePassed(1, 1));
        [Test] public void VotePassed_TwoOfTwo_True() => Assert.IsTrue(MatchRules.VotePassed(2, 2));
        [Test] public void VotePassed_OneOfTwo_False() => Assert.IsFalse(MatchRules.VotePassed(1, 2));
        [Test] public void VotePassed_TwoOfThree_True() => Assert.IsTrue(MatchRules.VotePassed(2, 3));
        [Test] public void VotePassed_TwoOfFour_False() => Assert.IsFalse(MatchRules.VotePassed(2, 4));
        [Test] public void QueueCounting_FullLobby_NoVotes_True() => Assert.IsTrue(MatchRules.QueueCounting(4, 0));
        [Test] public void QueueCounting_ThreeSeats_OneVote_False() => Assert.IsFalse(MatchRules.QueueCounting(3, 1));
        [Test] public void ShowNudge_After120s_True() => Assert.IsTrue(MatchRules.ShowNudge(10, 130, false, 2));
        [Test] public void ShowNudge_Before120s_False() => Assert.IsFalse(MatchRules.ShowNudge(10, 129.9, false, 2));
        [Test] public void ShowNudge_WhileCounting_False() => Assert.IsFalse(MatchRules.ShowNudge(10, 500, true, 2));
        [Test] public void ShowNudge_NoArrival_False() => Assert.IsFalse(MatchRules.ShowNudge(double.NaN, 500, false, 2));
        // A vote needs two seats: a lone player is never told to vote (finding #3)
        [Test] public void ShowNudge_OneSeat_False() => Assert.IsFalse(MatchRules.ShowNudge(10, 500, false, 1));
        // Server time 0 is a real time (the host sits down as hosting starts), not "nobody yet"
        [Test] public void ShowNudge_ArrivalAtZero_Counts() => Assert.IsTrue(MatchRules.ShowNudge(0, 500, false, 2));
        [Test] public void ShowNudge_NonsenseArrival_False() => Assert.IsFalse(MatchRules.ShowNudge(double.NegativeInfinity, 500, false, 2));
        [Test] public void VotePrompt_NotVoted() => Assert.AreEqual("VOTE START 1/3", MatchRules.VotePrompt(false, 1, 3));
        [Test] public void VotePrompt_Voted() => Assert.AreEqual("UNVOTE 2/3", MatchRules.VotePrompt(true, 2, 3));
        [Test] public void FindPrompt_Copy()
        {
            Assert.AreEqual("FIND PLAYERS", MatchRules.FindPrompt(false));
            Assert.AreEqual("STOP LOOKING", MatchRules.FindPrompt(true));
        }

        [Test]
        public void SearchAllowed_Gap()
        {
            Assert.IsTrue(MatchRules.SearchAllowed(double.NegativeInfinity, 0));
            Assert.IsFalse(MatchRules.SearchAllowed(10, 14.9));
            Assert.IsTrue(MatchRules.SearchAllowed(10, 15));
        }

        [Test]
        public void NoneFound_Copy()
        {
            Assert.AreEqual("No open matches right now. Your lobby is open to anyone.", MatchRules.NONE_FOUND);
            Assert.AreEqual("No open matches right now.", MatchRules.NONE_FOUND_CLOSED);
        }

        // ---- Open lobbies merging (playtest, 2026-12-12) ----

        [Test]
        public void ShouldMove_TheSmallerSideMoves()
        {
            Assert.IsTrue(MatchRules.ShouldMove(1, 500, 2, 900), "a lone host into a lobby with company, whatever the IDs");
            Assert.IsTrue(MatchRules.ShouldMove(2, 500, 3, 900), "a pair into a lobby of three");
            Assert.IsFalse(MatchRules.ShouldMove(2, 900, 1, 500), "a pair never moves into a lone host's");
        }

        [Test]
        public void ShouldMove_SameSize_OnlyTheHigherSteamIdMoves()
        {
            Assert.IsTrue(MatchRules.ShouldMove(1, 600, 1, 500));
            Assert.IsFalse(MatchRules.ShouldMove(1, 500, 1, 600));
            Assert.IsTrue(MatchRules.ShouldMove(2, 600, 2, 500), "two pairs: the higher host's moves");
            Assert.IsFalse(MatchRules.ShouldMove(2, 500, 2, 600));
            Assert.IsFalse(MatchRules.ShouldMove(1, 600, 1, 0), "an unknown owner is never yielded to");
        }

        [Test]
        public void SeatsTaken_TheTagOrTheMembers_WhicheverIsMore()
        {
            Assert.AreEqual(1, MatchRules.SeatsTaken(3, 1));
            Assert.AreEqual(2, MatchRules.SeatsTaken(2, 0), "members unknown: the tag");
            Assert.AreEqual(2, MatchRules.SeatsTaken(3, 2), "a member still connecting counts");
        }

        [Test]
        public void FreeSeatsNow_TheTag_LessMembersNotShownYet()
        {
            Assert.AreEqual(3, MatchRules.FreeSeatsNow("3", 2), "the host and this machine, looking");
            Assert.AreEqual(2, MatchRules.FreeSeatsNow("3", 3), "someone else still connecting");
            Assert.AreEqual(1, MatchRules.FreeSeatsNow("1", 2));
            Assert.AreEqual(0, MatchRules.FreeSeatsNow("2", 9), "never below none");
            Assert.AreEqual(2, MatchRules.FreeSeatsNow("2", 0), "members unknown: the tag");
            Assert.AreEqual(-1, MatchRules.FreeSeatsNow("", 2));
            Assert.AreEqual(-1, MatchRules.FreeSeatsNow("x", 2));
        }

        [Test]
        public void PartyMaySearch_SmallParties_AllConnected()
        {
            Assert.IsTrue(MatchRules.PartyMaySearch(2, 2, 2));
            Assert.IsTrue(MatchRules.PartyMaySearch(2, 0, 2), "members unknown");
            Assert.IsFalse(MatchRules.PartyMaySearch(3, 3, 3), "three can't be the smaller side of four seats");
            Assert.IsFalse(MatchRules.PartyMaySearch(2, 3, 2), "a friend still connecting");
            Assert.IsFalse(MatchRules.PartyMaySearch(0, 1, 1));
        }

        [Test]
        public void ParseMove_PlainDigitsOnly()
        {
            Assert.AreEqual(1234UL, MatchRules.ParseMove("1234"));
            Assert.AreEqual(0UL, MatchRules.ParseMove(""));
            Assert.AreEqual(0UL, MatchRules.ParseMove("12a"));
            Assert.AreEqual(0UL, MatchRules.ParseMove("-5"));
            Assert.AreEqual(0UL, MatchRules.ParseMove(new string('9', 30)));
        }

        [Test]
        public void StillAvoided_ShortAfterOneFailure_LongerAfterMore()
        {
            Assert.IsTrue(MatchRules.StillAvoided(100, 1, 100 + MatchRules.FORGET_FAILED_ONCE - 1));
            Assert.IsFalse(MatchRules.StillAvoided(100, 1, 100 + MatchRules.FORGET_FAILED_ONCE));
            Assert.IsTrue(MatchRules.StillAvoided(100, 2, 100 + MatchRules.FORGET_FAILED - 1));
            Assert.IsFalse(MatchRules.StillAvoided(100, 2, 100 + MatchRules.FORGET_FAILED));
            Assert.IsFalse(MatchRules.StillAvoided(double.NaN, 1, 100));
            Assert.IsFalse(MatchRules.StillAvoided(100, 0, 100));
        }
    }
}
