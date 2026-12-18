using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>A spark burst made bigger (PeterSparker.ScaleBurst: the boost's flare and the wall tears)</summary>
    public class ClashBurstTests
    {
        [Test]
        public void ScaleBurst_GrowsTheParticlesToo()
        {
            GameObject burst = new GameObject("Burst");
            GameObject child = new GameObject("Sparks");
            child.transform.SetParent(burst.transform);
            ParticleSystem sparks = child.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = sparks.main;
            main.scalingMode = ParticleSystemScalingMode.Local;
            try
            {
                PeterSparker.ScaleBurst(burst, 3f);
                Assert.AreEqual(Vector3.one * 3f, burst.transform.localScale);
                Assert.AreEqual(ParticleSystemScalingMode.Hierarchy, sparks.main.scalingMode, "the particles grow with it");
            }
            finally
            {
                Object.DestroyImmediate(burst);
            }
        }
    }
}
