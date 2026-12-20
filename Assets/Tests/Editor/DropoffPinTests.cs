using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>The carrier's arrow and the pin over their drop-off (DropoffPin, Order.Tilted)</summary>
    public class DropoffPinTests
    {
        [Test]
        public void ThePin_LooksTheSameSizeFarOff_AndFadesOnArrival()
        {
            Assert.AreEqual(DropoffPin.SizeAt(100f) / 100f, DropoffPin.SizeAt(200f) / 200f, 0.0001f);
            Assert.AreEqual(DropoffPin.SMALLEST, DropoffPin.SizeAt(1f));
            Assert.AreEqual(DropoffPin.BIGGEST, DropoffPin.SizeAt(5000f));
            Assert.AreEqual(0f, DropoffPin.AlphaAt(5f));
            Assert.AreEqual(1f, DropoffPin.AlphaAt(60f));
        }

        [Test]
        public void ThePin_HasItsArtAndMaterial()
        {
            Assert.IsNotNull(Resources.Load<Sprite>("Effects/DropoffPin"));
            Material material = Resources.Load<Material>("Effects/DropoffPin");
            Assert.AreEqual("DoA/Dropoff Pin", material.shader.name);
            Assert.IsTrue(material.shader.isSupported);
        }

        [Test]
        public void TheArrow_LeansTowardsItsCarriersCamera_AndStillPointsTheSameWay()
        {
            GameObject holder = new GameObject("Eye", typeof(Camera));
            try
            {
                holder.transform.rotation = Quaternion.Euler(15f, 30f, 0f);
                Camera eye = holder.GetComponent<Camera>();
                foreach (float turn in new[] { 0f, 45f, 90f, 135f, 180f, 270f })
                {
                    Quaternion flat = Quaternion.Euler(0f, turn, 0f);
                    Quaternion leaned = Order.Tilted(flat, eye);
                    Assert.AreEqual(flat, Order.Tilted(flat, null), "flat without a camera");
                    Assert.Less(Vector3.Angle(leaned * Vector3.up, -holder.transform.forward), Vector3.Angle(Vector3.up, -holder.transform.forward) - 30f,
                        "its face turns to the camera");

                    // On screen: up for ahead, right for right
                    Vector3 seen = holder.transform.InverseTransformDirection(leaned * Vector3.forward);
                    float wanted = Mathf.DeltaAngle(30f, turn) * Mathf.Deg2Rad;
                    Assert.Greater(Vector2.Dot(new Vector2(seen.x, seen.y).normalized, new Vector2(Mathf.Sin(wanted), Mathf.Cos(wanted))), 0.9f, "points at " + turn);
                }
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }
    }
}
