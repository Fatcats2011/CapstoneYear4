using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// Dispatch's buttons: X opens the sliders, B closes them before it leaves
    /// </summary>
    public class DispatchMenuTests
    {
        // A held asks Peek each frame: it must not close the sliders before the hold is done
        [Test]
        public void Peek_SaysWhatAPressWouldDo_AndLeavesTheSliders()
        {
            DispatchMenu menu = new DispatchMenu();
            menu.Press(DispatchButton.West, false);
            Assert.AreEqual(DispatchAction.CloseAndReady, menu.Peek(DispatchButton.South, false));
            Assert.IsTrue(menu.Open, "still open");
            Assert.AreEqual(DispatchAction.CloseAndReady, menu.Press(DispatchButton.South, false));
            Assert.IsFalse(menu.Open);
        }

        [TestCase(false, DispatchButton.West, false, DispatchAction.OpenSliders, true)]
        [TestCase(true, DispatchButton.West, false, DispatchAction.CloseSliders, false)]
        [TestCase(true, DispatchButton.West, true, DispatchAction.CloseSliders, false)]
        [TestCase(false, DispatchButton.West, true, DispatchAction.None, false)]
        [TestCase(true, DispatchButton.Pad, false, DispatchAction.Scroll, true)]
        [TestCase(false, DispatchButton.Pad, false, DispatchAction.None, false)]
        [TestCase(true, DispatchButton.East, false, DispatchAction.CloseSliders, false)]
        [TestCase(false, DispatchButton.East, false, DispatchAction.Leave, false)]
        [TestCase(false, DispatchButton.East, true, DispatchAction.Unready, false)]
        [TestCase(false, DispatchButton.South, false, DispatchAction.Ready, false)]
        [TestCase(true, DispatchButton.South, false, DispatchAction.CloseAndReady, false)]
        [TestCase(false, DispatchButton.South, true, DispatchAction.None, false)]
        [TestCase(true, DispatchButton.North, false, DispatchAction.Invite, true)]
        [TestCase(false, DispatchButton.North, false, DispatchAction.Invite, false)]
        public void Press_DoesTheAction_AndOpensOrClosesTheSliders(bool openBefore, DispatchButton button, bool readied,
            DispatchAction action, bool openAfter)
        {
            DispatchMenu menu = new DispatchMenu();
            if (openBefore)
                menu.Press(DispatchButton.West, false);
            Assert.AreEqual(openBefore, menu.Open, "setup");

            Assert.AreEqual(action, menu.Press(button, readied));
            Assert.AreEqual(openAfter, menu.Open, "open after");
        }

        [Test]
        public void LeftShoulder_FindsWhenIdle()
        {
            DispatchMenu menu = new DispatchMenu();

            Assert.AreEqual(DispatchAction.Find, menu.Press(DispatchButton.LeftShoulder, false));
        }

        [Test]
        public void LeftShoulder_NothingWhenReady()
        {
            Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.LeftShoulder, true));
        }

        [Test] public void LeftShoulder_SlidersOpen_Finds() { var m = new DispatchMenu(); m.Press(DispatchButton.West, false); Assert.AreEqual(DispatchAction.Find, m.Press(DispatchButton.LeftShoulder, false)); }
        [Test] public void LeftShoulder_Searching_SlidersOpen_Stops() { var m = new DispatchMenu(); m.Press(DispatchButton.West, false); Assert.AreEqual(DispatchAction.StopLooking, m.Press(DispatchButton.LeftShoulder, false, true)); }
        [Test] public void LeftShoulder_InQueue_Stops() => Assert.AreEqual(DispatchAction.StopLooking, new DispatchMenu().Press(DispatchButton.LeftShoulder, false, false, true));
        [Test] public void RightShoulder_DoesNothing() => Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.RightShoulder, false));
        [Test] public void RightShoulder_SlidersOpen_DoesNothing() { var m = new DispatchMenu(); m.Press(DispatchButton.West, false); Assert.AreEqual(DispatchAction.None, m.Press(DispatchButton.RightShoulder, false)); }

        [Test] public void South_InQueue_Votes() => Assert.AreEqual(DispatchAction.Vote, new DispatchMenu().Press(DispatchButton.South, false, false, true, false));
        [Test] public void South_InQueue_Voted_Unvotes() => Assert.AreEqual(DispatchAction.Unvote, new DispatchMenu().Press(DispatchButton.South, false, false, true, true));
        [Test] public void South_InQueue_Voted_IsNoneNotUnvote() => Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.South, true, false, true, true));
        [Test] public void South_InQueue_SlidersOpen_StayOpen() { var m = new DispatchMenu(); m.Press(DispatchButton.West, false, false, true); Assert.AreEqual(DispatchAction.Vote, m.Press(DispatchButton.South, false, false, true)); Assert.IsTrue(m.Open); }
        // A lone host's search, before the lobby opens: nothing to vote in, and nothing to ready for (finding #5)
        [Test] public void South_Searching_NotInQueue_DoesNothing() => Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.South, false, true));
        [Test] public void South_Searching_InQueue_Votes() => Assert.AreEqual(DispatchAction.Vote, new DispatchMenu().Press(DispatchButton.South, false, true, true));
        // Once the queue's start has passed, A clocks in again: a player who backed out of the countdown can rejoin it (finding #1)
        [Test] public void South_InQueue_StartPassed_Readies() => Assert.AreEqual(DispatchAction.Ready, new DispatchMenu().Press(DispatchButton.South, false, false, true, false, true));
        [Test] public void South_InQueue_Voted_StartPassed_Readies() => Assert.AreEqual(DispatchAction.Ready, new DispatchMenu().Press(DispatchButton.South, false, false, true, true, true));
        [Test] public void South_InQueue_StartPassed_SlidersOpen_ClosesAndReadies()
        {
            var m = new DispatchMenu();
            m.Press(DispatchButton.West, false, false, true);
            Assert.AreEqual(DispatchAction.CloseAndReady, m.Press(DispatchButton.South, false, false, true, true, true));
            Assert.IsFalse(m.Open);
        }
        [Test] public void South_InQueue_StartPassed_Readied_DoesNothing() => Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.South, true, false, true, true, true));
        // A readied player's LB never stops the looking: the all-ready countdown runs on (finding #8)
        [Test] public void LeftShoulder_InQueue_Readied_DoesNothing() => Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.LeftShoulder, true, false, true, true, true));
        [Test] public void LeftShoulder_Searching_Readied_DoesNothing() => Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.LeftShoulder, true, true));
        [Test] public void South_FriendsOnly_StillReadies() => Assert.AreEqual(DispatchAction.Ready, new DispatchMenu().Press(DispatchButton.South, false));
        [Test] public void West_Voted_StillOpensSliders() => Assert.AreEqual(DispatchAction.OpenSliders, new DispatchMenu().Press(DispatchButton.West, false, false, true, true));
        [Test] public void West_Searching_OpensSliders() => Assert.AreEqual(DispatchAction.OpenSliders, new DispatchMenu().Press(DispatchButton.West, false, true));
        [Test] public void East_InQueue_ClosesSlidersThenLeaves()
        {
            var m = new DispatchMenu();
            m.Press(DispatchButton.West, false, false, true);
            Assert.AreEqual(DispatchAction.CloseSliders, m.Press(DispatchButton.East, false, false, true, true));
            // Voted: B then takes the vote back, rather than leaving (playtest, 2026-12-12)
            Assert.AreEqual(DispatchAction.Unvote, m.Press(DispatchButton.East, false, false, true, true));
            Assert.AreEqual(DispatchAction.Leave, m.Press(DispatchButton.East, false, false, true, false), "no vote: leaves");
        }

        [Test] public void East_Voted_InQueue_Unvotes() => Assert.AreEqual(DispatchAction.Unvote, new DispatchMenu().Press(DispatchButton.East, false, false, true, true));
        [Test] public void East_Voted_WhileSearching_StillUnvotes() => Assert.AreEqual(DispatchAction.Unvote, new DispatchMenu().Press(DispatchButton.East, false, true, true, true));
        [Test] public void East_Voted_StartPassed_DoesNotUnvote() => Assert.AreEqual(DispatchAction.Leave, new DispatchMenu().Press(DispatchButton.East, false, false, true, true, true));
        [Test] public void East_Ready_Unreadies_NotUnvotes() => Assert.AreEqual(DispatchAction.Unready, new DispatchMenu().Press(DispatchButton.East, true, false, true, true));

        [Test]
        public void East_WhileSearching_Cancels()
        {
            DispatchMenu menu = new DispatchMenu();
            Assert.AreEqual(DispatchAction.CancelFind, menu.Press(DispatchButton.East, false, true), "idle");
            Assert.AreEqual(DispatchAction.CancelFind, menu.Press(DispatchButton.East, true, true), "ready");
        }

        [Test]
        public void Reset_ClosesTheSliders()
        {
            DispatchMenu menu = new DispatchMenu();
            menu.Press(DispatchButton.West, false);

            menu.Reset();

            Assert.IsFalse(menu.Open);
        }
    }
}
