using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// What the CPU drivers on this machine share so they do not all pile on one human (BotClaims): the contest roll per
    /// package, at most two racers, one hound per human; and how a bot tells a human is heading for an order (BotContest)
    /// </summary>
    public class BotClaimsTests
    {
        [SetUp]
        public void Reset()
        {
            BotClaims.Clear();
        }

        [TearDown]
        public void Cleanup()
        {
            BotClaims.Clear();
        }

        [Test]
        public void ContestOpen_RolledOncePerOrder()
        {
            Assert.IsTrue(BotClaims.ContestOpen(7, () => 0.1f));
            Assert.IsTrue(BotClaims.ContestOpen(7, () => 0.9f), "remembered");
            Assert.IsFalse(BotClaims.ContestOpen(8, () => 0.9f));
            Assert.IsFalse(BotClaims.ContestOpen(8, () => 0.1f), "remembered");
        }

        [Test]
        public void ContestOpen_NewRollAfterForget()
        {
            Assert.IsFalse(BotClaims.ContestOpen(3, () => 0.9f));
            BotClaims.Forget(3);
            Assert.IsTrue(BotClaims.ContestOpen(3, () => 0.1f));
        }

        [Test]
        public void Sweep_ForgetsPackagesNoLongerFree()
        {
            BotClaims.ContestOpen(1, () => 0.9f);
            BotClaims.ContestOpen(2, () => 0.9f);
            BotClaims.Join(1, 5);
            BotClaims.Join(1, 6);
            BotClaims.Sweep(new HashSet<int> { 2 });
            Assert.IsTrue(BotClaims.ContestOpen(1, () => 0.1f), "1 rolls afresh");
            Assert.IsFalse(BotClaims.ContestOpen(2, () => 0.1f), "2 stays as rolled");
            Assert.IsTrue(BotClaims.Join(1, 7));
            Assert.IsTrue(BotClaims.Join(1, 8));
        }

        [Test]
        public void Velocity_FromMovement_NotRespawns()
        {
            Assert.AreEqual(new Vector3(0f, 0f, 10f), BotContest.Velocity(Vector3.zero, new Vector3(0f, 0f, 5f), 0.5f));
            Assert.AreEqual(Vector3.zero, BotContest.Velocity(Vector3.zero, new Vector3(0f, 0f, 5f), 0f), "no time passed");
            Assert.AreEqual(Vector3.zero, BotContest.Velocity(Vector3.zero, new Vector3(0f, 0f, 300f), 0.5f), "a respawn");
        }

        [Test]
        public void VelocityOf_SharedPerSeat()
        {
            Assert.AreEqual(Vector3.zero, BotClaims.VelocityOf(0, Vector3.zero, 10f), "first sight");
            Assert.AreEqual(new Vector3(0f, 0f, 10f), BotClaims.VelocityOf(0, new Vector3(0f, 0f, 5f), 10.5f));
            Assert.AreEqual(new Vector3(0f, 0f, 10f), BotClaims.VelocityOf(0, new Vector3(0f, 0f, 5.1f), 10.6f), "inside the sample gap: the last estimate");
        }

        [Test]
        public void Join_AtMostTwo()
        {
            Assert.IsTrue(BotClaims.Join(1, 10));
            Assert.IsTrue(BotClaims.Join(1, 11));
            Assert.IsFalse(BotClaims.Join(1, 12));
            Assert.IsTrue(BotClaims.Join(1, 10), "already joined");
            BotClaims.Leave(10);
            Assert.IsTrue(BotClaims.Join(1, 12));
        }

        [Test]
        public void Hound_OneBotPerHuman()
        {
            Assert.IsFalse(BotClaims.HoundedByOther(0, 5));
            BotClaims.Hound(5, 0);
            Assert.IsFalse(BotClaims.HoundedByOther(0, 5), "its own hound");
            Assert.IsTrue(BotClaims.HoundedByOther(0, 6));
            Assert.IsFalse(BotClaims.HoundedByOther(1, 6));
            BotClaims.Unhound(5);
            Assert.IsFalse(BotClaims.HoundedByOther(0, 6));
        }

        [Test]
        public void Claims_ReleaseSeat_DropsHoundAndContest()
        {
            BotClaims.Hound(5, 0);
            BotClaims.Join(1, 5);
            BotClaims.Join(1, 6);
            BotClaims.ReleaseSeat(5);
            Assert.IsFalse(BotClaims.HoundedByOther(0, 6), "as a bot");
            Assert.IsTrue(BotClaims.Join(1, 7), "its contest place went too");

            BotClaims.Hound(6, 2);
            BotClaims.ReleaseSeat(2);
            Assert.IsFalse(BotClaims.HoundedByOther(2, 9), "as the human");
        }

        [Test]
        public void Clear_ForgetsEverything()
        {
            BotClaims.ContestOpen(1, () => 0.1f);
            BotClaims.Join(1, 5);
            BotClaims.Join(1, 6);
            BotClaims.Hound(5, 0);
            BotClaims.Clear();
            Assert.IsFalse(BotClaims.ContestOpen(1, () => 0.9f));
            Assert.IsTrue(BotClaims.Join(1, 7));
            Assert.IsTrue(BotClaims.Join(1, 8));
            Assert.IsFalse(BotClaims.HoundedByOther(0, 9));
        }

        [Test]
        public void HeadingFor_FacingAndClosing()
        {
            var orders = new List<Vector3> { new Vector3(0f, 0f, 50f), new Vector3(50f, 0f, 0f) };
            Assert.AreEqual(0, BotContest.HeadingFor(Vector3.zero, new Vector3(0f, 0f, 10f), orders));
            Assert.AreEqual(1, BotContest.HeadingFor(Vector3.zero, new Vector3(10f, 0f, 0f), orders));
            Assert.AreEqual(-1, BotContest.HeadingFor(Vector3.zero, new Vector3(-10f, 0f, 0f), orders), "heading away");
            var far = new List<Vector3> { new Vector3(0f, 0f, 200f) };
            Assert.AreEqual(-1, BotContest.HeadingFor(Vector3.zero, new Vector3(0f, 0f, 10f), far), "beyond 120 m");
        }

        [Test]
        public void HeadingFor_Stopped_None()
        {
            var orders = new List<Vector3> { new Vector3(0f, 0f, 50f) };
            Assert.AreEqual(-1, BotContest.HeadingFor(Vector3.zero, Vector3.zero, orders));
            Assert.AreEqual(-1, BotContest.HeadingFor(Vector3.zero, new Vector3(0f, 0f, 4f), orders), "too slow");
        }

        [Test]
        public void CanContest_FirstOrNearlyFirst()
        {
            Assert.IsTrue(BotContest.CanContest(30f, 30f));
            Assert.IsTrue(BotContest.CanContest(48.9f, 30f), "30 * 1.3 + 10 is 49");
            Assert.IsFalse(BotContest.CanContest(50f, 30f));
        }

        static BotOption Package(int worth, float distance)
        {
            return new BotOption { Kind = BotOptionKind.Order, Worth = worth, Distance = distance };
        }

        static BotSituation Even()
        {
            return new BotSituation { Profile = BotPersonality.For(BotKind.Thief), MyScore = 0, LeaderScore = 0, Held = 0, StealsOn = true };
        }

        [Test]
        public void MarkHeading_OpenWithRoom_Contested()
        {
            BotOption o = BotClaims.MarkHeading(Package(100, 20f), 1, 10, true, true);
            Assert.IsTrue(o.HumanHeading);
            Assert.IsTrue(o.Contested);
            Assert.IsFalse(o.Full);
        }

        [Test]
        public void MarkHeading_RollClosed_NotPushedButStillHumanHeading()
        {
            BotOption o = BotClaims.MarkHeading(Package(100, 20f), 1, 10, false, true);
            Assert.IsTrue(o.HumanHeading);
            Assert.IsFalse(o.Contested, "the roll decides whether bots are pushed to race");
            Assert.IsFalse(o.Full);
        }

        [Test]
        public void ThirdBot_CannotTakeAFullPackage()
        {
            BotClaims.Join(1, 10);
            BotClaims.Join(1, 11);
            BotOption o = BotClaims.MarkHeading(Package(100, 20f), 1, 12, true, true);
            Assert.IsTrue(o.Full);
            Assert.IsFalse(o.Contested);
            Assert.IsTrue(float.IsNegativeInfinity(BotTactics.Score(Even(), o)), "not even on plain value");
            var options = new List<BotOption> { o };
            Assert.AreEqual(-1, BotTactics.Choose(Even(), options, -1));
            Assert.IsFalse(BotClaims.MarkHeading(Package(100, 20f), 1, 10, true, true).Full, "a racer keeps its own place");
        }

        [Test]
        public void PlainValuePick_OfAHumansPackage_TakesAPlace()
        {
            // Contest closed: the bot goes for it on value alone, and still takes one of the two places
            BotOption a = BotClaims.MarkHeading(Package(100, 20f), 1, 10, false, true);
            Assert.IsTrue(BotClaims.ClaimsPlace(a));
            Assert.IsTrue(BotClaims.Join(1, 10));
            BotOption b = BotClaims.MarkHeading(Package(100, 20f), 1, 11, false, true);
            Assert.IsTrue(BotClaims.ClaimsPlace(b));
            Assert.IsTrue(BotClaims.Join(1, 11));
            Assert.IsTrue(BotClaims.MarkHeading(Package(100, 20f), 1, 12, false, true).Full, "two plain-value racers fill it");
        }

        [Test]
        public void ClaimsPlace_OnlyForAHumansPackage()
        {
            Assert.IsFalse(BotClaims.ClaimsPlace(Package(100, 20f)), "no human heads for it");
            Assert.IsFalse(BotClaims.ClaimsPlace(new BotOption { Kind = BotOptionKind.Steal, HumanHeading = true }));
        }

        [Test]
        public void BeatenTo_OnlyByAnotherBotClearlyFirst()
        {
            BotClaims.Clear();
            BotClaims.GoFor(1, 7, 10f);
            Assert.IsTrue(BotClaims.BeatenTo(7, 2, 12f));
            Assert.IsFalse(BotClaims.BeatenTo(7, 2, 11f), "near enough to race");
            Assert.IsFalse(BotClaims.BeatenTo(8, 2, 12f), "another package");
            Assert.IsFalse(BotClaims.BeatenTo(7, 1, 12f), "its own");
            BotClaims.Leave(1);
            Assert.IsFalse(BotClaims.BeatenTo(7, 2, 12f));
        }
    }
}
