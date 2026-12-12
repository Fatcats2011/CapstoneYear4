using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// Local CPU drivers' rules (LocalBots): when they're seated and taken away, and how many (playtest, 2026-12-11)
    /// </summary>
    public class LocalBotsTests
    {
        [TestCase(GameState.StartingCutscene)]
        [TestCase(GameState.GoldenCutscene)]
        public void StepFor_TheMatchSceneOpening_Fills(GameState state)
        {
            Assert.AreEqual(LocalBots.Step.Fill, LocalBots.StepFor(state));
        }

        [TestCase(GameState.Menu)]
        [TestCase(GameState.PlayerSelect)]
        [TestCase(GameState.Options)]
        [TestCase(GameState.Credits)]
        public void StepFor_TheMenus_Clear(GameState state)
        {
            Assert.AreEqual(LocalBots.Step.Clear, LocalBots.StepFor(state));
        }

        [TestCase(GameState.Loading)]
        [TestCase(GameState.Tutorial)]
        [TestCase(GameState.Begin)]
        [TestCase(GameState.MainLoop)]
        [TestCase(GameState.Results)]
        public void StepFor_TheMatchItself_LeavesThem(GameState state)
        {
            Assert.AreEqual(LocalBots.Step.None, LocalBots.StepFor(state), "a rematch's loading screen keeps them");
        }

        [TestCase(1, 3)]
        [TestCase(2, 2)]
        [TestCase(3, 1)]
        [TestCase(4, 0)]
        public void ToAdd_BotsOn_FillsUpToFour(int people, int bots)
        {
            Assert.AreEqual(bots, LocalBots.ToAdd(people, 0, true));
        }

        [Test]
        public void ToAdd_BotsOff_None()
        {
            Assert.AreEqual(0, LocalBots.ToAdd(1, 0, false));
        }

        [Test]
        public void ToAdd_SomeSeatedAlready_OnlyTheRest()
        {
            Assert.AreEqual(1, LocalBots.ToAdd(1, 2, true), "a player left at the rematch: their seat fills");
            Assert.AreEqual(0, LocalBots.ToAdd(2, 2, true));
            Assert.AreEqual(0, LocalBots.ToAdd(2, 3, true), "never below none");
        }

        [Test]
        public void ToAdd_NobodyHere_None()
        {
            Assert.AreEqual(0, LocalBots.ToAdd(0, 0, true), "bots never play alone");
        }

        [Test]
        public void FirstUnused_SkipsTheTaken()
        {
            Assert.AreEqual(2, LocalBots.FirstUnused(5, new HashSet<int> { 0, 1, 3 }));
            Assert.AreEqual(0, LocalBots.FirstUnused(2, new HashSet<int> { 0, 1 }), "all taken: the first");
        }

        [Test]
        public void Names_BySeat_UntilForgotten()
        {
            LocalBots.Name(2, "Test Bot");
            try
            {
                Assert.AreEqual("Test Bot", LocalBots.NameOf(2));
                Assert.IsNull(LocalBots.NameOf(1));
            }
            finally
            {
                LocalBots.Forget(2);
            }
            Assert.IsNull(LocalBots.NameOf(2));
        }
    }
}
