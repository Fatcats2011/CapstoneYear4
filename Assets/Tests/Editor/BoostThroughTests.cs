using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// A boosting player goes through the others (BoostThrough): the rule, and two real balls in the physics
    /// </summary>
    public class BoostThroughTests
    {
        GameObject mover, parked;
        bool simulated;

        [SetUp]
        public void SetUp()
        {
            simulated = Physics.autoSimulation;
            Physics.autoSimulation = false;
            mover = Ball(new Vector3(0f, 5000f, 0f));
            parked = Ball(new Vector3(0f, 5000f, 6f));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(mover);
            Object.DestroyImmediate(parked);
            Physics.autoSimulation = simulated;
        }

        static GameObject Ball(Vector3 position)
        {
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.position = position;
            ball.transform.localScale = Vector3.one * 2f; // the scooter's ball: 1 m radius
            ball.AddComponent<Rigidbody>().useGravity = false;
            return ball;
        }

        // Drives the mover at 30 m/s through where the other one is parked
        void Drive(bool boosting, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                BoostThrough.Set(mover.GetComponent<Collider>(), parked.GetComponent<Collider>(), boosting);
                Physics.Simulate(0.02f);
            }
        }

        [TestCase(true, false, 5f, true)]   // boosting: always
        [TestCase(true, true, -1f, true)]
        [TestCase(false, false, -1f, false)] // never boosted: solid, however close
        [TestCase(false, true, -1f, true)]  // the boost ended inside them: not yet
        [TestCase(false, true, 0.5f, false)] // and apart: solid again
        public void Passes_WhileBoosting_AndUntilApart(bool boosting, bool passing, float gap, bool expected)
        {
            Assert.AreEqual(expected, BoostThrough.Passes(boosting, passing, gap));
        }

        [Test]
        public void ABoostingBall_GoesThrough_AndKeepsItsSpeed()
        {
            mover.GetComponent<Rigidbody>().velocity = Vector3.forward * 30f;
            Drive(true, 25);

            Assert.Greater(mover.transform.position.z, 12f, "out the other side");
            Assert.AreEqual(30f, mover.GetComponent<Rigidbody>().velocity.z, 0.5f, "at full speed");
            Assert.AreEqual(6f, parked.transform.position.z, 0.01f, "the other one wasn't shoved");
        }

        [Test]
        public void WithoutABoost_TheyStillBump()
        {
            mover.GetComponent<Rigidbody>().velocity = Vector3.forward * 30f;
            Drive(false, 25);

            Assert.Less(mover.GetComponent<Rigidbody>().velocity.z, 20f, "stopped by the other");
            Assert.Greater(parked.transform.position.z, 7f, "who was pushed");
        }

        [Test]
        public void ABoostThatEndsInsideSomeone_ShovesNobody_ThenTheyreSolidAgain()
        {
            mover.transform.position = parked.transform.position + Vector3.forward * 0.5f;
            Drive(true, 1);
            Drive(false, 10);
            Assert.Less(Vector3.Distance(mover.transform.position, parked.transform.position), 0.6f, "not pushed apart");

            mover.transform.position = parked.transform.position + Vector3.forward * 4f;
            Physics.SyncTransforms();
            Drive(false, 1);
            Assert.IsFalse(Physics.GetIgnoreCollision(mover.GetComponent<Collider>(), parked.GetComponent<Collider>()));
        }
    }
}
