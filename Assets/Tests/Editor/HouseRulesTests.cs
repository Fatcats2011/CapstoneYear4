using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// The match rules the host sets (HouseRules): normal is today's game, the wave length's factor, a public lobby
    /// always playing normal, the summary line, and settings.cfg's keys
    /// </summary>
    public class HouseRulesTests
    {
        [TearDown]
        public void TearDown()
        {
            HouseRules.Current = HouseRules.Normal;
        }

        // Playtest, 2026-12-12: "clears modifiers after game, that should stay unless changed"
        [Test]
        public void Picks_Persist_ThroughTheMatchTheLobbyAndTheNextLoad()
        {
            GameSettings settings = new GameSettings(5, 5, 1);
            HouseRules picked = new HouseRules(MatchLength.Long, false, false, false, GameMode.KingsCrown, 5, 150, false, 5,
                highGravity: true, bounce: BounceLevel.High, hardBots: true);
            picked.Into(settings);

            // The menus load again after a match (the lobby, a rematch, the next game): nothing is put back to normal
            HouseRules.LoadSaved(GameSettings.Parse(settings.ToText(), new GameSettings(5, 5, 1)));

            Assert.AreEqual(picked, HouseRules.Current);
            Assert.AreEqual(picked, HouseRules.Current.ForMatch(false), "and the next match plays them");
        }

        [Test]
        public void Modifiers_NameOnlyWhatDiffers_WithoutTheMode()
        {
            Assert.IsEmpty(new HouseRules(MatchLength.Normal, true, true, true, GameMode.GoldRush).Modifiers);
            CollectionAssert.AreEqual(new[] { "SPEED 150%", "LOW GRAVITY" },
                new HouseRules(MatchLength.Normal, true, true, true, GameMode.KingsCrown, 3, 150, true).Modifiers);
        }

        [Test]
        public void Normal_IsTodaysGame()
        {
            HouseRules normal = HouseRules.Normal;

            Assert.AreEqual(MatchLength.Normal, normal.Length);
            Assert.IsTrue(normal.Steals);
            Assert.IsTrue(normal.GoldenOrder);
            Assert.AreEqual(1f, normal.WaveFactor);
            Assert.AreEqual("", normal.Summary);
        }

        [TestCase(MatchLength.Short, 0.75f)]
        [TestCase(MatchLength.Normal, 1f)]
        [TestCase(MatchLength.Long, 1.5f)]
        public void WaveFactor_ByLength(MatchLength length, float factor)
        {
            Assert.AreEqual(factor, new HouseRules(length, true, true).WaveFactor);
        }

        [Test]
        public void APublicLobby_PlaysNormal()
        {
            HouseRules mine = new HouseRules(MatchLength.Short, false, false);

            Assert.AreEqual(HouseRules.Normal, mine.ForMatch(true));
            Assert.AreEqual(mine, mine.ForMatch(false));
        }

        [Test]
        public void Summary_NamesWhatsChanged()
        {
            Assert.AreEqual("SHORT · NO STEALS · NO GOLDEN ORDER", new HouseRules(MatchLength.Short, false, false).Summary);
            Assert.AreEqual("LONG", new HouseRules(MatchLength.Long, true, true).Summary);
        }

        [Test]
        public void Settings_LoadBack_AndOldFilesPlayNormal()
        {
            GameSettings saved = new GameSettings(3, 4, 1);
            saved.matchLength = (int)MatchLength.Long;
            saved.steals = 0;
            saved.goldenOrder = 0;

            GameSettings loaded = GameSettings.Parse(saved.ToText(), new GameSettings(5, 6, 1));
            Assert.AreEqual(new HouseRules(MatchLength.Long, false, false), HouseRules.From(loaded));

            GameSettings old = GameSettings.Parse("bgm=3", new GameSettings(5, 6, 1));
            Assert.AreEqual(HouseRules.Normal, HouseRules.From(old));
        }

        [Test]
        public void Bots_AreOnInNormal_AndSavedInSettings()
        {
            Assert.IsTrue(HouseRules.Normal.Bots);
            Assert.IsTrue(HouseRules.From(GameSettings.Parse("bgm=3", new GameSettings(5, 6, 1))).Bots);

            GameSettings saved = new GameSettings(3, 4, 1);
            saved.bots = 0;
            HouseRules loaded = HouseRules.From(GameSettings.Parse(saved.ToText(), new GameSettings(5, 6, 1)));

            Assert.IsFalse(loaded.Bots);
            Assert.AreEqual("NO BOTS", loaded.Summary);
        }

        [Test]
        public void BotsOff_AMatchPlaysItAnywayInAPublicLobby()
        {
            HouseRules noBots = new HouseRules(MatchLength.Normal, true, true, false);

            Assert.IsTrue(noBots.ForMatch(true).Bots);
            Assert.IsFalse(noBots.ForMatch(false).Bots);
        }

        [Test]
        public void Settings_AreClamped()
        {
            GameSettings loaded = GameSettings.Parse("length=9\nsteals=4\ngolden=-1", new GameSettings(5, 6, 1));

            Assert.AreEqual((int)MatchLength.Long, loaded.matchLength);
            Assert.AreEqual(1, loaded.steals);
            Assert.AreEqual(0, loaded.goldenOrder);
        }

        [Test]
        public void Normal_IsStandardWithDefaultMutators()
        {
            HouseRules normal = HouseRules.Normal;

            Assert.AreEqual(GameMode.Standard, normal.Mode);
            Assert.AreEqual(3, normal.Waves);
            Assert.AreEqual(100, normal.SpeedPercent);
            Assert.IsFalse(normal.LowGravity);
            Assert.AreEqual(3, normal.RoundMinutes);
            Assert.IsFalse(normal.IsExperimental);
            Assert.AreEqual(1f, normal.SpeedScale);
            Assert.AreEqual(1f, normal.GravityScale);
            Assert.IsFalse(normal.HighGravity);
            Assert.AreEqual(BounceLevel.Normal, normal.Bounce);
            Assert.AreEqual(3, normal.WavesPlayed);
        }

        static HouseRules With(GameMode mode = GameMode.Standard, int waves = 3, int speed = 100, bool lowGravity = false,
            int round = 3, bool steals = true, bool golden = true)
        {
            return new HouseRules(MatchLength.Normal, steals, golden, true, mode, waves, speed, lowGravity, round);
        }

        [Test]
        public void Equals_DiffersOnEachNewField()
        {
            HouseRules normal = HouseRules.Normal;

            Assert.AreEqual(normal, With());
            Assert.AreNotEqual(normal, With(mode: GameMode.GoldRush));
            Assert.AreNotEqual(normal, With(waves: 5));
            Assert.AreNotEqual(normal, With(speed: 150));
            Assert.AreNotEqual(normal, With(lowGravity: true));
            Assert.AreNotEqual(normal, With(round: 5));
        }

        [Test]
        public void HardBots_PackAndChooseTheDriver_AndAPublicLobbyPlaysNormal()
        {
            HouseRules hard = new HouseRules(MatchLength.Normal, true, true, hardBots: true);
            Assert.AreEqual(hard, HouseRules.Unpack(hard.Pack()));
            Assert.AreNotEqual(hard, HouseRules.Normal);
            Assert.IsFalse(hard.ForMatch(true).HardBots, "a public lobby");

            BotDriver.FollowRules();
            HouseRules before = HouseRules.Playing;
            HouseRules.Playing = hard;
            Assert.IsTrue(BotDriver.UsePlanner, "Hard: the look-ahead planner");
            HouseRules.Playing = HouseRules.Normal;
            Assert.IsFalse(BotDriver.UsePlanner, "Normal: the older driver");
            HouseRules.Playing = before;
        }

        [Test]
        public void PackUnpack_RoundTripsEveryField()
        {
            HouseRules odd = new HouseRules(MatchLength.Long, false, false, false, GameMode.HotPotato, 6, 200, true, 5);

            Assert.AreEqual(odd, HouseRules.Unpack(odd.Pack()));
            Assert.AreEqual(HouseRules.Normal, HouseRules.Unpack(HouseRules.Normal.Pack()));
        }

        [Test]
        public void Unpack_NonsenseFromAnotherMachine_BecomesTheNearestChoices()
        {
            HouseRules rules = HouseRules.Unpack(-1);

            Assert.AreEqual(GameMode.Standard, rules.Mode, "mode 7 isn't one");
            Assert.AreEqual(MatchLength.Normal, rules.Length, "length 3 isn't one");
            Assert.AreEqual(6, rules.Waves);
            Assert.AreEqual(200, rules.SpeedPercent);
            Assert.AreEqual(5, rules.RoundMinutes);
            Assert.AreEqual(1, HouseRules.Unpack(0).Waves);
        }

        [Test]
        public void FollowHost_PlaysTheHostsRules()
        {
            HouseRules host = new HouseRules(MatchLength.Normal, true, true, true, GameMode.Standard, 3, 50, true);
            try
            {
                HouseRules.FollowHost(host.Pack());

                Assert.AreEqual(host, HouseRules.Playing);
                Assert.AreEqual(0.5f, MatchPhysics.SpeedScale);
            }
            finally
            {
                HouseRules.Playing = HouseRules.Normal;
                MatchPhysics.Reset();
            }
        }

        [Test]
        public void StealsAndGolden_FollowTheModesTable()
        {
            Assert.IsTrue(With(GameMode.GoldRush, steals: false).StealsOn, "Gold Rush locks steals on");
            Assert.IsFalse(With(GameMode.Infection, steals: true).StealsOn, "Infection has no steals");
            Assert.IsFalse(With(steals: false).StealsOn);
            Assert.IsFalse(With(GameMode.KingsCrown).GoldenOn, "no golden round without deliveries");
            Assert.IsFalse(With(GameMode.GoldRush).GoldenOn, "only Standard has a golden round");
            Assert.IsTrue(With(GameMode.Standard).GoldenOn);
            Assert.IsFalse(With(golden: false).GoldenOn);
        }

        [Test]
        public void EffectiveMutators()
        {
            Assert.AreEqual(5, With(waves: 5).WavesPlayed);
            Assert.AreEqual(1.5f, With(speed: 150).SpeedScale);
            Assert.AreEqual(0.5f, With(lowGravity: true).GravityScale);
            Assert.IsTrue(With(speed: 75).IsExperimental);
            Assert.IsTrue(With(GameMode.GoldRush).IsExperimental);
            Assert.IsTrue(With(waves: 2).IsExperimental);
            Assert.IsFalse(With(round: 5).IsExperimental, "the round timer only matters in a new mode, which is already experimental");
        }

        [Test]
        public void ForMatch_PublicLobby_IsNormalEvenInAnotherMode()
        {
            Assert.AreEqual(HouseRules.Normal, With(GameMode.HotPotato, speed: 200, lowGravity: true).ForMatch(true));
        }

        [Test]
        public void Summary_ListsTheModeAndMutators()
        {
            Assert.AreEqual("SPEED 150% · LOW GRAVITY · 5 WAVES", With(waves: 5, speed: 150, lowGravity: true).Summary);
            Assert.AreEqual("GOLD RUSH", With(GameMode.GoldRush).Summary);
            Assert.AreEqual("KINGS CROWN · 5 MIN", With(GameMode.KingsCrown, waves: 5, round: 5).Summary,
                "waves don't show in a mode without them; the round timer does");
        }

        [Test]
        public void Settings_KeepTheNewFields_AndOldFilesGetDefaults()
        {
            GameSettings saved = new GameSettings(3, 4, 1);
            With(GameMode.Infection, 4, 125, true, 5).Into(saved);

            HouseRules loaded = HouseRules.From(GameSettings.Parse(saved.ToText(), new GameSettings(5, 6, 1)));
            Assert.AreEqual(With(GameMode.Infection, 4, 125, true, 5), loaded);

            HouseRules old = HouseRules.From(GameSettings.Parse("bgm=3\nlength=2", new GameSettings(5, 6, 1)));
            Assert.AreEqual(100, old.SpeedPercent, "an old file must not freeze everyone at 0%");
            Assert.AreEqual(3, old.Waves);
            Assert.AreEqual(GameMode.Standard, old.Mode);
        }

        [Test]
        public void Settings_NewFieldsAreClamped()
        {
            GameSettings loaded = GameSettings.Parse("mode=99\nwaves=0\nspeed=170\nlowgravity=7\nround=4", new GameSettings(5, 6, 1));
            HouseRules rules = HouseRules.From(loaded);

            Assert.AreEqual(GameMode.HotPotato, rules.Mode);
            Assert.AreEqual(1, rules.Waves);
            Assert.AreEqual(150, rules.SpeedPercent, "nearest speed choice");
            Assert.IsTrue(rules.LowGravity);
            Assert.AreEqual(3, rules.RoundMinutes, "nearest round choice (ties go down)");
        }

        // Playtest, 2026-12-12: "a high gravity modifier to go with low gravity", "a high and low Bounce"
        [Test]
        public void Gravity_LowNormalHigh_AreExclusive()
        {
            Assert.AreEqual(0.5f, With(lowGravity: true).GravityScale);
            Assert.AreEqual(1f, With().GravityScale);
            HouseRules high = new HouseRules(MatchLength.Normal, true, true, true, GameMode.Standard, 3, 100, false, 3, highGravity: true);
            Assert.AreEqual(HouseRules.HIGH_GRAVITY, high.GravityScale);
            Assert.AreEqual(1.6f, high.GravityScale);

            HouseRules both = new HouseRules(MatchLength.Normal, true, true, true, GameMode.Standard, 3, 100, true, 3, highGravity: true);
            Assert.IsTrue(both.LowGravity);
            Assert.IsFalse(both.HighGravity, "never both on");
        }

        [Test]
        public void HighGravityAndBounce_AreExperimental_AndNamedInTheSummary()
        {
            HouseRules rules = new HouseRules(MatchLength.Normal, true, true, true, GameMode.Standard, 3, 100, false, 3,
                highGravity: true, bounce: BounceLevel.Low);

            Assert.IsTrue(rules.IsExperimental);
            Assert.AreEqual("HIGH GRAVITY · LOW BOUNCE", rules.Summary);
            Assert.AreEqual("HIGH BOUNCE", new HouseRules(MatchLength.Normal, true, true, bounce: BounceLevel.High).Summary);
        }

        [TestCase(false, false, BounceLevel.Normal)]
        [TestCase(true, false, BounceLevel.Low)]
        [TestCase(false, true, BounceLevel.High)]
        public void GravityAndBounce_SurviveTheNetworkAndTheSettingsFile(bool low, bool high, BounceLevel bounce)
        {
            HouseRules rules = new HouseRules(MatchLength.Short, true, false, true, GameMode.KingsCrown, 3, 200, low, 5, high, bounce);

            Assert.AreEqual(rules, HouseRules.Unpack(rules.Pack()));
            GameSettings saved = new GameSettings(3, 4, 1);
            rules.Into(saved);
            Assert.AreEqual(rules, HouseRules.From(GameSettings.Parse(saved.ToText(), new GameSettings(5, 6, 1))));
        }

        [Test]
        public void TutorialOff_SurvivesTheSettingsFileAndTheNetwork_AndOldFilesKeepIt()
        {
            HouseRules rules = new HouseRules(MatchLength.Normal, true, true, tutorial: false);

            Assert.IsTrue(HouseRules.Normal.Tutorial, "on as designed");
            Assert.AreNotEqual(HouseRules.Normal, rules);
            Assert.AreEqual(rules, HouseRules.Unpack(rules.Pack()));
            GameSettings saved = new GameSettings(3, 4, 1);
            rules.Into(saved);
            Assert.AreEqual(rules, HouseRules.From(GameSettings.Parse(saved.ToText(), new GameSettings(5, 6, 1))));
            Assert.IsTrue(HouseRules.From(GameSettings.Parse("length=1", new GameSettings(5, 6, 1))).Tutorial);
        }

        [Test]
        public void TutorialOff_TheMatchSkipsIt()
        {
            HouseRules before = HouseRules.Current;
            try
            {
                HouseRules.Current = HouseRules.Normal;
                Assert.IsFalse(TutorialManager.Skipping);
                HouseRules.Current = new HouseRules(MatchLength.Normal, true, true, tutorial: false);
                Assert.IsTrue(TutorialManager.Skipping);
            }
            finally
            {
                HouseRules.Current = before;
            }
        }

        [Test]
        public void Unpack_AnImpossibleBounce_IsNormal()
        {
            int packed = HouseRules.Normal.Pack() | 3 << 25;
            Assert.AreEqual(BounceLevel.Normal, HouseRules.Unpack(packed).Bounce);
        }

        [Test]
        public void Settings_GravityAndBounceAreClamped()
        {
            HouseRules rules = HouseRules.From(GameSettings.Parse("highgravity=9\nbounce=7", new GameSettings(5, 6, 1)));
            Assert.IsTrue(rules.HighGravity);
            Assert.AreEqual(BounceLevel.High, rules.Bounce);
        }

        [Test]
        public void ForMatch_TheMatchUsesCurrent()
        {
            HouseRules.Current = new HouseRules(MatchLength.Short, true, false);

            Assert.IsFalse(HouseRules.Current.GoldenOrder);
        }
    }
}
