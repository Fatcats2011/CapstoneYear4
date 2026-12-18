using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Bots aim ahead of a moving rival and press the horn when it will hit (BotIntercept)
    /// </summary>
    public class BotInterceptTests
    {
        static List<Vector3> Way(params Vector3[] points) => new List<Vector3>(points);

        static ScooterState Going(Vector2 at, float speed)
        {
            return new ScooterState { Position = at, Velocity = new Vector2(0f, speed), Heading = 0f };
        }

        [Test]
        public void Along_BendingWay_WalksRoundTheBend()
        {
            List<Vector3> way = Way(Vector3.zero, new Vector3(0f, 0f, 10f), new Vector3(20f, 0f, 10f));
            Assert.That(Vector3.Distance(new Vector3(5f, 0f, 10f), BotIntercept.Along(way, 15f, out int segment)), Is.LessThan(0.01f));
            Assert.AreEqual(1, segment);
            Assert.That(BotIntercept.Along(way, 100f, out _).x, Is.EqualTo(20f).Within(0.01f), "past the end: its last point");
        }

        [Test]
        public void MeetTime_CrossingRival_IsMetAheadOfIt()
        {
            // It comes from the left, 60 m off, across the road 40 m ahead
            List<Vector3> way = Way(new Vector3(-60f, 0f, 40f), new Vector3(60f, 0f, 40f));
            float t = BotIntercept.MeetTime(Vector3.zero, 25f, way, 25f, BotIntercept.LONGEST);
            Assert.That(t, Is.InRange(1f, 2.5f));
            Assert.That(BotIntercept.Along(way, 25f * t, out _).x, Is.GreaterThan(-35f));
        }

        [Test]
        public void MeetTime_RivalRunningAway_IsFollowed()
        {
            List<Vector3> way = Way(new Vector3(0f, 0f, 40f), new Vector3(0f, 0f, 400f));
            Assert.AreEqual(40f / 25f, BotIntercept.MeetTime(Vector3.zero, 25f, way, 26f, BotIntercept.LONGEST), 0.01f);
        }

        [Test]
        public void OffRoute_OnlyForAMovingRival()
        {
            Assert.IsTrue(BotIntercept.OffRoute(new Vector3(0f, 0f, -20f), Vector3.forward));
            Assert.IsFalse(BotIntercept.OffRoute(new Vector3(0f, 0f, -2f), Vector3.forward), "standing");
            Assert.IsFalse(BotIntercept.OffRoute(new Vector3(10f, 0f, 20f), Vector3.forward));
        }

        [Test]
        public void Strikes_RivalAhead_HitsTheSlowOneNotTheOneOutrunningIt()
        {
            List<Vector3> way = Way(new Vector3(0f, 0f, 18f), new Vector3(0f, 0f, 200f));
            Assert.IsTrue(BotIntercept.Strikes(Going(Vector2.zero, 24f), ScooterTestTuning.Prefab(), way, 8f, 0f, out float hitIn));
            Assert.That(hitIn, Is.InRange(0.2f, 1.2f));
            Assert.IsFalse(BotIntercept.Strikes(Going(Vector2.zero, 24f), ScooterTestTuning.Prefab(), way, 45f, 0f, out _));
        }

        [Test]
        public void Strikes_CrossingRival_OnlyWhenItWillBeThere()
        {
            // Where a boost from 24 m/s is after 0.7 s or so, with the rival crossing at 20 m/s
            bool hit = false;
            for (float ahead = 15f; ahead <= 40f && !hit; ahead += 2.5f)
                hit = BotIntercept.Strikes(Going(Vector2.zero, 24f), ScooterTestTuning.Prefab(), Way(new Vector3(-14f, 0f, ahead), new Vector3(60f, 0f, ahead)), 20f, 0f, out _);
            Assert.IsTrue(hit, "one of these distances meets it");
            Assert.IsFalse(BotIntercept.Strikes(Going(Vector2.zero, 24f), ScooterTestTuning.Prefab(), Way(new Vector3(14f, 0f, 20f), new Vector3(80f, 0f, 20f)), 20f, 0f, out _), "already past");
        }
    }
}
