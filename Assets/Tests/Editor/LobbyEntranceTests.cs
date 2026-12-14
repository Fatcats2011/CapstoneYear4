using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DoA.Tests
{
    /// <summary>
    /// The entrance a ghost makes when the lobby opens from the title screen (Local Play's player select, Dispatch): the
    /// Materialise a joining player gets, once the screen can be seen, staggered by seat, and never twice
    /// </summary>
    public class LobbyEntranceTests
    {
        readonly TestObjects objects = new TestObjects();
        static bool shown;

        [SetUp]
        public void SetUp()
        {
            shown = true;
            PlayerEmotes.MatchOn = () => false;
            PlayerEmotes.LobbyOn = () => true;
            PlayerEmotes.LobbyShown = () => shown;
            PlayerEmotes.SeatReady = seat => null;
            PlayerInstantiate.instance = objects.Add<PlayerInstantiate>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (PlayerEmotes player in Object.FindObjectsOfType<PlayerEmotes>(true))
                player.OnDisable();
            PlayerEmotes.MatchOn = null;
            PlayerEmotes.LobbyOn = null;
            PlayerEmotes.LobbyShown = null;
            PlayerEmotes.SeatReady = null;
            PlayerInstantiate.instance = null;
            objects.DestroyAll();
        }

        PlayerEmotes NewPlayer(string name)
        {
            GameObject player = objects.NewGameObject(name);
            PlayerInstantiate.Instance.Roster.JoinLocal(player.AddComponent<PlayerInput>());
            GameObject control = new GameObject("Control");
            control.transform.SetParent(player.transform);
            OrderHandler handler = control.AddComponent<OrderHandler>();
            handler.ball = control.AddComponent<BallDriving>();
            handler.ball.grounded = true;
            PlayerEmotes emotes = PlayerEmotes.Attach(player);
            emotes.OnEnable();
            return emotes;
        }

        static void Run(PlayerEmotes player, float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.05f)
                player.Tick(0.05f);
        }

        [Test]
        public void Enters_OnlyFromTheTitleScreenToPlayerSelect()
        {
            Assert.IsTrue(LobbyEntranceRules.Enters(GameState.Menu, GameState.PlayerSelect));
            Assert.IsFalse(LobbyEntranceRules.Enters(GameState.Results, GameState.PlayerSelect), "after a match");
            Assert.IsFalse(LobbyEntranceRules.Enters(GameState.Default, GameState.PlayerSelect), "a lobby that opened with the game");
            Assert.IsFalse(LobbyEntranceRules.Enters(GameState.Menu, GameState.Options));
        }

        [Test]
        public void Delay_StaggersBySeat()
        {
            Assert.AreEqual(LobbyEntranceRules.LEAD, LobbyEntranceRules.Delay(0), 1e-5f);
            Assert.AreEqual(LobbyEntranceRules.LEAD, LobbyEntranceRules.Delay(-1), 1e-5f);
            Assert.AreEqual(LobbyEntranceRules.LEAD + 2 * LobbyEntranceRules.STAGGER, LobbyEntranceRules.Delay(2), 1e-5f);
        }

        [Test]
        public void Visible_DispatchWhenItsRoomIsRevealed_LocalPlayWhenItsFadeIsOver()
        {
            Assert.IsFalse(LobbyEntranceRules.Visible(true, false, 5f), "Dispatch's backdrop still covers the room");
            Assert.IsTrue(LobbyEntranceRules.Visible(true, true, 0f));
            Assert.IsFalse(LobbyEntranceRules.Visible(false, false, ScreenFade.SECONDS - 0.01f));
            Assert.IsTrue(LobbyEntranceRules.Visible(false, false, ScreenFade.SECONDS));
        }

        [Test]
        public void LobbyOpened_MaterialisesOnceTheLobbyCanBeSeen_ThenNotAgain()
        {
            PlayerEmotes player = NewPlayer("P1");
            player.Joined();
            shown = false;
            PlayerEmotes.LobbyOpened();
            Run(player, 3f);
            Assert.AreEqual(0, player.AskedFor(GhostAction.Materialise), "hidden behind the fade");
            shown = true;
            Run(player, 0.05f);
            Assert.AreEqual(0, player.AskedFor(GhostAction.Materialise), "after its lead");
            Run(player, 1f);
            Assert.AreEqual(1, player.AskedFor(GhostAction.Materialise));
            Run(player, 3f);
            Assert.AreEqual(1, player.AskedFor(GhostAction.Materialise), "the join it stood in for isn't played too");
        }

        [Test]
        public void LobbyOpened_EachSeatEntersInItsTurn()
        {
            PlayerEmotes first = NewPlayer("P1");
            PlayerEmotes second = NewPlayer("P2");
            first.SeatOverride = 0;
            second.SeatOverride = 1;
            PlayerEmotes.LobbyOpened();
            Run(first, LobbyEntranceRules.LEAD + 0.1f);
            Run(second, LobbyEntranceRules.LEAD + 0.1f);
            Assert.AreEqual(1, first.AskedFor(GhostAction.Materialise));
            Assert.AreEqual(0, second.AskedFor(GhostAction.Materialise), "a stagger later");
            Run(second, LobbyEntranceRules.STAGGER);
            Assert.AreEqual(1, second.AskedFor(GhostAction.Materialise));
        }

        [Test]
        public void LobbyOpened_ThenARealJoin_PlaysOnce()
        {
            PlayerEmotes player = NewPlayer("P1");
            PlayerEmotes.LobbyOpened();
            player.Joined();
            Run(player, 3f);
            Assert.AreEqual(1, player.AskedFor(GhostAction.Materialise));
        }

        [Test]
        public void LobbyOpened_LeftBeforeItPlayed_PlaysNothing()
        {
            PlayerEmotes player = NewPlayer("P1");
            shown = false;
            PlayerEmotes.LobbyOpened();
            Run(player, 0.5f);
            PlayerEmotes.LobbyOn = () => false;
            Run(player, 0.2f);
            PlayerEmotes.LobbyOn = () => true;
            shown = true;
            Run(player, 3f);
            Assert.AreEqual(0, player.AskedFor(GhostAction.Materialise), "back on the title screen it was dropped");
        }
    }
}
