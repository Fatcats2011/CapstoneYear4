using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The 2026-12-12 playtest's mode items: High Gravity and Bounce (MatchPhysics, WallBounce), the map's bounds
    /// (OutOfBoundsRules), the crown dropping when its holder falls off (ModeMatch.DropCrown) and Kings Crown's overtime
    /// (TimedModeRules, ModeMatch, ModeSnapshot)
    /// </summary>
    public class PlaytestModesRound2Tests
    {
        [TearDown]
        public void TearDown()
        {
            MatchPhysics.Reset();
            ModeMatch.End();
        }

        // High gravity and Bounce

        [Test]
        public void MatchPhysics_HighGravity_IsOnePointSixTimes()
        {
            MatchPhysics.Apply(new HouseRules(MatchLength.Normal, true, true, true, GameMode.Standard, 3, 100, false, 3, highGravity: true));

            Assert.AreEqual(-13f * 1.6f, Physics.gravity.y, 0.001f);
        }

        [Test]
        public void MatchPhysics_Bounce_FollowsTheRules_AndResets()
        {
            MatchPhysics.Apply(new HouseRules(MatchLength.Normal, true, true, bounce: BounceLevel.High));
            Assert.AreEqual(BounceLevel.High, MatchPhysics.Bounce);

            MatchPhysics.Reset();
            Assert.AreEqual(BounceLevel.Normal, MatchPhysics.Bounce);
            Assert.AreEqual(-13f, Physics.gravity.y, 0.001f);
        }

        [Test]
        public void WallBounce_Normal_IsTodaysBounce_Exactly()
        {
            Assert.AreEqual(0.3f, WallBounce.Bounciness(BounceLevel.Normal));
            Assert.AreEqual(0f, WallBounce.Extra(BounceLevel.Normal, 20f, 0f));
        }

        [Test]
        public void WallBounce_HighAddsToAWallHit_LowTakesFromIt()
        {
            // At 20 m/s into a wall the material already sends the ball back at 0.3 * 20 = 6: High makes it 0.75 * 20, Low 0.05 * 20
            Assert.AreEqual(9f, WallBounce.Extra(BounceLevel.High, 20f, 0f), 0.001f);
            Assert.AreEqual(-5f, WallBounce.Extra(BounceLevel.Low, 20f, 0f), 0.001f);
            Assert.AreEqual(1f, 0.3f * 20f + WallBounce.Extra(BounceLevel.Low, 20f, 0f), 0.001f, "still not pulled into the wall");
        }

        [Test]
        public void WallBounce_LeavesGroundCeilingsAndBrushesAlone()
        {
            Assert.AreEqual(0f, WallBounce.Extra(BounceLevel.High, 20f, 1f), "a landing on the road");
            Assert.AreEqual(0f, WallBounce.Extra(BounceLevel.High, 20f, -0.9f), "a ceiling");
            Assert.AreEqual(0f, WallBounce.Extra(BounceLevel.High, 1f, 0f), "a brush");
            Assert.AreNotEqual(0f, WallBounce.Extra(BounceLevel.High, 20f, 0.4f), "a steep slope is still a wall");
        }

        // Off the map

        [Test]
        public void OutOfBounds_InsideTheHullAndItsMargins_IsOnTheMap()
        {
            Bounds hull = OutOfBoundsRules.Hull(new[] { new Vector3(0, 0, 0), new Vector3(100, 10, 200) });

            Assert.IsFalse(OutOfBoundsRules.Outside(hull, new Vector3(50, 5, 100)));
            Assert.IsFalse(OutOfBoundsRules.Outside(hull, new Vector3(-OutOfBoundsRules.SIDE_MARGIN + 1f, 5, 100)));
            Assert.IsFalse(OutOfBoundsRules.Outside(hull, new Vector3(50, 500, 100)), "no limit above: a high jump comes back down");
            Assert.IsFalse(OutOfBoundsRules.Outside(hull, new Vector3(50, -OutOfBoundsRules.BELOW_MARGIN + 1f, 100)));
        }

        [Test]
        public void OutOfBounds_FlungOff_IsOutside()
        {
            Bounds hull = OutOfBoundsRules.Hull(new[] { new Vector3(0, 0, 0), new Vector3(100, 10, 200) });

            Assert.IsTrue(OutOfBoundsRules.Outside(hull, new Vector3(100 + OutOfBoundsRules.SIDE_MARGIN + 1f, 5, 100)));
            Assert.IsTrue(OutOfBoundsRules.Outside(hull, new Vector3(50, 5, -OutOfBoundsRules.SIDE_MARGIN - 1f)));
            Assert.IsTrue(OutOfBoundsRules.Outside(hull, new Vector3(50, -OutOfBoundsRules.BELOW_MARGIN - 1f, 100)));
            Assert.IsTrue(OutOfBoundsRules.Outside(hull, new Vector3(float.NaN, 5, 100)));
        }

        [Test]
        public void OutOfBounds_IsWatchedOnlyWhilePlayersDrive()
        {
            Assert.IsFalse(OutOfBoundsRules.Watched(GameState.MainLoop, 50f, 0f), "the opening cutscene: still being placed");
            Assert.IsFalse(OutOfBoundsRules.Watched(GameState.Tutorial, 10f, 12f), "during the 3, 2, 1");
            Assert.IsTrue(OutOfBoundsRules.Watched(GameState.Tutorial, 12f, 12f));
            Assert.IsTrue(OutOfBoundsRules.Watched(GameState.Begin, 50f, 12f));
            Assert.IsTrue(OutOfBoundsRules.Watched(GameState.FinalPackage, 50f, 12f));
        }

        // The crown drops when its holder falls off

        static ModeMatch KingsCrown(float now = 0f)
        {
            return ModeMatch.Begin(GameMode.KingsCrown, 0b0011, new Vector3(0, 0, 0), now);
        }

        static Vector3? Ball(int seat) => seat == 0 ? new Vector3(100, 0, 0) : new Vector3(500, 0, 0);

        [Test]
        public void DropCrown_TheHolderFalls_ItLiesAtTheSpot_AndSomeoneElseCanTakeIt()
        {
            ModeMatch match = KingsCrown();
            match.Strike(0, 1, 0f); // nobody holds it yet: nothing
            match.Tick(1f, 0.016f, seat => seat == 0 ? new Vector3(0, 0, 0) : new Vector3(900, 0, 0), (s, p) => { });
            Assert.AreEqual(0, match.CrownSeat);

            Assert.IsTrue(match.DropCrown(0, new Vector3(100, 1, 0), 5f));

            Assert.AreEqual(ModeMatch.NONE, match.CrownSeat);
            Assert.AreEqual(new Vector3(100, 1, 0), match.CrownSpot);
            match.Tick(6f, 0.016f, seat => seat == 0 ? new Vector3(100, 0, 0) : new Vector3(103, 0, 0), (s, p) => { });
            Assert.AreEqual(1, match.CrownSeat, "the other player takes it; the faller is refused");
        }

        [Test]
        public void DropCrown_TheFaller_CantTakeItBackWhileRespawning_ButCanAfter()
        {
            ModeMatch match = KingsCrown();
            match.Tick(1f, 0.016f, seat => seat == 0 ? new Vector3(0, 0, 0) : new Vector3(900, 0, 0), (s, p) => { });
            match.DropCrown(0, new Vector3(100, 1, 0), 5f);

            match.Tick(6f, 0.016f, seat => seat == 0 ? new Vector3(100, 0, 0) : new Vector3(900, 0, 0), (s, p) => { });
            Assert.AreEqual(ModeMatch.NONE, match.CrownSeat, "still lying there");

            match.Tick(5f + TimedModeRules.CROWN_DROP_REFUSE + 1f, 0.016f, seat => seat == 0 ? new Vector3(100, 0, 0) : new Vector3(900, 0, 0), (s, p) => { });
            Assert.AreEqual(0, match.CrownSeat);
        }

        [Test]
        public void DropCrown_SomeoneElseFalling_Changes_Nothing()
        {
            ModeMatch match = KingsCrown();
            match.Tick(1f, 0.016f, seat => seat == 0 ? new Vector3(0, 0, 0) : new Vector3(900, 0, 0), (s, p) => { });

            Assert.IsFalse(match.DropCrown(1, new Vector3(5, 0, 5), 2f));
            Assert.AreEqual(0, match.CrownSeat);
            Assert.AreEqual(Vector3.zero, match.CrownSpot);
        }

        [Test]
        public void DropCrown_OtherModes_Ignore()
        {
            ModeMatch match = ModeMatch.Begin(GameMode.Infection, 0b0011, Vector3.zero, 0f);
            Assert.IsFalse(match.DropCrown(0, Vector3.one, 1f));
        }

        // Overtime

        [Test]
        public void Overtime_StartsOnlyWithAHolderWhoIsntLeading_InKingsCrown()
        {
            Assert.IsTrue(TimedModeRules.OvertimeStarts(GameMode.KingsCrown, 1, false));
            Assert.IsFalse(TimedModeRules.OvertimeStarts(GameMode.KingsCrown, 1, true), "the leader holds it: it ends as usual");
            Assert.IsFalse(TimedModeRules.OvertimeStarts(GameMode.KingsCrown, ModeMatch.NONE, false), "nobody holds it");
            Assert.IsFalse(TimedModeRules.OvertimeStarts(GameMode.Infection, 1, false));
            Assert.IsFalse(TimedModeRules.OvertimeStarts(GameMode.Standard, 1, false));
        }

        [Test]
        public void Overtime_Ends_WhenTheHolderLosesTheCrown_LeadsOrThirtySecondsPass()
        {
            Assert.IsFalse(TimedModeRules.OvertimeEnds(1, 1, false, 5f), "still held, still behind");
            Assert.IsTrue(TimedModeRules.OvertimeEnds(0, 1, false, 5f), "the leader took it");
            Assert.IsTrue(TimedModeRules.OvertimeEnds(2, 1, false, 5f), "anyone took it");
            Assert.IsTrue(TimedModeRules.OvertimeEnds(ModeMatch.NONE, 1, false, 5f), "it dropped");
            Assert.IsTrue(TimedModeRules.OvertimeEnds(1, 1, true, 5f), "the holder caught up");
            Assert.IsFalse(TimedModeRules.OvertimeEnds(1, 1, false, TimedModeRules.OVERTIME_LIMIT - 0.1f));
            Assert.IsTrue(TimedModeRules.OvertimeEnds(1, 1, false, TimedModeRules.OVERTIME_LIMIT), "the hard cap");
            Assert.AreEqual(30f, TimedModeRules.OVERTIME_LIMIT);
        }

        [Test]
        public void HolderLeads_TiesCountAsLeading()
        {
            Assert.IsTrue(TimedModeRules.HolderLeads(100, new List<int> { 100, 50 }));
            Assert.IsTrue(TimedModeRules.HolderLeads(100, new List<int>()));
            Assert.IsFalse(TimedModeRules.HolderLeads(100, new List<int> { 101 }));
        }

        [Test]
        public void ModeMatch_Overtime_BeginsFromTheHolder_AndEnds()
        {
            ModeMatch match = KingsCrown();
            match.Tick(1f, 0.016f, seat => seat == 0 ? Vector3.zero : new Vector3(900, 0, 0), (s, p) => { });
            int changes = 0;
            System.Action count = () => changes++;
            ModeMatch.Changed += count;
            try
            {
                match.BeginOvertime(40f);
                Assert.IsTrue(match.Overtime);
                Assert.IsTrue(match.OvertimeSpent);
                Assert.AreEqual(0, match.OvertimeHolder);
                Assert.AreEqual(40f, match.OvertimeStart);

                match.EndOvertime();
                Assert.IsFalse(match.Overtime);
                Assert.IsTrue(match.OvertimeSpent, "it never starts twice");
                Assert.AreEqual(2, changes, "every machine hears both");
            }
            finally
            {
                ModeMatch.Changed -= count;
            }
        }

        [Test]
        public void Snapshot_CarriesOvertime_ToTheClients()
        {
            ModeMatch match = KingsCrown();
            match.Tick(1f, 0.016f, seat => seat == 0 ? Vector3.zero : new Vector3(900, 0, 0), (s, p) => { });
            match.BeginOvertime(40f);

            ModeSnapshot sent = match.Snapshot(40f);
            ModeSnapshot got = ModeSnapshot.Unpack(sent.PackSeats(), sent.CrownSpot, sent.FuseLeft, sent.FuseLength);

            Assert.IsTrue(got.Overtime);
            Assert.AreEqual(0, got.CrownSeat);
            Assert.AreEqual(GameMode.KingsCrown, got.Mode);

            ModeMatch.Show(got, 41f);
            Assert.IsTrue(ModeMatch.Current.Overtime);

            match.EndOvertime();
            sent = match.Snapshot(50f);
            Assert.IsFalse(ModeSnapshot.Unpack(sent.PackSeats(), sent.CrownSpot, sent.FuseLeft, sent.FuseLength).Overtime);
        }

        [Test]
        public void Snapshot_WithoutOvertime_PacksAsBefore()
        {
            ModeSnapshot plain = new ModeSnapshot(GameMode.KingsCrown, 0b0111, 1, ModeMatch.NONE, ModeMatch.NONE, 0, 0, Vector3.zero, 0f, 0f);
            Assert.IsFalse(plain.Overtime);
            Assert.AreEqual(0, plain.PackSeats() >> 24);
        }
    }
}
