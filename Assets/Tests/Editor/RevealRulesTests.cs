using System.Linq;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>How the results reveal is timed and laid out (RevealRules): spots, stand-off, close finish, beats</summary>
    public class RevealRulesTests
    {
        static RevealBeat Beat(RevealPlan plan, RevealBeatKind kind, int nth = 0)
        {
            foreach (RevealBeat b in plan.Beats)
                if (b.Kind == kind && nth-- == 0) return b;
            Assert.Fail("no " + kind + " beat");
            return default;
        }

        static int Count(RevealPlan plan, RevealBeatKind kind)
        {
            int n = 0;
            foreach (RevealBeat b in plan.Beats) if (b.Kind == kind) n++;
            return n;
        }

        static void AssertSpot(RevealSpot[] spots, int i, int step, int slot)
        {
            Assert.AreEqual(step, spots[i].Step, "step of " + i);
            Assert.AreEqual(slot, spots[i].Slot, "slot of " + i);
        }

        [Test]
        public void Plan_FourPlayers_MatchesTheSpecTable()
        {
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, new[] { 975, 420, 135, 60 }, new[] { 1, 2, 3, 4 });
            Assert.AreEqual(0f, Beat(plan, RevealBeatKind.Open).At, 0.001f);
            Assert.AreEqual(1.5f, Beat(plan, RevealBeatKind.Settle).At, 0.001f);
            Assert.AreEqual(2.0f, Beat(plan, RevealBeatKind.Reveal, 0).At, 0.001f);
            CollectionAssert.AreEqual(new[] { 3 }, Beat(plan, RevealBeatKind.Reveal, 0).Who);
            Assert.AreEqual(3.5f, Beat(plan, RevealBeatKind.Reveal, 1).At, 0.001f);
            CollectionAssert.AreEqual(new[] { 2 }, Beat(plan, RevealBeatKind.Reveal, 1).Who);
            Assert.AreEqual(5.0f, Beat(plan, RevealBeatKind.StandOff).At, 0.001f);
            CollectionAssert.AreEqual(new[] { 0, 1 }, Beat(plan, RevealBeatKind.StandOff).Who);
            Assert.AreEqual(6.5f, Beat(plan, RevealBeatKind.Winner).At, 0.001f);
            Assert.AreEqual(8.0f, plan.Length, 0.001f);
            Assert.AreEqual(8.0f, Beat(plan, RevealBeatKind.Hold).At, 0.001f);
            Assert.IsFalse(plan.Close);
        }

        [Test]
        public void Plan_Close_AddsFourSeconds()
        {
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, new[] { 1000, 950, 300, 100 }, new[] { 1, 2, 3, 4 });
            Assert.IsTrue(plan.Close);
            Assert.AreEqual(10.5f, Beat(plan, RevealBeatKind.Winner).At, 0.001f);
            Assert.AreEqual(12.0f, plan.Length, 0.001f);
        }

        [Test]
        public void Close_AtTheThreshold()
        {
            Assert.IsTrue(RevealRules.Close(GameMode.Standard, new[] { 1000, 900 }, new[] { 1, 2 }));
            Assert.IsFalse(RevealRules.Close(GameMode.Standard, new[] { 1000, 899 }, new[] { 1, 2 }));
        }

        [Test]
        public void Close_AllZero_IsNotClose()
        {
            int[] scores = { 0, 0, 0, 0 };
            int[] places = { 1, 1, 1, 1 };
            Assert.IsFalse(RevealRules.Close(GameMode.Standard, scores, places));
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, scores, places);
            Assert.IsFalse(plan.Close);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, plan.StandOff);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, plan.Winners);
        }

        [Test]
        public void Close_NeverInHotPotatoOrInfection()
        {
            int[] scores = { 500, 500, 100, 0 };
            int[] places = { 1, 1, 3, 4 };
            Assert.IsFalse(RevealRules.Close(GameMode.HotPotato, scores, places));
            Assert.IsFalse(RevealRules.Close(GameMode.Infection, scores, places));
            Assert.IsTrue(RevealRules.Close(GameMode.Standard, scores, places));
        }

        [Test]
        public void ClosePossible_OnlyInTheMoneyAndTimeModes()
        {
            Assert.IsTrue(RevealRules.ClosePossible(GameMode.Standard));
            Assert.IsTrue(RevealRules.ClosePossible(GameMode.GoldRush));
            Assert.IsTrue(RevealRules.ClosePossible(GameMode.KingsCrown));
            Assert.IsFalse(RevealRules.ClosePossible(GameMode.Infection));
            Assert.IsFalse(RevealRules.ClosePossible(GameMode.HotPotato));
        }

        [Test]
        public void StandOff_LoneWinnerTwoSeconds_IsThree()
        {
            int[] places = { 1, 2, 2, 4 };
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, RevealRules.StandOff(places));
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, new[] { 900, 400, 400, 50 }, places);
            Assert.AreEqual(1, Count(plan, RevealBeatKind.Reveal));
            CollectionAssert.AreEqual(new[] { 3 }, Beat(plan, RevealBeatKind.Reveal).Who);
        }

        [Test]
        public void Spots_TieForFirst_ShareTheTop()
        {
            RevealSpot[] s = RevealRules.Spots(new[] { 1, 1, 3, 4 });
            AssertSpot(s, 0, 0, 1);
            AssertSpot(s, 1, 0, 2);
            AssertSpot(s, 2, 2, 0);
            AssertSpot(s, 3, 3, 0);
        }

        [Test]
        public void Spots_ThreeTiedFirst()
        {
            RevealSpot[] s = RevealRules.Spots(new[] { 1, 1, 1, 4 });
            AssertSpot(s, 0, 0, 1);
            AssertSpot(s, 1, 0, 2);
            AssertSpot(s, 2, 1, 0);
            AssertSpot(s, 3, 3, 0);
        }

        [Test]
        public void Spots_FourTiedFirst()
        {
            RevealSpot[] s = RevealRules.Spots(new[] { 1, 1, 1, 1 });
            AssertSpot(s, 0, 0, 1);
            AssertSpot(s, 1, 0, 2);
            AssertSpot(s, 2, 1, 0);
            AssertSpot(s, 3, 2, 0);
        }

        [Test]
        public void Close_ShortPlaces_IsFalse()
        {
            Assert.IsFalse(RevealRules.Close(GameMode.Standard, new[] { 100, 90 }, new[] { 1 }));
        }

        [Test]
        public void Spots_NoTie_OneStepEach()
        {
            RevealSpot[] s = RevealRules.Spots(new[] { 1, 2, 3, 4 });
            for (int i = 0; i < 4; i++) AssertSpot(s, i, i, 0);
        }

        [Test]
        public void Reveal_TieLowerDown_IsOneBeat()
        {
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, new[] { 900, 500, 100, 100 }, new[] { 1, 2, 3, 3 });
            Assert.AreEqual(1, Count(plan, RevealBeatKind.Reveal));
            CollectionAssert.AreEqual(new[] { 2, 3 }, Beat(plan, RevealBeatKind.Reveal).Who);
        }

        [Test]
        public void Plan_TwoPlayers_StraightToTheStandOff()
        {
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, new[] { 800, 200 }, new[] { 1, 2 });
            Assert.AreEqual(0, Count(plan, RevealBeatKind.Reveal));
            Assert.AreEqual(2.0f, Beat(plan, RevealBeatKind.StandOff).At, 0.001f);
            CollectionAssert.AreEqual(new[] { 0, 1 }, Beat(plan, RevealBeatKind.StandOff).Who);
            Assert.AreEqual(3.5f, Beat(plan, RevealBeatKind.Winner).At, 0.001f);
            Assert.AreEqual(5.0f, plan.Length, 0.001f);
        }

        [Test]
        public void Plan_ThreePlayers()
        {
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, new[] { 800, 400, 100 }, new[] { 1, 2, 3 });
            Assert.AreEqual(1, Count(plan, RevealBeatKind.Reveal));
            CollectionAssert.AreEqual(new[] { 2 }, Beat(plan, RevealBeatKind.Reveal).Who);
            Assert.AreEqual(3.5f, Beat(plan, RevealBeatKind.StandOff).At, 0.001f);
            Assert.AreEqual(5.0f, Beat(plan, RevealBeatKind.Winner).At, 0.001f);
            Assert.AreEqual(6.5f, plan.Length, 0.001f);
        }

        [Test]
        public void Plan_OnePlayer_NoStandOff()
        {
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, new[] { 300 }, new[] { 1 });
            Assert.AreEqual(4, plan.Beats.Length);
            Assert.AreEqual(RevealBeatKind.Open, plan.Beats[0].Kind);
            Assert.AreEqual(RevealBeatKind.Settle, plan.Beats[1].Kind);
            Assert.AreEqual(RevealBeatKind.Winner, plan.Beats[2].Kind);
            Assert.AreEqual(RevealBeatKind.Hold, plan.Beats[3].Kind);
            CollectionAssert.AreEqual(new[] { 0 }, plan.Beats[2].Who);
            CollectionAssert.AreEqual(new[] { 0 }, plan.Winners);
            Assert.AreEqual(0, plan.StandOff.Length);
            Assert.IsFalse(plan.Close);
            Assert.AreEqual(0f, plan.Beats[3].Length, 0.001f);
        }

        // Each spot's place along the podium from the audience's left (steps second, first, third, fourth; on a shared
        // step its left half, then its right)
        static float Along(RevealSpot spot)
        {
            int column = System.Array.IndexOf(new[] { 1, 0, 2, 3 }, spot.Step);
            return column + (spot.Slot == 1 ? -0.25f : spot.Slot == 2 ? 0.25f : 0f);
        }

        static readonly object[] SHAPES =
        {
            new object[] { new[] { 1, 2 }, new[] { 1, 0 } },
            new object[] { new[] { 1, 2 }, new[] { 0, 1 } },
            new object[] { new[] { 1, 2, 3 }, new[] { 2, 0, 1 } },
            new object[] { new[] { 1, 2, 3, 4 }, new[] { 2, 0, 1, 3 } },
            new object[] { new[] { 1, 2, 3, 4 }, new[] { 0, 3, 2, 1 } },
            new object[] { new[] { 1, 2, 2, 4 }, new[] { 3, 1, 0, 2 } }, // a lone winner, two tied second
            new object[] { new[] { 1, 2, 2, 2 }, new[] { 1, 3, 0, 2 } },
            new object[] { new[] { 1, 1 }, new[] { 1, 0 } },             // ties for first: two share the top step
            new object[] { new[] { 1, 1, 3 }, new[] { 2, 1, 0 } },
            new object[] { new[] { 1, 1, 1 }, new[] { 0, 2, 1 } },
            new object[] { new[] { 1, 1, 3, 4 }, new[] { 1, 3, 2, 0 } },
            new object[] { new[] { 1, 1, 1, 4 }, new[] { 2, 0, 3, 1 } },
            new object[] { new[] { 1, 1, 1, 1 }, new[] { 3, 1, 0, 2 } },
        };

        [TestCaseSource(nameof(SHAPES))]
        public void Front_TheFinalistsTakeTheirOwnSteps_LeftToRightInTheRowsOrder(int[] places, int[] row)
        {
            RevealSpot[] spots = RevealRules.Spots(places);
            int[] standOff = RevealRules.StandOff(places);
            RevealSpot[] front = RevealRules.Front(places, row);

            Assert.AreEqual(places.Length, front.Length);
            CollectionAssert.AreEquivalent(standOff.Select(i => spots[i]).ToArray(), standOff.Select(i => front[i]).ToArray(), "the finalists' own spots, handed round");
            int[] leftToRight = standOff.OrderBy(i => row[i]).ToArray();
            for (int k = 1; k < leftToRight.Length; k++)
                Assert.Less(Along(front[leftToRight[k - 1]]), Along(front[leftToRight[k]]), "further left in the row, further left on the podium");
            for (int i = 0; i < places.Length; i++)
                if (!standOff.Contains(i))
                    Assert.AreEqual(spots[i], front[i], "player " + i + " isn't in the stand-off: its own spot");
        }

        [TestCaseSource(nameof(SHAPES))]
        public void Front_WhicheverFinalistWins_TheSameRowSpotsStepForwardToTheSameSteps(int[] places, int[] row)
        {
            int[] standOff = RevealRules.StandOff(places);
            RevealSpot[] front = RevealRules.Front(places, row);
            foreach (int a in standOff)
                foreach (int b in standOff)
                {
                    if (a == b)
                        continue;
                    // The ghost waiting where a waited now finishes as b, and the other way round
                    int[] swapped = (int[])row.Clone();
                    swapped[a] = row[b];
                    swapped[b] = row[a];
                    RevealSpot[] after = RevealRules.Front(places, swapped);
                    foreach (int i in standOff)
                    {
                        int there = System.Array.IndexOf(swapped, row[i]); // whoever now waits where i waited
                        Assert.AreEqual(front[i], after[there], "row spot " + row[i] + " steps forward to the same place whether " + a + " or " + b + " wins");
                    }
                }
        }

        [Test]
        public void Front_TwoFinalists_TheLeftOneInTheRowTakesTheSecondStep()
        {
            // The second step stands left of the first: whoever waits further left goes there, winner or not
            RevealSpot[] winnerLeft = RevealRules.Front(new[] { 1, 2, 3, 4 }, new[] { 0, 2, 1, 3 });
            Assert.AreEqual(1, winnerLeft[0].Step, "the winner waited further left: before the second step for now");
            Assert.AreEqual(0, winnerLeft[1].Step);
            RevealSpot[] winnerRight = RevealRules.Front(new[] { 1, 2, 3, 4 }, new[] { 2, 0, 1, 3 });
            Assert.AreEqual(0, winnerRight[0].Step);
            Assert.AreEqual(1, winnerRight[1].Step);
        }

        [Test]
        public void Plan_HasEachPlayersFrontSpot_FromItsRow()
        {
            int[] scores = { 500, 480, 100, 50 }, places = { 1, 2, 3, 4 };
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, scores, places);
            CollectionAssert.AreEqual(RevealRules.Front(places, plan.Row), plan.Front);
        }

        [Test]
        public void Plan_Length_WithinLimits()
        {
            int[][] placeSets =
            {
                new[] { 1 },
                new[] { 1, 1 }, new[] { 1, 2 },
                new[] { 1, 1, 1 }, new[] { 1, 1, 3 }, new[] { 1, 2, 2 }, new[] { 1, 2, 3 },
                new[] { 1, 1, 1, 1 }, new[] { 1, 1, 1, 4 }, new[] { 1, 1, 3, 3 }, new[] { 1, 1, 3, 4 },
                new[] { 1, 2, 2, 2 }, new[] { 1, 2, 2, 4 }, new[] { 1, 2, 3, 3 }, new[] { 1, 2, 3, 4 },
            };
            foreach (int[] places in placeSets)
            {
                int[] scores = new int[places.Length];
                for (int i = 0; i < scores.Length; i++) scores[i] = 1000 - places[i] * 10;
                RevealPlan plan = RevealRules.Plan(GameMode.Standard, scores, places);
                Assert.LessOrEqual(plan.Length, plan.Close ? 12.0f : 8.0f, string.Join(",", places));
                Assert.AreEqual(plan.Length, Beat(plan, RevealBeatKind.Hold).At, 0.001f);
            }
        }
    }
}
