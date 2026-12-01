using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// A CPU driver's skill (BotSkill): read from the score gap to the best human, and what it scales (cornering speed, boost pacing)
    /// </summary>
    public class BotSkillTests
    {
        [Test]
        public void For_NoHuman_IsBase()
        {
            Assert.AreEqual(BotSkill.BASE, BotSkill.For(0, 0, false), 1e-4f);
        }

        [Test]
        public void For_Level_IsBase()
        {
            Assert.AreEqual(BotSkill.BASE, BotSkill.For(100, 100, true), 1e-4f);
        }

        [Test]
        public void For_FarAhead_IsLow()
        {
            Assert.AreEqual(0.6f, BotSkill.For(300, 100, true), 1e-4f);
        }

        [Test]
        public void For_FarBehind_IsHigh()
        {
            Assert.AreEqual(0.95f, BotSkill.For(0, 400, true), 1e-4f);
        }

        [Test]
        public void For_HalfGapBehind_IsBetween()
        {
            Assert.AreEqual(0.85f, BotSkill.For(0, 100, true), 1e-4f);
        }

        [Test]
        public void CornerSpeed_RisesWithSkill()
        {
            Assert.AreEqual(15f, BotSkill.CornerSpeed(0f), 1e-4f);
            Assert.AreEqual(24f, BotSkill.CornerSpeed(1f), 1e-4f);
        }

        [Test]
        public void BoostEvery_LowSkillWaitsLonger()
        {
            Assert.Greater(BotSkill.BoostEvery(10f, 0f), BotSkill.BoostEvery(10f, 1f));
            Assert.AreEqual(16f, BotSkill.BoostEvery(10f, 0f), 1e-4f);
            Assert.AreEqual(10f, BotSkill.BoostEvery(10f, 1f), 1e-4f);
        }
    }
}
