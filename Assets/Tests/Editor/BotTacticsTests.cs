using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// What a CPU driver goes for (BotTactics): free orders and steals scored by its personality and the scoreboard; a bot
    /// carrying something detours only for something close; and the courier's dodge, the boost-to-hit
    /// </summary>
    public class BotTacticsTests
    {
        static BotSituation Level(BotKind kind, int held = 0, bool stealsOn = true)
        {
            return new BotSituation { Profile = BotPersonality.For(kind), MyScore = 100, LeaderScore = 100, Held = held, StealsOn = stealsOn };
        }

        static BotSituation Desperate(BotKind kind)
        {
            return new BotSituation { Profile = BotPersonality.For(kind), MyScore = 0, LeaderScore = 200, StealsOn = true };
        }

        static BotOption Order(int worth, float distance, bool golden = false)
        {
            return new BotOption { Kind = BotOptionKind.Order, Worth = worth, Distance = distance, Golden = golden };
        }

        static BotOption Steal(int worth, float distance, bool leads = false, bool boosting = false)
        {
            return new BotOption { Kind = BotOptionKind.Steal, Worth = worth, Distance = distance, VictimLeads = leads, VictimBoosting = boosting };
        }

        [Test]
        public void ABot_WaitsForThePlayers321()
        {
            // The golden round's start: the players drive once the 3, 2, 1 ends, and so do the bots (playtest, 2026-10-31)
            Assert.IsFalse(BotDriver.InRound(GameState.FinalPackage, 10f, 12f), "during the 3, 2, 1");
            Assert.IsTrue(BotDriver.InRound(GameState.FinalPackage, 12f, 12f), "once it ends");
            Assert.IsTrue(BotDriver.InRound(GameState.Begin, 50f, 12f));
            Assert.IsFalse(BotDriver.InRound(GameState.GoldenCutscene, 50f, 12f), "never in a cutscene");
        }

        [Test]
        public void ABot_LapsTheCity_WhileThePlayersDoTheTutorial()
        {
            Assert.IsFalse(BotDriver.WarmingUp(GameState.Tutorial, 10f, 12f), "during the 3, 2, 1");
            Assert.IsTrue(BotDriver.WarmingUp(GameState.Tutorial, 12f, 12f), "they stood still (playtest, 2026-12-16)");
            Assert.IsFalse(BotDriver.WarmingUp(GameState.Begin, 50f, 12f), "then it's the round");
            Assert.IsFalse(BotDriver.InRound(GameState.Tutorial, 50f, 12f), "a warm-up is no round");
        }

        [Test]
        public void Desperation_ZeroWhenLeadingOrLevel_OneAtFullGap()
        {
            Assert.AreEqual(0f, BotTactics.Desperation(100, 100));
            Assert.AreEqual(0f, BotTactics.Desperation(150, 100));
            Assert.AreEqual(1f, BotTactics.Desperation(0, 200));
            Assert.AreEqual(1f, BotTactics.Desperation(0, 400));
            Assert.AreEqual(0.5f, BotTactics.Desperation(0, 100), 1e-4f);
        }

        [Test]
        public void Leads_TieCountsAsLeading()
        {
            Assert.IsTrue(BotTactics.Leads(100, 100));
            Assert.IsTrue(BotTactics.Leads(120, 100));
            Assert.IsFalse(BotTactics.Leads(99, 100));
        }

        [Test]
        public void Thief_PrefersAStealOverAnEqualOrder()
        {
            List<BotOption> options = new List<BotOption> { Order(65, 30f), Steal(65, 30f) };

            Assert.AreEqual(1, BotTactics.Choose(Level(BotKind.Thief), options, -1));
        }

        [Test]
        public void Courier_NeverSteals()
        {
            Assert.AreEqual(float.NegativeInfinity, BotTactics.Score(Desperate(BotKind.Courier), Steal(500, 5f)));
        }

        [Test]
        public void Hunter_StealsBigPackagesOnlyWhenBehind()
        {
            Assert.AreEqual(float.NegativeInfinity, BotTactics.Score(Level(BotKind.Hunter), Steal(80, 20f)), "level: no appetite");
            Assert.Greater(BotTactics.Score(Desperate(BotKind.Hunter), Steal(80, 20f)), float.NegativeInfinity, "behind: a big one");
            Assert.AreEqual(float.NegativeInfinity, BotTactics.Score(Desperate(BotKind.Hunter), Steal(65, 20f)), "never a small one");
        }

        [Test]
        public void Hunter_StealsAGoldenOrderWhenBehind()
        {
            BotOption golden = Steal(50, 20f);
            golden.Golden = true;

            Assert.Greater(BotTactics.Score(Desperate(BotKind.Hunter), golden), float.NegativeInfinity, "golden is big, though it's worth 50");
        }

        [Test]
        public void Hunter_DrivesFarForAHardOrder()
        {
            List<BotOption> options = new List<BotOption> { Order(55, 20f), Order(80, 120f) };

            Assert.AreEqual(1, BotTactics.Choose(Level(BotKind.Hunter), options, -1), "the hunter: the hard one, far off");
            Assert.AreEqual(0, BotTactics.Choose(Level(BotKind.Courier), options, -1), "the courier: the easy one, near");
        }

        [Test]
        public void Hunter_PrizesGolden()
        {
            List<BotOption> options = new List<BotOption> { Order(80, 60f), Order(50, 60f, true) };

            Assert.AreEqual(1, BotTactics.Choose(Level(BotKind.Hunter), options, -1));
        }

        [Test]
        public void Steal_LeaderPreferred()
        {
            List<BotOption> options = new List<BotOption> { Steal(65, 30f), Steal(65, 30f, leads: true) };

            Assert.AreEqual(1, BotTactics.Choose(Level(BotKind.Thief), options, -1));
        }

        [Test]
        public void Steal_BoostingVictimScoresLower()
        {
            BotSituation thief = Level(BotKind.Thief);

            Assert.Less(BotTactics.Score(thief, Steal(65, 30f, boosting: true)), BotTactics.Score(thief, Steal(65, 30f)));
        }

        [Test]
        public void Choose_StealsOff_ThiefCollectsOrders()
        {
            List<BotOption> options = new List<BotOption> { Steal(65, 10f), Order(55, 30f) };

            Assert.AreEqual(1, BotTactics.Choose(Level(BotKind.Thief, stealsOn: false), options, -1));
        }

        [Test]
        public void Choose_HoldingTwo_AlwaysDelivers()
        {
            List<BotOption> options = new List<BotOption> { Order(80, 5f), Steal(80, 5f) };

            Assert.AreEqual(-1, BotTactics.Choose(Level(BotKind.Thief, held: 2), options, -1));
        }

        [Test]
        public void Choose_HoldingOne_DetoursOnlyWhenClose()
        {
            Assert.AreEqual(0, BotTactics.Choose(Level(BotKind.Thief, held: 1), new List<BotOption> { Order(65, BotTactics.DETOUR - 5f) }, -1));
            Assert.AreEqual(-1, BotTactics.Choose(Level(BotKind.Thief, held: 1), new List<BotOption> { Order(65, BotTactics.DETOUR + 5f) }, -1));
        }

        [Test]
        public void Steal_TooFarToCatch_UnlessItsGolden()
        {
            BotOption far = Steal(80, BotTactics.FURTHEST_STEAL + 1f);

            Assert.AreEqual(float.NegativeInfinity, BotTactics.Score(Level(BotKind.Thief), far));
            far.Golden = true;
            Assert.Greater(BotTactics.Score(Level(BotKind.Thief), far), float.NegativeInfinity);
        }

        [Test]
        public void Choose_NothingHeld_NeverDelivers()
        {
            BotSituation courier = Level(BotKind.Courier);

            Assert.Less(BotTactics.Score(courier, Order(55, 500f)), 0f, "a far order scores below nothing");
            Assert.AreEqual(0, BotTactics.Choose(courier, new List<BotOption> { Order(55, 500f) }, -1), "but it's still the one to go for");
            Assert.AreEqual(-1, BotTactics.Choose(courier, new List<BotOption>(), -1));
        }

        [Test]
        public void Choose_Stickiness_KeepsCurrentOnNearTie()
        {
            // Courier, level (so leading: distance x1.5): 65 - 18 = 47 against 60 - 18 = 42, close enough to stick
            List<BotOption> options = new List<BotOption> { Order(65, 10f), Order(60, 10f) };
            BotSituation courier = Level(BotKind.Courier);

            Assert.AreEqual(0, BotTactics.Choose(courier, options, 0));
            Assert.AreEqual(1, BotTactics.Choose(courier, options, 1));
        }

        [Test]
        public void BoostToHit_CloseAndLinedUp_Only()
        {
            Assert.IsTrue(BotTactics.BoostToHit(5f, 8f, false));
            Assert.IsTrue(BotTactics.BoostToHit(-5f, 8f, false));
            Assert.IsFalse(BotTactics.BoostToHit(30f, 8f, false), "not lined up");
            Assert.IsFalse(BotTactics.BoostToHit(5f, 20f, false), "too far");
        }

        [Test]
        public void BoostToHit_NotWhileAlreadyBoosting()
        {
            Assert.IsFalse(BotTactics.BoostToHit(5f, 8f, true), "one press per boost, so one steal try");
        }

        [Test]
        public void Dodge_NoThreats_AimUnchanged()
        {
            Vector3 aim = new Vector3(0, 0, 20);

            Assert.AreEqual(aim, BotTactics.Dodge(Vector3.zero, aim, new List<Vector3>()));
        }

        [Test]
        public void Dodge_ThreatOnTheRight_AimMovesLeft()
        {
            Vector3 dodged = BotTactics.Dodge(Vector3.zero, new Vector3(0, 0, 20), new List<Vector3> { new Vector3(5, 0, 10) });

            Assert.Less(dodged.x, 0f);
        }

        [Test]
        public void Dodge_FarThreat_Ignored()
        {
            Vector3 aim = new Vector3(0, 0, 20);

            Assert.AreEqual(aim, BotTactics.Dodge(Vector3.zero, aim, new List<Vector3> { new Vector3(40, 0, 0) }));
        }

        [Test]
        public void ChaseSeconds_LongerWhenDesperate_ShorterWhenLeading()
        {
            BotSituation level = Level(BotKind.Thief);
            BotSituation behind = Desperate(BotKind.Thief);
            BotSituation ahead = level;
            ahead.MyScore = 300;
            // Level counts as leading (a tie), so compare with a bot a little behind
            BotSituation trailing = level;
            trailing.MyScore = 90;

            Assert.Greater(BotTactics.ChaseSeconds(behind), BotTactics.ChaseSeconds(trailing));
            Assert.Less(BotTactics.ChaseSeconds(ahead), BotTactics.ChaseSeconds(trailing));
        }

        static BotOption HumanSteal(int worth, float distance, bool golden = false, bool hounded = false)
        {
            return new BotOption { Kind = BotOptionKind.Steal, Worth = worth, Distance = distance, Golden = golden, VictimHuman = true, Hounded = hounded };
        }

        [Test]
        public void Steal_HumanPreferredOverBot()
        {
            BotSituation s = Level(BotKind.Thief);
            BotOption bot = Steal(StealValueRules.HARD, 20f);
            Assert.Greater(BotTactics.Score(s, HumanSteal(StealValueRules.HARD, 20f)), BotTactics.Score(s, bot));
        }

        [Test]
        public void Hunter_RobsAHumanCarryingBig_EvenWhenLevel()
        {
            BotSituation s = Level(BotKind.Hunter);
            Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(s, Steal(StealValueRules.HARD, 20f))), "a bot with a big one: not while level");
            Assert.IsFalse(float.IsNegativeInfinity(BotTactics.Score(s, HumanSteal(StealValueRules.HARD, 20f))));
            Assert.IsFalse(float.IsNegativeInfinity(BotTactics.Score(s, HumanSteal(50, 20f, golden: true))));
        }

        [Test]
        public void Hunter_LeavesAHumanCarryingSmall_WhenLevel()
        {
            BotSituation s = Level(BotKind.Hunter);
            Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(s, HumanSteal(StealValueRules.HARD - 1, 20f))));
        }

        [Test]
        public void Courier_NeverStealsFromHumans()
        {
            foreach (BotSituation s in new[] { Level(BotKind.Courier), Desperate(BotKind.Courier) })
            {
                Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(s, HumanSteal(StealValueRules.HARD, 10f))));
                Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(s, HumanSteal(50, 10f, golden: true))));
            }
        }

        [Test]
        public void Hounded_OffLimits_UnlessDesperate()
        {
            Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(Level(BotKind.Thief), HumanSteal(StealValueRules.HARD, 20f, hounded: true))));
            Assert.IsFalse(float.IsNegativeInfinity(BotTactics.Score(Level(BotKind.Thief), HumanSteal(StealValueRules.HARD, 20f))));
            Assert.IsFalse(float.IsNegativeInfinity(BotTactics.Score(Desperate(BotKind.Thief), HumanSteal(StealValueRules.HARD, 20f, hounded: true))));
        }

        [Test]
        public void Contested_Order_ScoresHigher_MostForTheCourier()
        {
            BotKind[] kinds = { BotKind.Thief, BotKind.Hunter, BotKind.Courier };
            float[] ratio = new float[3];
            for (int i = 0; i < 3; i++)
            {
                BotOption plain = Order(30, 0f);
                BotOption contested = plain;
                contested.Contested = true;
                BotSituation s = Level(kinds[i]);
                ratio[i] = BotTactics.Score(s, contested) / BotTactics.Score(s, plain);
                Assert.Greater(ratio[i], 1f);
            }
            Assert.Greater(ratio[2], ratio[0]);
            Assert.Greater(ratio[2], ratio[1]);
        }

        [Test]
        public void StealsOff_NoStealsFromHumans()
        {
            foreach (BotKind kind in new[] { BotKind.Thief, BotKind.Hunter, BotKind.Courier })
                Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(Level(kind, 0, false), HumanSteal(50, 5f, golden: true))), kind.ToString());
        }

        static BotSituation Guarding(BotKind kind, int held = 0, float timeLeft = 100f)
        {
            BotSituation s = Level(kind, held);
            s.Guards = true;
            s.TimeLeft = timeLeft;
            return s;
        }

        [Test]
        public void Guarding_BanksWhatItStole_BeforeAnythingElse()
        {
            BotSituation s = Guarding(BotKind.Thief, 1);
            s.HeldWorth = 110;
            s.DropDistance = 100f;
            BotOption close = Steal(65, 5f);
            close.ToMyDrop = 100f;
            Assert.AreEqual(0, BotTactics.Choose(s, new[] { close }, -1), "turns aside for a rival next to it");
            s.Banking = true;
            Assert.AreEqual(-1, BotTactics.Choose(s, new[] { close }, -1), "not just after a steal");
        }

        [Test]
        public void Guarding_ADetourCostsMore_TheMoreItHolds()
        {
            BotSituation little = Guarding(BotKind.Courier, 1), lots = little;
            little.HeldWorth = 55;
            lots.HeldWorth = 880;
            little.DropDistance = lots.DropDistance = 50f;
            BotOption back = Order(80, 30f);
            back.ToMyDrop = 80f;
            Assert.Greater(BotTactics.Score(little, back), BotTactics.Score(lots, back) + 50f);
        }

        [Test]
        public void Guarding_TheLastSeconds_NoHaulItCantFinish_AStealInstead()
        {
            BotSituation s = Guarding(BotKind.Courier, 0, 8f);
            BotOption far = Order(80, 50f), near = Order(55, 20f), victim = Steal(55, 15f);
            far.Haul = 200f;
            near.Haul = 60f;
            victim.Haul = 300f;
            Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(s, far)));
            Assert.AreEqual(1, BotTactics.Choose(s, new[] { far, near }, -1));
            Assert.AreEqual(1, BotTactics.Choose(s, new[] { far, victim }, -1), "even the courier");
            s.TimeLeft = 60f;
            Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(s, victim)), "not with time to deliver");
        }

        static BotSituation ByRate(BotKind kind, int held = 0)
        {
            BotSituation s = Level(kind, held);
            s.ByRate = true;
            s.TimeLeft = float.PositiveInfinity;
            return s;
        }

        static BotOption Haul(BotOption option, float haul)
        {
            option.Haul = haul;
            option.StolenWorth = option.Worth * 2;
            option.Closing = 15f;
            return option;
        }

        [Test]
        public void ByRate_TheSamePackage_WithAShorterHaul_IsWorthMore()
        {
            foreach (BotKind kind in new[] { BotKind.Thief, BotKind.Hunter, BotKind.Courier })
                Assert.AreEqual(1, BotTactics.Choose(ByRate(kind), new[] { Haul(Order(55, 40f), 250f), Haul(Order(55, 40f), 100f) }, -1), kind.ToString());
        }

        [Test]
        public void ByRate_ThePersonalities_WantDifferentThings()
        {
            BotOption[] town = { Haul(Order(80, 120f), 150f), Haul(Order(55, 25f), 150f), Haul(Steal(65, 20f), 150f) };
            Assert.AreEqual(2, BotTactics.Choose(ByRate(BotKind.Thief), town, -1), "the thief: someone else's");
            Assert.AreEqual(0, BotTactics.Choose(ByRate(BotKind.Hunter), town, -1), "the hunter: the big one");
            Assert.AreEqual(1, BotTactics.Choose(ByRate(BotKind.Courier), town, -1), "the courier: the near one");
        }

        [Test]
        public void ByRate_TheCourier_StealsOnlyWithNothingFree()
        {
            BotSituation s = ByRate(BotKind.Courier);
            BotOption victim = Haul(Steal(55, 20f), 150f);
            Assert.AreEqual(-1, BotTactics.Choose(s, new[] { victim }, -1));
            s.NothingFree = true;
            Assert.AreEqual(0, BotTactics.Choose(s, new[] { victim }, -1));
        }

        [Test]
        public void ByRate_LeavesAnOrderSomeoneElseGetsFirst_UnlessItIsAllThereIs()
        {
            BotOption lost = Haul(Order(55, 60f), 120f), other = Haul(Order(55, 90f), 160f);
            lost.Beaten = true;
            Assert.AreEqual(1, BotTactics.Choose(ByRate(BotKind.Thief), new[] { lost, other }, -1));
            Assert.AreEqual(0, BotTactics.Choose(ByRate(BotKind.Thief), new[] { lost }, -1));
        }

        [Test]
        public void ByRate_TheMotherLode_IsTakenWithOnePackageInHand()
        {
            BotSituation s = ByRate(BotKind.Thief, 1);
            s.DropDistance = 100f;
            BotOption lode = Haul(Order(250, 120f, golden: true), 150f);
            lode.ToMyDrop = 100f;
            Assert.AreEqual(0, BotTactics.Choose(s, new[] { lode }, -1));
            BotOption plain = Haul(Order(80, 120f), 150f);
            plain.ToMyDrop = 100f;
            Assert.AreEqual(-1, BotTactics.Choose(s, new[] { plain }, -1));
        }

        [Test]
        public void DropFirst_TheCloserOne_UnlessTheOtherIsWorthFarMore()
        {
            Assert.IsTrue(BotTactics.DropFirst(55, 40f, 80, 120f, 100f));
            Assert.IsFalse(BotTactics.DropFirst(55, 40f, 880, 120f, 100f));
        }

        [Test]
        public void Threatens_ARivalNearAndClosingStraightAtIt()
        {
            Vector3 me = Vector3.zero, myWay = new Vector3(0f, 0f, 10f), behind = new Vector3(0f, 0f, -10f);
            Assert.IsTrue(BotTactics.Threatens(me, myWay, behind, new Vector3(0f, 0f, 20f), false));
            Assert.IsFalse(BotTactics.Threatens(me, myWay, behind, new Vector3(0f, 0f, 12f), false), "barely closing");
            Assert.IsFalse(BotTactics.Threatens(me, myWay, behind, new Vector3(20f, 0f, 5f), false), "going past");
            Assert.IsFalse(BotTactics.Threatens(me, myWay, behind * 2.4f, new Vector3(0f, 0f, 30f), false), "a second away");
            Assert.IsTrue(BotTactics.Threatens(me, myWay, behind * 2.4f, new Vector3(0f, 0f, 30f), true), "further off when boosting");
        }

        [Test]
        public void Shield_TakesAMoment_AnswersOnce_AndSometimesMissesIt()
        {
            BotProfile p = BotPersonality.For(BotKind.Courier);
            BotShield awake = new BotShield(), asleep = new BotShield();
            Assert.IsFalse(awake.Tick(true, p, 0.1f, () => 0.99f), "still reacting");
            Assert.IsTrue(awake.Tick(true, p, p.ReactMost, () => 0.99f));
            awake.Answered();
            Assert.IsFalse(awake.Tick(true, p, 0.1f, () => 0.99f), "one boost a threat");
            for (int i = 0; i < 10; i++)
                Assert.IsFalse(asleep.Tick(true, p, 0.2f, () => 0f), "missed this one");
            asleep.Tick(false, p, BotShield.CALM, () => 0f);
            asleep.Tick(true, p, 0.1f, () => 0.99f);
            Assert.IsTrue(asleep.Tick(true, p, 1f, () => 0.99f), "the next threat is another chance");
        }
    }
}
