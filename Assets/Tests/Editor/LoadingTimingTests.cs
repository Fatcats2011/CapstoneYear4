using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>When the loading screen may close: a 2 s floor for the local ready prompt, 8 s for the online match</summary>
    public class LoadingTimingTests
    {
        [Test]
        public void PromptWait_AFastLoad_WaitsOutTheTwoSeconds()
        {
            Assert.AreEqual(1.5f, LoadingTiming.PromptWait(0.5f), 0.0001f);
        }

        [Test]
        public void PromptWait_ASlowLoad_IsZero()
        {
            Assert.AreEqual(0f, LoadingTiming.PromptWait(6f));
        }

        [Test]
        public void MayShow_EveryoneLoadedEarly_WaitsForEightSeconds()
        {
            Assert.IsFalse(LoadingTiming.MayShow(true, 3f, false));
            Assert.IsTrue(LoadingTiming.MayShow(true, 8f, false));
        }

        [Test]
        public void MayShow_ASlowMachine_ShowsAsSoonAsItLoads()
        {
            Assert.IsFalse(LoadingTiming.MayShow(false, 20f, false), "still loading");
            Assert.IsTrue(LoadingTiming.MayShow(true, 20f, false), "the floor is never added on top");
        }

        [Test]
        public void MayShow_ARematch_HasNoMinimum()
        {
            Assert.IsTrue(LoadingTiming.MayShow(true, 0f, true));
            Assert.IsFalse(LoadingTiming.MayShow(false, 0f, true), "it still waits for every machine");
        }

        [Test]
        public void BarLeft_RunsFromOneToZero_OverEightSeconds()
        {
            Assert.AreEqual(1f, LoadingTiming.BarLeft(0f, false), 0.0001f);
            Assert.AreEqual(0.5f, LoadingTiming.BarLeft(4f, false), 0.0001f);
            Assert.AreEqual(0f, LoadingTiming.BarLeft(9f, false), 0.0001f);
            Assert.AreEqual(0f, LoadingTiming.BarLeft(0f, true), "no bar on a rematch");
        }
    }
}
