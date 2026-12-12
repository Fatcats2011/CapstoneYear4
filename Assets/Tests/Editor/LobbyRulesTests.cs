using NUnit.Framework;

namespace DoA.Tests
{
    public class LobbyRulesTests
    {
        [Test]
        public void Refusal_AFriendsLobby_ShowsAtMost32CharactersOfItsVersion_WithoutControlCharacters()
        {
            string evil = "9.9\nOnline: forged line" + new string('y', 40);

            string refusal = LobbyRules.Refusal(LobbyRules.GAME, evil + "/00000000000000aa", "1.0.0/00000000000000aa");

            StringAssert.DoesNotContain("\n", refusal);
            StringAssert.DoesNotContain(new string('y', 20), refusal);
            Assert.AreEqual("9.9Online: forged lineyyyyyyyyyy", LobbyRules.Shown(evil), "32 characters, the control character gone");
        }

        [Test]
        public void Shown_DropsLineSeparatorsDirectionOverridesAndZeroWidthCharacters()
        {
            Assert.AreEqual("abcdef", LobbyRules.Shown("a\u2028b\u2029c\u202Ed\u200Be\uFEFFf"));
        }

        [Test]
        public void Shown_APairStraddlingTheCut_IsNotSplit()
        {
            string shown = LobbyRules.Shown("ab\U0001F47Bcd", 3);

            Assert.AreEqual("ab", shown, "the pair doesn't fit, so neither half is kept");
        }

        [Test]
        public void Refusal_ThisGameAndBuild_LetsThePlayerIn()
        {
            Assert.IsNull(LobbyRules.Refusal("doa", "1.2", "1.2"));
        }

        [Test]
        public void Refusal_AnotherGamesLobby_IsTurnedDown()
        {
            Assert.AreEqual(LobbyRules.NOT_THIS_GAME, LobbyRules.Refusal("spacewar", "1.2", "1.2"));
        }

        [Test]
        public void Refusal_AnotherBuild_NamesBothVersions_LikeADirectJoin()
        {
            string refusal = LobbyRules.Refusal("doa", "1.1", "1.2");

            StringAssert.Contains("1.1", refusal);
            StringAssert.Contains("1.2", refusal);
            Assert.AreEqual(JoinRules.Refusal("1.1", "1.2", 0, GameState.Menu), refusal);
        }

        [Test]
        public void BuildTag_IsTheVersion_ThenTheNetcodeSetupInHex()
        {
            Assert.AreEqual("1.2/00000000000000ff", LobbyRules.BuildTag("1.2", 255));
            Assert.AreEqual("1.2", LobbyRules.VersionOf("1.2/00000000000000ff"));
        }

        [Test]
        public void VersionOf_ATagWithoutASetup_IsTheWholeTag()
        {
            Assert.AreEqual("1.2", LobbyRules.VersionOf("1.2"));
        }

        [Test]
        public void Refusal_SameVersion_AnotherNetcodeSetup_SaysAnotherBuild()
        {
            string refusal = LobbyRules.Refusal("doa", LobbyRules.BuildTag("1.2", 1), LobbyRules.BuildTag("1.2", 2));

            Assert.AreEqual(LobbyRules.OtherBuild("1.2"), refusal);
        }

        [Test]
        public void Refusal_AnotherVersion_NamesBothVersions_WithoutTheirSetups()
        {
            string refusal = LobbyRules.Refusal("doa", LobbyRules.BuildTag("1.1", 1), LobbyRules.BuildTag("1.2", 1));

            Assert.AreEqual(JoinRules.Refusal("1.1", "1.2", 0, GameState.Menu), refusal);
        }

        [Test]
        public void LobbyToJoin_SteamsConnectArgument_GivesTheLobby()
        {
            Assert.AreEqual(109775241021923456UL, LobbyRules.LobbyToJoin(new[] { "DoA.exe", "+connect_lobby", "109775241021923456" }));
        }

        [Test]
        public void LobbyToJoin_WithoutTheArgument_IsZero()
        {
            Assert.AreEqual(0UL, LobbyRules.LobbyToJoin(new[] { "DoA.exe" }));
            Assert.AreEqual(0UL, LobbyRules.LobbyToJoin(null));
        }

        [Test]
        public void LobbyToJoin_NoNumberAfterIt_IsZero()
        {
            Assert.AreEqual(0UL, LobbyRules.LobbyToJoin(new[] { "DoA.exe", "+connect_lobby", "abc" }));
            Assert.AreEqual(0UL, LobbyRules.LobbyToJoin(new[] { "DoA.exe", "+connect_lobby" }));
        }

        [TestCase(GameState.Menu)]
        [TestCase(GameState.PlayerSelect)]
        [TestCase(GameState.Options)]
        [TestCase(GameState.Credits)]
        public void Busy_InTheMenus_IsFree(GameState state)
        {
            Assert.IsNull(LobbyRules.Busy(state, false));
        }

        [TestCase(GameState.Loading)]
        [TestCase(GameState.MainLoop)]
        [TestCase(GameState.Results)]
        [TestCase(GameState.Paused)]
        public void Busy_InAMatch_SaysFinishItFirst(GameState state)
        {
            Assert.AreEqual(LobbyRules.BUSY, LobbyRules.Busy(state, false));
        }

        [Test]
        public void Busy_SeveralPlayersHere_IsFree()
        {
            // Phase 3J: everyone here plays online (the host turns away those it has no seat for)
            Assert.IsNull(LobbyRules.Busy(GameState.PlayerSelect, false));
        }

        [Test]
        public void Busy_AlreadyOnline_SaysLeaveFirst()
        {
            Assert.AreEqual(LobbyRules.ALREADY_ONLINE, LobbyRules.Busy(GameState.MainLoop, true));
        }

        // Playtest, 2026-12-11: an invite was always refused while the player sat in their own lobby
        [Test]
        public void Busy_HostingAloneInTheMenus_IsFree()
        {
            Assert.IsNull(LobbyRules.Busy(GameState.PlayerSelect, true, true, 0), "a lone host moves into the friend's lobby");
        }

        [Test]
        public void Busy_HostingWithOthers_SaysLeaveYourLobbyFirst()
        {
            Assert.AreEqual(LobbyRules.LEAVE_LOBBY_FIRST, LobbyRules.Busy(GameState.PlayerSelect, true, true, 1));
        }

        [Test]
        public void Busy_HostingInAMatch_StillAlreadyOnline()
        {
            Assert.AreEqual(LobbyRules.ALREADY_ONLINE, LobbyRules.Busy(GameState.MainLoop, true, true, 0));
        }

        [Test]
        public void Busy_InAFriendsLobby_StillAlreadyOnline()
        {
            Assert.AreEqual(LobbyRules.ALREADY_ONLINE, LobbyRules.Busy(GameState.PlayerSelect, true, false, 0), "a client isn't moved out of its friend's lobby");
        }

        [Test]
        public void Busy_Offline_AsBefore()
        {
            Assert.IsNull(LobbyRules.Busy(GameState.Menu, false, false, 0));
            Assert.AreEqual(LobbyRules.BUSY, LobbyRules.Busy(GameState.MainLoop, false, false, 0));
        }

        [Test]
        public void VersionOf_NoTag_IsEmpty()
        {
            Assert.AreEqual("", LobbyRules.VersionOf(null), "Steam gives \"\" for a missing key, but nothing should throw here");
        }
    }
}
