using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>The order the loading screen's tips show in</summary>
    public class TipCycleTests
    {
        static TipCycle Cycle(int count)
        {
            return new TipCycle(count, new System.Random(7));
        }

        [Test]
        public void Tick_ChangesTheTip_EveryFourSeconds()
        {
            TipCycle cycle = Cycle(5);
            Assert.IsFalse(cycle.Tick(3.9f));
            Assert.IsTrue(cycle.Tick(0.2f));
        }

        [Test]
        public void ALongWait_ShowsEveryTipOnce_BeforeAnyRepeats()
        {
            TipCycle cycle = Cycle(5);
            HashSet<int> seen = new HashSet<int> { cycle.Current };
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(cycle.Tick(TipCycle.SECONDS));
                seen.Add(cycle.Current);
            }
            Assert.AreEqual(5, seen.Count);
        }

        [Test]
        public void ANewPass_NeverStartsOnTheTipJustShown()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                TipCycle cycle = new TipCycle(4, new System.Random(seed));
                int previous = cycle.Current;
                for (int i = 0; i < 40; i++)
                {
                    cycle.Tick(TipCycle.SECONDS);
                    Assert.AreNotEqual(previous, cycle.Current, "seed " + seed + " step " + i);
                    previous = cycle.Current;
                }
            }
        }

        [Test]
        public void OneTip_NeverChanges()
        {
            TipCycle cycle = Cycle(1);
            Assert.IsFalse(cycle.Tick(100f));
            Assert.AreEqual(0, cycle.Current);
        }

        [Test]
        public void ABigDelta_MovesOnlyOneTip()
        {
            TipCycle cycle = Cycle(5);
            int first = cycle.Current;
            Assert.IsTrue(cycle.Tick(30f));
            int second = cycle.Current;
            Assert.AreNotEqual(first, second);
            Assert.IsFalse(cycle.Tick(3.9f), "the hitch must not leave time banked");
            Assert.AreEqual(second, cycle.Current);
        }
    }
}
