using NUnit.Framework;

namespace DoA.Tests
{
    public class BigDepositTests
    {
        [TestCase(0, 1)]
        [TestCase(1, 2)]
        [TestCase(2, 4)]
        [TestCase(3, 8)]
        public void Multiple_DoublesWithEachSteal(int steals, int multiple)
        {
            Assert.AreEqual(multiple, BigDeposit.Multiple(steals));
        }

        [TestCase(0, false)]
        [TestCase(1, false)] // x2
        [TestCase(2, true)]  // x4
        [TestCase(3, true)]
        public void IsBig_FromX4(int steals, bool big)
        {
            Assert.AreEqual(big, BigDeposit.IsBig(Constants.OrderValue.Hard, false, steals));
        }

        [Test]
        public void TheGoldenOrderAndTheLode_AreNeverBig()
        {
            Assert.IsFalse(BigDeposit.IsBig(Constants.OrderValue.Golden, false, 5));
            Assert.IsFalse(BigDeposit.IsBig(Constants.OrderValue.Easy, true, 5));
        }

        [Test]
        public void ChimePitch_RisesWithTheTier_UpToACap()
        {
            Assert.AreEqual(BigDeposit.CHIME_PITCH, BigDeposit.ChimePitch(2), 1e-5f);
            Assert.Greater(BigDeposit.ChimePitch(3), BigDeposit.ChimePitch(2));
            Assert.AreEqual(BigDeposit.CHIME_MAX_PITCH, BigDeposit.ChimePitch(40), 1e-5f);
        }

        [Test]
        public void Layers_TogetherAreQuieterThanOneNormalDeposit()
        {
            Assert.Less(BigDeposit.DEEP_VOLUME + BigDeposit.CHIME_VOLUME, 1f);
        }

        [Test]
        public void Heard_OnceForAMachine_NotWhenItsOnlyPlayerDeposited()
        {
            Assert.IsFalse(BigDeposit.Heard(0, new[] { 0 }), "its own deposit");
            Assert.IsTrue(BigDeposit.Heard(1, new[] { 0 }), "another player's");
            Assert.IsTrue(BigDeposit.Heard(0, new[] { 0, 1 }), "split screen: the other player here hears one player's");
            Assert.IsTrue(BigDeposit.Heard(3, new[] { 0, 1 }), "split screen: one sound for the machine, not one each");
            Assert.IsFalse(BigDeposit.Heard(0, new int[0]));
            Assert.IsFalse(BigDeposit.Heard(0, null));
        }
    }
}
