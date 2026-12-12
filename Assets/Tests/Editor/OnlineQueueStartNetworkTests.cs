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
    /// A match from a public lobby (the matchmaking queue) never starts with one person: no bots fill it. On this computer
    /// (127.0.0.1) with a fake Steam; the other machine is a session without the game. A private lobby counts down alone as
    /// ever (its bots fill the seats). No lambda captures a local: after EnterPlayMode even assigning one throws
    /// </summary>
    public class OnlineQueueStartNetworkTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const string THIS_COMPUTER = "127.0.0.1";
        const ushort PORT = 7838;
        const float WAIT = 15f;

        const double AUTO_START = 2; // MatchRules.AutoStartSecondsOverride, for these tests
        const float SLACK = 3f;

        static OnlineSession friend;

        [SetUp]
        public void SetUp()
        {
            MatchRules.AutoStartSecondsOverride = AUTO_START;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            MatchRules.AutoStartSecondsOverride = 0;
            OnlineRules.OnePlayerPerMachine = true;
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            GameAuthority.Role = NetworkRole.Offline;
            SceneFlow.Current = null;
            friend = null;
        }

        // One player here hosts a lobby (open to anyone, or friends only), and a friend's machine joins it into seat 2
        static IEnumerator HostWithAFriend(bool open, LogCollector log)
        {
            float deadline = Time.realtimeSinceStartup + 60;
            while (OnlinePlay.Instance == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.Roster.LocalCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            GameManager.Instance.SetGameState(GameState.PlayerSelect);

            FakeLobbyService lobbies = new FakeLobbyService { AutoAnswer = true };
            OnlinePlay.Instance.UseDirect(lobbies, THIS_COMPUTER, PORT);
            MainMenu.Instance.Choose(TitleEntry.Online);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(GameAuthority.Role == NetworkRole.Host && PlayerInstantiate.Instance.UnseatedLocalCount == 0
                && OnlinePlay.Instance.Session.Players.Count == 1) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(NetworkRole.Host, GameAuthority.Role, "Online Play hosts");
            OnlinePlay.Instance.Lobby.SetFill(open);
            Assert.AreEqual(open, OrderManager.PublicLobby(), "the lobby is " + (open ? "public" : "private"));

            friend = OnlineSession.Create(Application.version);
            Assert.IsTrue(friend.JoinDirect(THIS_COMPUTER, PORT), "the friend joins");
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && PlayerInstantiate.Instance.PlayerCount == 2 && friend.Match != null && PlayerInSeat(friend, 1) != null)
                && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(Slot(1), "the friend takes seat 2");
        }

        // The friend's machine leaves, and this one has dropped its player
        static IEnumerator FriendLeaves(LogCollector log)
        {
            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            friend.Leave();
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (Slot(1) != null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNull(Slot(1), "their seat is free again");
        }

        [UnityTest]
        public IEnumerator PublicLobby_TheOtherLeavesDuringTheReadyCountdown_NoMatchStartsAlone()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostWithAFriend(true, log);
            PlayerInstantiate players = PlayerInstantiate.Instance;

            // Both ready: the countdown runs
            players.ReadyUp(0);
            Assert.IsNull(players.readyUpCountdown, "the friend isn't ready yet");
            players.SetRemoteReady(1, true);
            Assert.IsNotNull(players.readyUpCountdown, "two people, both ready: the countdown runs");

            yield return FriendLeaves(log);

            Assert.IsNull(players.readyUpCountdown, "one person left: the countdown is called off");
            Assert.IsFalse(players.IsReady(0), "back to waiting, unready");
            yield return Wait(4f);
            Assert.AreEqual(GameState.PlayerSelect, State(), "no match started");
            Assert.IsNull(players.readyUpCountdown);

            // Alone in a public lobby, readying up starts nothing
            players.ReadyUp(0);
            Assert.IsNull(players.readyUpCountdown, "one person is no match from a public lobby");

            OnlinePlay.Instance.Session.Leave();
            yield return null;
            log.Dispose();
        }

        // The queue's start is dropped with the countdown: a newcomer's vote starts a fresh count, and the host's player is
        // readied for it again (readiedFor and the rest were reset)
        [UnityTest]
        public IEnumerator PublicLobby_TheOtherLeavesInTheCountdown_AThirdJoinsAndAFreshStartReadiesAgain()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostWithAFriend(true, log);
            PlayerInstantiate players = PlayerInstantiate.Instance;
            OnlineMatch match = OnlinePlay.Instance.Session.Match;
            MenuInteractions hostMenu = players.Roster[0].Input.GetComponent<PlayerUIHandler>().menuInteractions;

            // Both vote: the start runs out, the host is readied, then the friend, and the ready countdown runs
            hostMenu.ToggleVote();
            PlayerInSeat(friend, 1).ShareVote(true);
            float deadline = Time.realtimeSinceStartup + (float)(AUTO_START + MatchRules.FORCE_GRACE) + SLACK;
            while (players.readyUpCountdown == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(players.readyUpCountdown, "the ready countdown runs");
            double firstStart = match.AutoStartAt;
            Assert.AreNotEqual(0.0, firstStart, "the queue's start is set");

            // The friend leaves in the countdown: back to waiting, and the start is dropped
            yield return FriendLeaves(log);
            Assert.IsNull(players.readyUpCountdown, "the countdown is called off");
            Assert.IsFalse(players.IsReady(0), "unready");
            deadline = Time.realtimeSinceStartup + 2f;
            while (match.AutoStartAt != 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(0.0, match.AutoStartAt, "no start set below two people");

            // A third machine joins and votes with the host (whose vote stands): a fresh count, and the host is readied again
            friend = OnlineSession.Create(Application.version);
            Assert.IsTrue(friend.JoinDirect(THIS_COMPUTER, PORT), "the newcomer joins");
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && friend.Match != null && PlayerInSeat(friend, 1) != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(Slot(1), "the newcomer sits down");
            if (!hostMenu.Voted)
                hostMenu.ToggleVote();
            PlayerInSeat(friend, 1).ShareVote(true);
            deadline = Time.realtimeSinceStartup + WAIT;
            while ((match.AutoStartAt == 0 || match.AutoStartAt == firstStart) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreNotEqual(0.0, match.AutoStartAt, "a fresh start is set");
            Assert.AreNotEqual(firstStart, match.AutoStartAt, "not the old one");

            deadline = Time.realtimeSinceStartup + (float)AUTO_START + SLACK;
            while (!players.IsReady(0) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(players.IsReady(0), "the host's player is readied for the fresh start");

            log.Dispose();
            OnlinePlay.Instance.Session.Leave();
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrivateLobby_TheOtherLeavesDuringTheReadyCountdown_TheCountdownGoesOn()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostWithAFriend(false, log);
            PlayerInstantiate players = PlayerInstantiate.Instance;

            players.ReadyUp(0);
            players.SetRemoteReady(1, true);
            Assert.IsNotNull(players.readyUpCountdown, "the countdown runs");

            yield return FriendLeaves(log);

            Assert.IsNotNull(players.readyUpCountdown, "a private lobby starts with whoever is left (its bots fill the seats)");
            Assert.IsTrue(players.IsReady(0));

            OnlinePlay.Instance.Session.Leave();
            yield return null;
            log.Dispose();
        }
    }
}
