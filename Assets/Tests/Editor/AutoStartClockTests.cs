using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// When an open lobby starts by itself (AutoStartClock), in server time: a full lobby or a passed vote starts the
    /// count, and it runs from then
    /// </summary>
    public class AutoStartClockTests
    {
        [Test] public void ThreeSeats_NoVotes_NoStart() { Assert.AreEqual(0, new AutoStartClock().StartAt(true, 3, 0, 10)); }

        [Test]
        public void FourSeats_StartsSixtyAfter()
        {
            var c = new AutoStartClock();
            Assert.AreEqual(70, c.StartAt(true, 4, 0, 10));
            Assert.AreEqual(70, c.StartAt(true, 4, 0, 30), "later frames don't move it");
        }

        [Test] public void VotePassed_StartsSixtyAfter() { Assert.AreEqual(65, new AutoStartClock().StartAt(true, 2, 2, 5)); }

        [Test] public void Closed_NoStart() { Assert.AreEqual(0, new AutoStartClock().StartAt(false, 4, 0, 10)); }

        [Test]
        public void Vote_LostMidCount_Stops()
        {
            var c = new AutoStartClock();
            c.StartAt(true, 3, 2, 0);
            Assert.AreEqual(0, c.StartAt(true, 3, 1, 20));
            Assert.AreEqual(90, c.StartAt(true, 3, 2, 30), "counts again from then");
        }

        [Test]
        public void FourthArrives_DuringVoteCount_KeepsTime()
        {
            var c = new AutoStartClock();
            c.StartAt(true, 3, 2, 0);
            c.Seated(9, 20);
            Assert.AreEqual(60, c.StartAt(true, 4, 2, 20));
        }

        [Test]
        public void Seated_FirstSeatOnly_SetsLastArrival()
        {
            var c = new AutoStartClock();
            c.Seated(1, 5);
            c.Seated(1, 50);
            Assert.AreEqual(5, c.LastArrivalAt);
            c.Seated(2, 60);
            Assert.AreEqual(60, c.LastArrivalAt);
        }

        [Test]
        public void Reset_ClearsLastArrival()
        {
            var c = new AutoStartClock();
            c.Seated(1, 5);
            c.Reset();
            Assert.IsNaN(c.LastArrivalAt, "nobody yet");
        }

        [Test]
        public void New_NobodyYet() => Assert.IsNaN(new AutoStartClock().LastArrivalAt);

        // The nudge's two minutes run from when the queue opened, not from an arrival before it (finding #6)
        [Test]
        public void QueueOpens_ResetsLastArrival()
        {
            var c = new AutoStartClock();
            c.Seated(1, 5);
            c.StartAt(false, 1, 0, 100);
            c.StartAt(true, 1, 0, 300); // Fill on
            Assert.AreEqual(300, c.LastArrivalAt);
            c.StartAt(true, 1, 0, 400);
            Assert.AreEqual(300, c.LastArrivalAt, "only the opening moves it");
        }

        // Back in the lobby after a match, the two minutes run from then
        [Test]
        public void BackFromAMatch_ResetsLastArrival()
        {
            var c = new AutoStartClock();
            c.StartAt(true, 2, 0, 10);
            c.Seated(2, 20);
            c.StartAt(false, 2, 0, 30); // the match
            c.StartAt(true, 2, 0, 900); // back in player select, still open
            Assert.AreEqual(900, c.LastArrivalAt);
        }

        [Test]
        public void LeavingPlayerSelect_DropsTheCount()
        {
            var c = new AutoStartClock();
            c.StartAt(true, 4, 0, 10);
            c.StartAt(false, 4, 0, 20); // the match
            Assert.AreEqual(560, c.StartAt(true, 4, 0, 500), "not from the earlier count");
        }

        [Test]
        public void Reset_DropsTheCount()
        {
            var c = new AutoStartClock();
            c.StartAt(true, 4, 0, 10);
            c.Reset();
            Assert.AreEqual(160, c.StartAt(true, 4, 0, 100));
        }
    }
}
