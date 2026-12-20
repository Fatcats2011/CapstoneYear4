using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// Local CPU drivers, for real (playtest, 2026-12-11: "bots are always off in local even if they select them to be
    /// on"): one player starts a local match with the Bots rule on and the three empty seats fill with CPU drivers, which
    /// have no view, start apart in the city, stay three through a rematch and go back in the menus. With Bots off nobody
    /// is added. They load the game scene: a minute or two each. No lambda captures a local after EnterPlayMode
    /// </summary>
    public class LocalBotsPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const float LOADING = 120f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
        }

        // One player, the rules' Bots as given, into a match the quick way (a rematch skips the loading screen's A and the
        // tutorial)
        static IEnumerator IntoMatch(bool botsOn)
        {
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;

            HouseRules.Current = new HouseRules(MatchLength.Short, true, true, botsOn);
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            SceneFlow.Current.Rematch();

            // Where each scooter starts, the frame the match scene placed them (the bots set off once the round is on)
            deadline = Time.realtimeSinceStartup + LOADING;
            while ((State() == GameState.Loading || State() == GameState.PlayerSelect) && Time.realtimeSinceStartup < deadline)
                yield return null;
            starts = new Vector3[Constants.MAX_PLAYERS];
            for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
                starts[seat] = Slot(seat) != null ? ScooterIn(seat).transform.position : Vector3.zero;
            yield return UntilBegin();
        }

        static Vector3[] starts; // static: no lambda may capture a local after EnterPlayMode

        static IEnumerator UntilBegin()
        {
            float deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        static void AssertThreeBots(string when)
        {
            PlayerInstantiate players = PlayerInstantiate.Instance;
            Assert.AreEqual(4, players.PlayerCount, when + ": four seats are taken");
            Assert.AreEqual(3, players.BotCount, when + ": three of them are CPU drivers");
            Assert.AreEqual(1, players.Roster.LocalCount, when + ": one player here");
            Assert.IsTrue(players.Roster[0].IsLocal && !players.Roster[0].IsBot, when + ": the player keeps seat 1");
            for (int seat = 1; seat < Constants.MAX_PLAYERS; seat++)
            {
                PlayerSlot slot = players.Roster[seat];
                Assert.IsNotNull(slot, when + ": seat " + (seat + 1) + " is filled");
                Assert.IsTrue(slot.IsBot, when + ": seat " + (seat + 1) + " is a CPU driver");
                Assert.IsFalse(slot.IsLocal, when + ": a CPU driver has no view");
                BallDriving driving = slot.Player.GetComponentInChildren<BallDriving>(true);
                Assert.IsInstanceOf<BotDriver>(driving.DriveInput, when + ": a bot is at its wheel");
                Assert.IsNotNull(LocalBots.NameOf(seat), when + ": it has a name");
                Assert.AreNotEqual(PlayerNames.Fallback(seat), Scoreboard.ShownName(seat), when + ": the board shows its name");
            }
        }

        [UnityTest]
        public IEnumerator BotsOn_OnePlayer_TheThreeEmptySeatsFillWithCpuDrivers_UntilTheMenus()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode(); // only a test itself may yield this
            yield return IntoMatch(true);
            Assert.AreEqual(GameState.Begin, State(), "in the match");

            AssertThreeBots("the match");

            // Split-screen is the people's: the one player keeps the whole screen
            Camera view = PlayerInstantiate.Instance.Roster[0].Input.camera;
            Assert.AreEqual(SplitScreenLayout.CalculateRects(1)[0], view.rect, "one view, the whole screen");

            // Nobody starts on anybody's head (playtest, 2026-12-11): every scooter apart
            for (int a = 0; a < Constants.MAX_PLAYERS; a++)
            {
                for (int b = a + 1; b < Constants.MAX_PLAYERS; b++)
                    Assert.Greater(Vector3.Distance(starts[a], starts[b]), 5f, "seats " + (a + 1) + " and " + (b + 1) + " start apart: " + starts[a] + " and " + starts[b]);
            }

            // A rematch keeps them: still three, none added on top
            SceneFlow.Current.Rematch();
            yield return null;
            yield return UntilBegin();
            Assert.AreEqual(GameState.Begin, State(), "in the rematch");
            AssertThreeBots("the rematch");

            // Back to the menus: the CPU drivers go, and their seats are free
            // (as a local match's results go: straight to the lobby, not the title screen)
            MainMenu.OpenOnLobby = true;
            SceneFlow.Current.ReturnToMenu();
            float deadline = Time.realtimeSinceStartup + 60;
            while (!LobbyRules.InTheMenus(State()) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return Wait(1f);
            Assert.AreEqual(GameState.PlayerSelect, State(), "back in the lobby");
            Assert.IsTrue(MainMenu.Instance.PlayerSelectCanvas.enabled, "which shows");
            Assert.IsFalse(MainMenu.OpenOnLobby, "this once");
            Assert.AreEqual(0, PlayerInstantiate.Instance.BotCount, "the CPU drivers left");
            Assert.AreEqual(1, PlayerInstantiate.Instance.PlayerCount, "the player stays");
            Assert.IsNull(PlayerInstantiate.Instance.Roster[1], "seat 2 is empty again");
            Assert.IsNull(LocalBots.NameOf(1), "its name went with it");
        }

        [UnityTest]
        public IEnumerator BotsOff_OnePlayer_NobodyIsAdded()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode(); // only a test itself may yield this
            yield return IntoMatch(false);
            Assert.AreEqual(GameState.Begin, State(), "in the match");

            Assert.AreEqual(1, PlayerInstantiate.Instance.PlayerCount, "only the player");
            Assert.AreEqual(0, PlayerInstantiate.Instance.BotCount);
            Assert.IsNull(PlayerInstantiate.Instance.Roster[1], "seat 2 stays empty");
        }
    }
}
