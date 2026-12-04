using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>A player's rumbler with no pad (keyboard, a CPU driver, nobody here): it never shakes anything and never fails</summary>
    public class RumblerTests
    {
        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void Hold_WithNoGamepad_DoesNothing()
        {
            Rumbler rumbler = objects.Add<Rumbler>();
            Assert.DoesNotThrow(() => rumbler.Hold(0.1f, 0.2f));
        }

        [Test]
        public void EndHold_WithNoGamepad_DoesNothing()
        {
            Rumbler rumbler = objects.Add<Rumbler>();
            Assert.DoesNotThrow(() => rumbler.EndHold());
        }

        [Test]
        public void Play_WithNoGamepad_PlaysNothing()
        {
            Rumbler rumbler = objects.Add<Rumbler>();
            Assert.IsFalse(rumbler.Feels, "no pad, no shaking");
            Assert.IsFalse(rumbler.Play(HapticKind.Boost));
        }
    }
}
