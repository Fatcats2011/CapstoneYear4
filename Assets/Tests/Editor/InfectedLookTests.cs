using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>Infection's infected ghost: white, with the ghosts' halftone dots off so it reads clearly (ModeVisuals.MakeInfected)</summary>
    public class InfectedLookTests
    {
        [Test]
        public void InfectedCopy_IsWhite_WithNoDots_AndTheOriginalKeepsItsOwn()
        {
            Material ghost = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ghost Materials/Ghost Color 1.mat");
            Assert.IsNotNull(ghost);
            Assert.AreEqual(1f, ghost.GetFloat("_HalfToneEnabled"), "the ghosts wear dots");

            Material infected = ModeVisuals.MakeInfected(ghost);
            try
            {
                Assert.AreEqual(0f, infected.GetFloat("_HalfToneEnabled"), "no dots on the infected");
                Color body = infected.GetColor("_BaseColor");
                Assert.AreEqual(1f, body.r, 0.001f);
                Assert.AreEqual(1f, body.g, 0.001f);
                Assert.AreEqual(1f, body.b, 0.001f);
                Assert.AreEqual(ghost.shader, infected.shader, "the same shader");
                Assert.AreEqual(1f, ghost.GetFloat("_HalfToneEnabled"), "the ghost's own material is untouched");
            }
            finally
            {
                Object.DestroyImmediate(infected);
            }
        }
    }
}
