using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>What the loading pages say (LoadingContent) and which rules a loading client reads (LoadingRules)</summary>
    public class LoadingContentTests
    {
        static HouseRules RulesOf(GameMode mode, bool steals = true, bool golden = true)
        {
            return new HouseRules(MatchLength.Normal, steals, golden, mode: mode);
        }

        static IEnumerable<LoadingLine> Lines(LoadingPage page)
        {
            yield return page.Win;
            foreach (LoadingLine line in page.Tiles)
                yield return line;
            foreach (LoadingLine line in page.Tips)
                yield return line;
        }

        static string English(string key)
        {
            return StringsCsv.Load().Get(key, "en");
        }

        [Test]
        public void PreMatch_EveryPlayableMode_HasAWinLineThreeTilesAndThreeTips()
        {
            foreach (GameMode mode in GameModes.Playable)
            {
                LoadingPage page = LoadingContent.PreMatch(RulesOf(mode));
                Assert.AreEqual(GameModes.Key(mode), page.TitleKey, mode.ToString());
                Assert.IsNotEmpty(page.Win.Key, mode.ToString());
                Assert.AreEqual(3, page.Tiles.Length, mode.ToString());
                Assert.GreaterOrEqual(page.Tips.Length, LoadingContent.MIN_TIPS, mode.ToString());
                Assert.IsFalse(page.LeaderboardOnly);
            }
        }

        [Test]
        public void PreMatch_StandardWithStealsOff_SaysNothingAboutStealing()
        {
            LoadingPage page = LoadingContent.PreMatch(RulesOf(GameMode.Standard, steals: false));

            Assert.AreEqual("loading.tile.standard.nosteals", page.Tiles[2].Key);
            foreach (LoadingLine line in Lines(page))
                StringAssert.DoesNotContain("STEAL", English(line.Key), line.Key);
            Assert.GreaterOrEqual(page.Tips.Length, LoadingContent.MIN_TIPS);
        }

        [Test]
        public void PreMatch_StandardWithStealsOn_ExplainsTheSteal()
        {
            LoadingPage page = LoadingContent.PreMatch(RulesOf(GameMode.Standard));

            Assert.AreEqual("loading.tile.standard.3", page.Tiles[2].Key);
            Assert.IsTrue(System.Array.Exists(page.Tips, t => t.Key == "loading.tip.standard.1"));
        }

        [Test]
        public void PreMatch_GoldRush_FillsTheRushHourSeconds()
        {
            LoadingPage page = LoadingContent.PreMatch(RulesOf(GameMode.GoldRush));

            Assert.AreEqual((int)GoldRushRules.RUSH_HOUR_SECONDS, page.Tiles[2].Args[0]);
            StringAssert.Contains("30", string.Format(English(page.Tiles[2].Key), page.Tiles[2].Args));
        }

        [Test]
        public void PreMatch_Normal_HasNoBadges()
        {
            Assert.AreEqual(0, LoadingContent.PreMatch(HouseRules.Normal).Badges.Count);
        }

        [Test]
        public void PreMatch_ChangedRules_BadgesAreTheLobbyCardsModifiers()
        {
            HouseRules rules = new HouseRules(MatchLength.Short, false, true, mode: GameMode.GoldRush, speedPercent: 150);

            CollectionAssert.AreEqual(rules.Modifiers, LoadingContent.PreMatch(rules).Badges);
            Assert.Greater(rules.Modifiers.Count, 0);
        }

        [Test]
        public void PreMatch_EveryNumberedLine_HasItsSlotFilled()
        {
            foreach (GameMode mode in GameModes.Playable)
                foreach (LoadingLine line in Lines(LoadingContent.PreMatch(RulesOf(mode))))
                    if (line.Args.Length > 0)
                        StringAssert.DoesNotContain("{", line.Text, line.Key);
        }

        [Test]
        public void Golden_WithGoldenOn_HasThreeTilesAndGoldenTips()
        {
            LoadingPage page = LoadingContent.Golden(RulesOf(GameMode.Standard));

            Assert.AreEqual("rules.golden", page.TitleKey);
            Assert.IsEmpty(page.Win.Key ?? "");
            Assert.AreEqual(3, page.Tiles.Length);
            Assert.GreaterOrEqual(page.Tips.Length, LoadingContent.MIN_TIPS);
            Assert.IsTrue(System.Array.TrueForAll(page.Tips, t => t.Key.StartsWith("loading.tip.golden.")));
            Assert.IsFalse(page.LeaderboardOnly);
        }

        [Test]
        public void Golden_WithStealsOff_SaysNothingAboutStealing()
        {
            LoadingPage page = LoadingContent.Golden(RulesOf(GameMode.Standard, steals: false));

            Assert.AreEqual(3, page.Tiles.Length);
            Assert.AreEqual("loading.golden.tile.nosteals", page.Tiles[2].Key);
            foreach (LoadingLine line in Lines(page))
                if (!line.IsEmpty)
                    StringAssert.DoesNotContain("STEAL", English(line.Key), line.Key);
            Assert.GreaterOrEqual(page.Tips.Length, LoadingContent.MIN_TIPS);
        }

        [Test]
        public void Golden_WithGoldenOff_IsLeaderboardOnly()
        {
            LoadingPage page = LoadingContent.Golden(RulesOf(GameMode.Standard, golden: false));

            Assert.AreEqual(0, page.Tiles.Length);
            Assert.IsTrue(page.LeaderboardOnly);
            Assert.GreaterOrEqual(page.Tips.Length, LoadingContent.MIN_TIPS);
        }

        [Test]
        public void Golden_Title_IsGoldenOrderOnlyWhenThereIsAGoldenRound()
        {
            Assert.AreEqual("rules.golden", LoadingContent.Golden(RulesOf(GameMode.Standard)).TitleKey);
            Assert.AreEqual("word.results", LoadingContent.Golden(RulesOf(GameMode.Standard, golden: false)).TitleKey);
            Assert.AreEqual("word.results", LoadingContent.Golden(RulesOf(GameMode.Infection)).TitleKey);
        }

        [Test]
        public void Golden_ATimedMode_IsLeaderboardOnly()
        {
            Assert.IsTrue(LoadingContent.Golden(RulesOf(GameMode.KingsCrown)).LeaderboardOnly);
        }

        [Test]
        public void EveryKeyThePagesUse_IsInTheStrings()
        {
            StringsCsv csv = StringsCsv.Load();
            List<string> keys = new List<string>(LoadingContent.GeneralTips)
            {
                "loading.tip.prefix", "loading.ready.count", "loading.cpu", "loading.keyboard",
            };
            foreach (GameMode mode in GameModes.Playable)
            {
                keys.AddRange(Keys(LoadingContent.PreMatch(RulesOf(mode))));
                keys.AddRange(Keys(LoadingContent.PreMatch(RulesOf(mode, steals: false))));
                keys.AddRange(Keys(LoadingContent.Golden(RulesOf(mode))));
                keys.AddRange(Keys(LoadingContent.Golden(RulesOf(mode, steals: false))));
                keys.AddRange(Keys(LoadingContent.Golden(RulesOf(mode, golden: false))));
            }

            foreach (string key in keys)
                Assert.IsNotNull(csv.Get(key, "en"), key);
        }

        static IEnumerable<string> Keys(LoadingPage page)
        {
            yield return page.TitleKey;
            foreach (LoadingLine line in Lines(page))
                if (!string.IsNullOrEmpty(line.Key))
                    yield return line.Key;
        }

        [Test]
        public void ForPreMatch_AClient_PlaysTheHostsSharedRules()
        {
            HouseRules goldRush = RulesOf(GameMode.GoldRush);

            HouseRules rules = LoadingRules.ForPreMatch(true, goldRush.Pack(), HouseRules.Normal, false);

            Assert.AreEqual(GameMode.GoldRush, rules.Mode);
        }

        [Test]
        public void ForPreMatch_AClientWithNothingSharedYet_FallsBackToCurrent()
        {
            HouseRules rules = LoadingRules.ForPreMatch(true, null, RulesOf(GameMode.Infection), false);

            Assert.AreEqual(GameMode.Infection, rules.Mode);
        }

        [Test]
        public void ForPreMatch_TheHostOrOffline_PlaysItsOwnRules_NotAStaleShare()
        {
            HouseRules rules = LoadingRules.ForPreMatch(false, RulesOf(GameMode.GoldRush).Pack(), RulesOf(GameMode.HotPotato), false);

            Assert.AreEqual(GameMode.HotPotato, rules.Mode);
        }

        [Test]
        public void ForPreMatch_APublicLobby_IsNormal()
        {
            HouseRules rules = LoadingRules.ForPreMatch(false, null, RulesOf(GameMode.GoldRush), true);

            Assert.AreEqual(HouseRules.Normal.Pack(), rules.Pack());
        }
    }
}
