using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>What a pickup and a drop-off look like (Handovers), on a bare order and player: where the stand-in package
    /// flies, when each show ends, how big it is, and what Reduce motion leaves out. A real match: HandoversPlayTests</summary>
    public class HandoversTests
    {
        readonly TestObjects objects = new TestObjects();
        bool reduceMotion;

        [SetUp]
        public void SetUp() { reduceMotion = Comfort.ReduceMotion; Comfort.ReduceMotion = false; }

        [TearDown]
        public void TearDown()
        {
            Comfort.ReduceMotion = reduceMotion;
            Object.DestroyImmediate(Handovers.Ready().gameObject);
            objects.DestroyAll();
        }

        // An order with its package on a seat at this spot
        Order NewOrder(Vector3 seat)
        {
            Order order = objects.Add<Order>();
            GameObject mesh = new GameObject("Package");
            mesh.AddComponent<MeshFilter>();
            mesh.AddComponent<MeshRenderer>();
            mesh.transform.SetParent(order.transform);
            mesh.transform.position = seat;
            order.orderMeshObject = mesh;
            return order;
        }

        static Renderer Showing(string part)
        {
            return Handovers.Ready().GetComponentsInChildren<MeshRenderer>().SingleOrDefault(r => r.name == part);
        }

        static MaterialPropertyBlock Light()
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            Showing("Handover Light").GetPropertyBlock(block);
            return block;
        }

        static void AssertAt(Vector3 expected, Vector3 was) { Assert.Less(Vector3.Distance(expected, was), 0.02f, was.ToString("0.00")); }

        [Test]
        public void Pickup_FliesToTheSeat_AndTheRingsGoOn()
        {
            Vector3 spot = new Vector3(-2f, 1f, 0f), seat = new Vector3(1f, 2f, 3f);
            Order order = NewOrder(seat);
            OrderHandler player = objects.Add<OrderHandler>();
            player.transform.position = seat + Vector3.down;

            Handovers.PickedUp(order, player, spot, spot);
            AssertAt(spot, Showing("Handover Package").transform.position);

            Handovers.Ready().Step(Handovers.LIFTS * 0.999f);
            AssertAt(seat, Showing("Handover Package").transform.position);

            Handovers.Ready().Step(0.01f);
            Assert.IsNull(Showing("Handover Package"), "on the seat: the order's own is back");
            player.transform.position += Vector3.forward * 3f;
            Handovers.Ready().Step(0.1f);
            AssertAt(player.transform.position, Light().GetVector("_Rider"));

            Vector3 last = player.transform.position;
            player.transform.position += Vector3.right * 60f;
            Handovers.Ready().Step(0.1f);
            AssertAt(last, Light().GetVector("_Rider"));

            Handovers.Ready().Step(Handovers.PICKUP_LIFE);
            Assert.IsNull(Showing("Handover Light"));
        }

        [Test]
        public void TheLight_IsOnTheLayerBoostersSee()
        {
            Handovers.PickedUp(NewOrder(Vector3.zero), objects.Add<OrderHandler>(), Vector3.one, Vector3.one);
            Assert.AreEqual(28, Showing("Handover Light").gameObject.layer);
            Assert.IsNotNull(Showing("Handover Light").sharedMaterial);
            Assert.AreEqual("DoA/Handover", Showing("Handover Light").sharedMaterial.shader.name);
        }

        [Test]
        public void TheGoldenOrder_GetsABiggerShow()
        {
            Order order = NewOrder(Vector3.zero);
            order.value = Constants.OrderValue.Easy;
            Handovers.PickedUp(order, objects.Add<OrderHandler>(), Vector3.one, Vector3.one);
            Assert.AreEqual(1f, Light().GetFloat("_Size"));
            Handovers.Ready().Step(5f);

            order.value = Constants.OrderValue.Golden;
            Handovers.PickedUp(order, objects.Add<OrderHandler>(), Vector3.one, Vector3.one);
            Assert.AreEqual(Handovers.BIG, Light().GetFloat("_Size"));
        }

        [Test]
        public void ReduceMotion_DoesntTumble_AndCalmsTheLight()
        {
            Order order = NewOrder(Vector3.forward * 3f);
            Handovers.PickedUp(order, objects.Add<OrderHandler>(), Vector3.zero, Vector3.zero);
            Handovers.Ready().Step(0.05f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, Showing("Handover Package").transform.rotation), 20f, "it tumbles");
            Assert.AreEqual(0f, Light().GetFloat("_Calm"));
            Handovers.Ready().Step(5f);

            Comfort.ReduceMotion = true;
            Handovers.PickedUp(order, objects.Add<OrderHandler>(), Vector3.zero, Vector3.zero);
            Handovers.Ready().Step(0.05f);
            Assert.Less(Quaternion.Angle(Quaternion.identity, Showing("Handover Package").transform.rotation), 1f);
            Assert.AreEqual(1f, Light().GetFloat("_Calm"));
        }

        [Test]
        public void AnOrderWithNothingToShow_ShowsNothing()
        {
            Handovers.PickedUp(objects.Add<Order>(), objects.Add<OrderHandler>(), Vector3.zero, Vector3.zero);
            Handovers.DroppedOff(objects.Add<Order>());
            Handovers.DroppedOff(NewOrder(Vector3.zero)); // no customer
            Handovers.DroppedOff(null);
            Assert.IsNull(Showing("Handover Light"));
        }

        [Test]
        public void APackageGoneWithItsScene_DoesntStopTheShow()
        {
            Order order = NewOrder(Vector3.zero);
            OrderHandler player = objects.Add<OrderHandler>();
            Handovers.PickedUp(order, player, Vector3.one, Vector3.one);
            Object.DestroyImmediate(order.gameObject);
            Object.DestroyImmediate(player.gameObject);
            Handovers.Ready().Step(0.05f);
            Assert.IsNull(Showing("Handover Package"));
            Assert.IsNotNull(Showing("Handover Light"));
        }

        [Test]
        public void TheSmoke_IsThereBeforeTheGoldenOrdersCustomerGoes()
        {
            // OrderGhost's happyTime, on the Order prefab
            Assert.Less(Handovers.TOSSES + Handovers.HOLDS, 0.72f);
            Assert.Greater(Handovers.DROPOFF_LIFE, Handovers.TOSSES + Handovers.HOLDS + 0.67f, "and is gone before the show ends");
        }
    }
}
