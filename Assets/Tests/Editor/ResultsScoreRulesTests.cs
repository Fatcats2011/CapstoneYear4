using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>What the results cards show per mode (ResultsScoreRules): the stat the mode is won on</summary>
    public class ResultsScoreRulesTests
    {
        [Test]
        public void ScoreText_DeliveryModes_AreMoney()
        {
            Assert.AreEqual("$350", ResultsScoreRules.ScoreText(GameMode.Standard, 350, 1));
            Assert.AreEqual("$350", ResultsScoreRules.ScoreText(GameMode.GoldRush, 350, 1));
        }

        [Test]
        public void ScoreText_KingsCrown_IsTheTimeHeld_NotMoney()
        {
            string text = ResultsScoreRules.ScoreText(GameMode.KingsCrown, 600, 1);
            Assert.AreEqual(DynamicNumberUI.TimerText(60f), text);
            Assert.IsFalse(text.Contains("$"));
        }

        [Test]
        public void ScoreText_HotPotato_IsThePlace()
        {
            string text = ResultsScoreRules.ScoreText(GameMode.HotPotato, 3, 1);
            Assert.AreEqual("1" + Loc.Get("hud.ordinal.1"), text);
            Assert.IsFalse(text.Contains("$"));
            Assert.AreEqual("4" + Loc.Get("hud.ordinal.other"), ResultsScoreRules.ScoreText(GameMode.HotPotato, 0, 4));
        }

        [Test]
        public void ScoreText_Infection_IsPoints_NotMoney()
        {
            string text = ResultsScoreRules.ScoreText(GameMode.Infection, 120, 1);
            Assert.AreEqual("120 PTS", text);
        }

        [Test]
        public void MoneyWon_OnlyWhereThereAreDeliveries()
        {
            Assert.IsTrue(ResultsScoreRules.MoneyWon(GameMode.Standard));
            Assert.IsTrue(ResultsScoreRules.MoneyWon(GameMode.GoldRush));
            Assert.IsFalse(ResultsScoreRules.MoneyWon(GameMode.KingsCrown));
            Assert.IsFalse(ResultsScoreRules.MoneyWon(GameMode.Infection));
            Assert.IsFalse(ResultsScoreRules.MoneyWon(GameMode.HotPotato));
        }
    }
}
