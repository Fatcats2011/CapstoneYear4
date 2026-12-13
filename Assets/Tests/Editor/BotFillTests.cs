using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>How many bots an online match starts with: the empty seats, unless the Bots rule is off</summary>
    public class BotFillTests
    {
        [TestCase(1, 3)]
        [TestCase(2, 2)]
        [TestCase(3, 1)]
        [TestCase(4, 0)]
        public void EmptySeats_FillUpToFour(int seated, int bots)
        {
            Assert.AreEqual(bots, BotFill.Needed(seated, true));
        }

        [TestCase(1)]
        [TestCase(3)]
        public void BotsOff_NoneAreAdded(int seated)
        {
            Assert.AreEqual(0, BotFill.Needed(seated, false));
        }

        // A match started from a matchmaking queue plays short-handed: no CPU drivers (design call 5, finding #4)
        [TestCase(true, true, false, true)]
        [TestCase(true, true, true, false)]
        [TestCase(true, false, false, false)]
        [TestCase(false, true, false, false)]
        public void On_OnlyOutsideAQueue(bool sessionFills, bool rulesBots, bool queue, bool on)
        {
            Assert.AreEqual(on, BotFill.On(sessionFills, rulesBots, queue));
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(7)]
        public void NoPlayersOrTooMany_NoneAreAdded(int seated)
        {
            Assert.AreEqual(0, BotFill.Needed(seated, true));
        }

        // A public lobby plays with people only, so it never counts down to a match with one person (the other left after
        // the queue's countdown readied everyone). Private lobbies and local play are unchanged: one person starts, bots fill
        [TestCase(2, 2, 2, true, true)]
        [TestCase(1, 1, 1, true, false)]
        [TestCase(1, 2, 2, true, false)]
        [TestCase(1, 1, 1, false, true)]
        [TestCase(4, 4, 1, false, true)]
        [TestCase(2, 4, 2, true, false)]
        [TestCase(0, 0, 0, false, false)]
        [TestCase(0, 0, 0, true, false)]
        public void MayStart_AllReady_ANeedsTwoPeopleInAPublicLobby(int ready, int seated, int people, bool queue, bool may)
        {
            Assert.AreEqual(may, BotFill.MayStart(ready, seated, people, queue));
        }

        // A rematch tops up from the seats still taken: bots kept from the match count as seated, so none double up
        [TestCase(3, 1)]
        [TestCase(4, 0)]
        [TestCase(2, 2)]
        public void Rematch_TopsUpFromTheSeatsStillTaken(int seatedWithBots, int added)
        {
            Assert.AreEqual(added, BotFill.Needed(seatedWithBots, true));
        }
    }
}
