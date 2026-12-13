using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// Hosts and clients on this computer (127.0.0.1), in one empty Play Mode scene: the host spawns the match and one
    /// OnlinePlayer per machine in its seat, players' choices reach the other machines, the host's states reach clients in
    /// order, and a player who leaves takes their OnlinePlayer with them. Each test enters Play Mode (a few seconds).
    /// The auto-start tests host from the real menu scene (OnlinePlay with a fake Steam) and take about 15 s each.
    /// No lambda here captures a local: after EnterPlayMode even assigning a captured local throws
    /// </summary>
    public class OnlinePlayersNetworkTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const string THIS_COMPUTER = "127.0.0.1";
        const ushort PORT = 7792;
        const ushort PORT_NAME = 7818;
        const ushort PORT_AUTO_START = 7821;
        const ushort PORT_SEAT_AFTER_FORCE = 7822;
        const ushort PORT_STEAM_ID = 7823;
        const float WAIT = 10f;
        const double AUTO_START = 2; // MatchRules.AutoStartSecondsOverride, for these tests
        const float COUNTDOWN = 3f; // Dispatch's countdown once everyone is ready (PlayerInstantiate)
        const float SLACK = 3f;

        /// <summary>
        /// Remembers the match scenes the host asked a client to load
        /// </summary>
        class LoadRecorder
        {
            public readonly List<MatchScene> Loads = new List<MatchScene>();

            public LoadRecorder(OnlineMatch match)
            {
                match.LoadRequested += OnLoad;
            }

            void OnLoad(MatchScene scene)
            {
                Loads.Add(scene);
            }
        }

        /// <summary>
        /// Remembers the states a client heard from the host
        /// </summary>
        class StateRecorder
        {
            public readonly List<GameState> States = new List<GameState>();

            public StateRecorder(OnlineMatch match)
            {
                match.StateReceived += OnState;
            }

            void OnState(GameState state)
            {
                States.Add(state);
            }
        }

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
            HouseRules.Current = HouseRules.Normal;
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            GameAuthority.Role = NetworkRole.Offline;
            SceneFlow.Current = null;
        }

        [UnityTest]
        public IEnumerator Hosting_SpawnsTheMatchAndTheHostsPlayer_InSeatZero()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            OnlineSession host = OnlineSession.Create("1.0.0");
            Assert.IsTrue(host.HostDirect(THIS_COMPUTER, PORT), "host started");

            Assert.IsNotNull(host.Match, "the match");
            Assert.AreEqual(1, host.Players.Count, "players");
            Assert.AreEqual(0, host.Players[0].Seat);
            Assert.IsTrue(host.Players[0].IsOwner, "the host's own player");

            host.Leave();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Joining_EveryMachineSeesBothPlayers_InTheirSeats()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            OnlineSession host = OnlineSession.Create("1.0.0");
            host.HostDirect(THIS_COMPUTER, PORT);
            OnlineSession client = OnlineSession.Create("1.0.0");
            client.JoinDirect(THIS_COMPUTER, PORT);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Sees(client, 2) && Sees(host, 2)) && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.IsTrue(Sees(client, 2), "the client sees the match and both players");
            Assert.IsTrue(PlayerInSeat(client, 1).IsOwner, "the client's own player sits in seat 1");
            Assert.IsFalse(PlayerInSeat(client, 0).IsOwner, "seat 0 is the host's");
            Assert.IsTrue(Sees(host, 2), "the host sees both players");
            Assert.IsFalse(PlayerInSeat(host, 1).IsOwner, "on the host, seat 1 is another machine's player");

            LogCollector log = new LogCollector();
            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            client.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors while machines left:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator PlayersChoices_ReachTheOtherMachines_OnlyFromTheirOwnMachine()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            OnlineSession host = OnlineSession.Create("1.0.0");
            host.HostDirect(THIS_COMPUTER, PORT);
            OnlineSession client = OnlineSession.Create("1.0.0");
            client.JoinDirect(THIS_COMPUTER, PORT);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Sees(client, 2) && Sees(host, 2)) && Time.realtimeSinceStartup < deadline)
                yield return null;

            PlayerInSeat(client, 1).Share(2, 5, true);
            OnlinePlayer onHost = PlayerInSeat(host, 1);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!onHost.Ready && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.AreEqual(2, onHost.Colour, "colour");
            Assert.AreEqual(5, onHost.Hat, "hat");
            Assert.IsTrue(onHost.Ready, "ready");

            onHost.Share(0, 0, false); // not the host's player: only its own machine may change it
            for (float until = Time.realtimeSinceStartup + 0.5f; Time.realtimeSinceStartup < until;)
                yield return null;
            Assert.AreEqual(2, PlayerInSeat(client, 1).Colour, "unchanged on its own machine");
            Assert.IsTrue(onHost.Ready, "unchanged on the host");

            LogCollector log = new LogCollector();
            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            client.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors while machines left:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator HostStates_ReachClientsInOrder_EvenTwoInOneFrame()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            OnlineSession host = OnlineSession.Create("1.0.0");
            host.HostDirect(THIS_COMPUTER, PORT);
            OnlineSession client = OnlineSession.Create("1.0.0");
            client.JoinDirect(THIS_COMPUTER, PORT);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (client.Match == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            StateRecorder heard = new StateRecorder(client.Match);

            // What the opening cutscene does: the spawn handler switches to the main loop inside the cutscene's own switch
            host.Match.SendState(GameState.StartingCutscene);
            host.Match.SendState(GameState.MainLoop);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (heard.States.Count < 2 && Time.realtimeSinceStartup < deadline)
                yield return null;

            CollectionAssert.AreEqual(new[] { GameState.StartingCutscene, GameState.MainLoop }, heard.States);

            // The latest state, for players who join later: Netcode sends variables at its next tick, after the RPCs
            deadline = Time.realtimeSinceStartup + WAIT;
            while (client.Match.State != GameState.MainLoop && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.MainLoop, client.Match.State, "the latest, for players who join later");

            client.Match.SendState(GameState.Menu); // only the host decides states
            for (float until = Time.realtimeSinceStartup + 0.5f; Time.realtimeSinceStartup < until;)
                yield return null;
            Assert.AreEqual(GameState.MainLoop, host.Match.State);

            LogCollector log = new LogCollector();
            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            client.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors while machines left:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator PlayerLeaving_TheirPlayerGoesEverywhere_AndTheNextJoinerGetsTheirSeat()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            OnlineSession host = OnlineSession.Create("1.0.0");
            host.HostDirect(THIS_COMPUTER, PORT);
            OnlineSession first = OnlineSession.Create("1.0.0");
            first.JoinDirect(THIS_COMPUTER, PORT);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!Sees(first, 2) && Time.realtimeSinceStartup < deadline)
                yield return null;
            OnlineSession second = OnlineSession.Create("1.0.0");
            second.JoinDirect(THIS_COMPUTER, PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Sees(second, 3) && Sees(first, 3)) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(PlayerInSeat(second, 2).IsOwner, "the second joiner sits in seat 2");

            LogCollector log = new LogCollector();
            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            first.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Sees(host, 2) && Sees(second, 2)) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNull(PlayerInSeat(host, 1), "gone from the host");
            Assert.IsNull(PlayerInSeat(second, 1), "gone from the other player's machine");

            OnlineSession third = OnlineSession.Create("1.0.0");
            third.JoinDirect(THIS_COMPUTER, PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!Sees(third, 3) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(PlayerInSeat(third, 1).IsOwner, "the next joiner takes the free seat");

            // One side at a time: closing both ends in one frame makes Windows report the closed port as a socket error
            third.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 2 && Time.realtimeSinceStartup < deadline)
                yield return null;
            second.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors while machines left:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator ClientSteamId_ReachesTheHost()
        {
            // Each machine fetches a player's profile picture from Steam by their ID (Dispatch shows it under their podium)
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            OnlineSession host = OnlineSession.Create("1.0.0");
            host.HostDirect(THIS_COMPUTER, PORT_STEAM_ID);
            OnlineSession client = OnlineSession.Create("1.0.0");
            client.JoinDirect(THIS_COMPUTER, PORT_STEAM_ID);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Sees(client, 2) && Sees(host, 2)) && Time.realtimeSinceStartup < deadline)
                yield return null;

            PlayerInSeat(client, 1).ShareSteamId(76561198111505239UL);
            OnlinePlayer onHost = PlayerInSeat(host, 1);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (onHost.SteamId != 76561198111505239UL && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.AreEqual(76561198111505239UL, onHost.SteamId, "the client's Steam ID on the host");

            LogCollector log = new LogCollector();
            log.MachinesLeave();
            client.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.Players.Count > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            log.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClientName_ReachesTheHost()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            OnlineSession host = OnlineSession.Create("1.0.0");
            host.HostDirect(THIS_COMPUTER, PORT_NAME);
            OnlineSession client = OnlineSession.Create("1.0.0");
            client.JoinDirect(THIS_COMPUTER, PORT_NAME);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Sees(client, 2) && Sees(host, 2)) && Time.realtimeSinceStartup < deadline)
                yield return null;

            PlayerInSeat(client, 1).ShareName("Sam");
            OnlinePlayer onHost = PlayerInSeat(host, 1);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (onHost.Name != "Sam" && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.AreEqual("Sam", onHost.Name, "the client's name on the host");

            LogCollector log = new LogCollector();
            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            client.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors while machines left:\n\n" + string.Join("\n\n", log.Problems));
        }

        static bool CountingDown()
        {
            return PlayerInstantiate.Instance.readyUpCountdown != null;
        }

        // One player here hosts on Dispatch through Online Play (a fake Steam), open to anyone with fill
        static IEnumerator HostOnDispatch(bool fill, ushort port = PORT_AUTO_START)
        {
            float deadline = Time.realtimeSinceStartup + 60;
            while (OnlinePlay.Instance == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(OnlinePlay.Instance, "made at launch");
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (PlayerInstantiate.Instance.Roster.LocalCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            GameManager.Instance.SetGameState(GameState.PlayerSelect);

            OnlinePlay.Instance.UseDirect(new FakeLobbyService { AutoAnswer = true }, THIS_COMPUTER, port);
            MainMenu.Instance.Choose(TitleEntry.Online);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(GameAuthority.Role == NetworkRole.Host && PlayerInstantiate.Instance.UnseatedLocalCount == 0
                && OnlinePlay.Instance.Session.Players.Count == 1) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(NetworkRole.Host, GameAuthority.Role, "Online Play hosts");
            Assert.AreEqual(0, PlayerInstantiate.Instance.UnseatedLocalCount, "seated");

            if (fill)
                OnlinePlay.Instance.Lobby.SetFill(true);
            Assert.AreEqual(fill, OnlinePlay.Instance.Lobby.Filling, "open to anyone");
        }

        // Set by JoinTheHost
        static OnlineSession joiner;

        // Another machine (a session without the game, which never readies) joins the host and is seated there
        static IEnumerator JoinTheHost(ushort port = PORT_AUTO_START)
        {
            joiner = OnlineSession.Create(Application.version);
            Assert.IsTrue(joiner.JoinDirect(THIS_COMPUTER, port), "the other machine joins");
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!(joiner.Match != null && PlayerInstantiate.Instance.Roster[1] != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(PlayerInstantiate.Instance.Roster[1], "seated on the host");
        }

        // The other machine leaves, then the host
        static IEnumerator LeaveBoth()
        {
            if (joiner != null)
            {
                joiner.Leave();
                float deadline = Time.realtimeSinceStartup + WAIT;
                while (OnlinePlay.Instance.Session.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                    yield return null;
                joiner = null;
            }
            OnlinePlay.Instance.Session.Leave();
            yield return null;
        }

        // How many CPU drivers the session has
        static int Bots(OnlineSession session)
        {
            int bots = 0;
            foreach (OnlinePlayer player in session.Players)
            {
                if (player != null && player.IsBot)
                    bots++;
            }
            return bots;
        }

        // The host's own player's menu (seat 0)
        static MenuInteractions HostMenu()
        {
            return PlayerInstantiate.Instance.Roster[0].Input.GetComponent<PlayerUIHandler>().menuInteractions;
        }

        // The host's player votes with its own menu (shared as its ready is) and the other machine's player votes from there
        static IEnumerator BothVote()
        {
            HostMenu().ToggleVote();
            PlayerInSeat(joiner, 1).ShareVote(true);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (OnlineGame.Playing.Votes < 2 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(2, OnlineGame.Playing.Votes, "both votes counted on the host");
        }

        [UnityTest]
        public IEnumerator AutoStart_BothVote_StartsUnready_AndTheVotesClear()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();
            LoadRecorder loads = new LoadRecorder(joiner.Match);
            yield return BothVote();

            // The host readies its own player at the deadline, the other machine's FORCE_GRACE later, then Dispatch counts
            // down in game time (SLACK more for the load request to travel and for the editor's slow frames)
            float deadline = Time.realtimeSinceStartup + (float)(AUTO_START + MatchRules.FORCE_GRACE) + COUNTDOWN + SLACK;
            while (State() == GameState.PlayerSelect && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreNotEqual(GameState.PlayerSelect, State(), "the host's match starts");
            float startedWithSpare = deadline - Time.realtimeSinceStartup;
            yield return null;
            Assert.AreEqual(0, Bots(OnlinePlay.Instance.Session), "a queue's vote start plays short-handed: no CPU drivers");
            Assert.AreEqual(2, OnlinePlay.Instance.Session.PlayersIn, "just the two people");
            deadline = Time.realtimeSinceStartup + WAIT;
            while (loads.Loads.Count == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(1, loads.Loads.Count, "and the other machine is asked to load it (the start came with "
                + startedWithSpare + " s to spare; " + (WAIT - (deadline - Time.realtimeSinceStartup)) + " s waited for the load)");
            Assert.IsFalse(PlayerInSeat(OnlinePlay.Instance.Session, 1).Ready, "though that machine never readied");
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "the match starting ends the count");

            // The match started: the host's vote is spent, here and on every machine, so a rematch starts unvoted
            Assert.IsFalse(HostMenu().Voted, "the host's player's vote cleared");
            OnlinePlayer hostsPlayer = PlayerInSeat(OnlinePlay.Instance.Session, 0);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (hostsPlayer.Voted && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse(hostsPlayer.Voted, "and shared");

            // The host is loading a match scene: leaving now isn't what this test checks
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
            yield return LeaveBoth();
        }

        [UnityTest]
        public IEnumerator AutoStart_ForcedSeat_HoldsWhileSet_ThenFollowsItsOwnReady()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();
            yield return BothVote();
            OnlinePlayer theirs = PlayerInSeat(joiner, 1);
            OnlinePlayer onHost = PlayerInSeat(OnlinePlay.Instance.Session, 1);
            Assert.IsTrue(theirs.IsOwner, "the other machine's own player");

            // FORCE_GRACE after the deadline the host makes the other machine's player ready: Dispatch counts down
            float deadline = Time.realtimeSinceStartup + (float)(AUTO_START + MatchRules.FORCE_GRACE) + SLACK;
            while (!CountingDown() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(CountingDown(), "counting down");
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(1), "made ready");

            // Their machine readies, then sends not ready (before it heard of the start): the start is still set, so it holds
            theirs.Share(0, 0, true);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!onHost.Ready && Time.realtimeSinceStartup < deadline)
                yield return null;
            theirs.Share(0, 0, false);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (onHost.Ready && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse(onHost.Ready, "their not ready reached the host");
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(1), "still ready on the host");
            Assert.IsTrue(CountingDown(), "still counting down");
            Assert.AreNotEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "the start is still set");

            // Fill off: no start is set any more, so their own not ready counts again
            OnlinePlay.Instance.Lobby.SetFill(false);
            deadline = Time.realtimeSinceStartup + 1f;
            while (PlayerInstantiate.Instance.IsReady(1) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse(PlayerInstantiate.Instance.IsReady(1), "back to their own not ready");
            Assert.IsFalse(CountingDown(), "which stops the countdown");
            Assert.AreEqual(GameState.PlayerSelect, State(), "still on Dispatch");
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "no start set");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        // R2: a seat taken once the host has forced the start (here the other machine asks for another seat, as a modified
        // game could; over Steam a new machine, or one leaving and coming back, is the same) joins that start. It sits
        // down ready, the countdown runs on, and the match starts
        [UnityTest]
        public IEnumerator AutoStart_SeatAfterTheForce_JoinsTheStart()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true, PORT_SEAT_AFTER_FORCE);
            yield return JoinTheHost(PORT_SEAT_AFTER_FORCE);
            yield return BothVote();

            // FORCE_GRACE after the deadline the host makes the other machine's player ready: Dispatch counts down
            float deadline = Time.realtimeSinceStartup + (float)(AUTO_START + MatchRules.FORCE_GRACE) + SLACK;
            while (!CountingDown() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(CountingDown(), "counting down");
            Coroutine forcedCountdown = PlayerInstantiate.Instance.readyUpCountdown;
            double start = OnlinePlay.Instance.Session.Match.AutoStartAt;

            // The same machine takes another seat (this build keeps one player per machine, so only a modified one asks)
            joiner.AskSeat();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (PlayerInstantiate.Instance.Roster[2] == null && State() == GameState.PlayerSelect
                && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(PlayerInstantiate.Instance.Roster[2], "seated on the host during the countdown");
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(2), "ready as it sits: it joins the start the host forced");
            Assert.AreSame(forcedCountdown, PlayerInstantiate.Instance.readyUpCountdown, "the countdown runs on");
            Assert.AreEqual(start, OnlinePlay.Instance.Session.Match.AutoStartAt, "a new seat doesn't move the start (2 votes of 3 still pass)");

            deadline = Time.realtimeSinceStartup + COUNTDOWN + SLACK;
            while (State() == GameState.PlayerSelect && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreNotEqual(GameState.PlayerSelect, State(), "the match starts");

            // The host is loading a match scene: leaving now isn't what this test checks
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
            yield return LeaveBoth();
        }

        // Finding #1: after the queue's countdown the host's player backs out of Dispatch's all-ready countdown (B), then
        // clocks in again (A): the match starts. A must ready, not vote, once the start has passed
        [UnityTest]
        public IEnumerator AutoStart_HostUnreadiesAfterTheCountdown_AReadiesAndStarts()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();
            yield return BothVote();

            float deadline = Time.realtimeSinceStartup + (float)(AUTO_START + MatchRules.FORCE_GRACE) + SLACK;
            while (!CountingDown() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(CountingDown(), "counting down");

            // B: the host's player unreadies, which stops Dispatch's countdown
            Reflect.Invoke(HostMenu(), "PlayerUnreadyDespawnButton", true);
            Assert.IsFalse(PlayerInstantiate.Instance.IsReady(0), "the host's player unreadied");
            Assert.IsFalse(CountingDown(), "the countdown stopped");
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(1), "the other machine's player still made ready");
            Assert.IsTrue(OnlineGame.Playing.AutoStartSet, "the queue's start is still set");
            Assert.AreEqual(0f, OnlineGame.Playing.AutoStartRemaining, "and has passed");

            // A: clocks in again, and the match starts
            Reflect.Invoke(HostMenu(), "PlayerReadyButton", true);
            HostMenu().TickReadyHold(HoldRule.READY_HOLD); // A is held to ready
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(0), "A readied the host's player again");
            Assert.IsTrue(HostMenu().Voted, "and left the vote alone");
            deadline = Time.realtimeSinceStartup + COUNTDOWN + SLACK;
            while (State() == GameState.PlayerSelect && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreNotEqual(GameState.PlayerSelect, State(), "the match starts");

            // The host is loading a match scene: leaving now isn't what this test checks
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
            yield return LeaveBoth();
        }

        // Finding #2: votes belong to the queue. Closing it (Fill off) clears this machine's votes and stops counting
        // anyone's, and opening it again doesn't count the old ones. (The other machine here is a session without the
        // game, so its own vote stays set: that machine's game clears it the same way, in ShareLocalChoices)
        [UnityTest]
        public IEnumerator Queue_FillOff_ClearsTheVotes_AndReopeningDoesNotCountThem()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            MatchRules.AutoStartSecondsOverride = 0; // the real AUTO_START: the vote's countdown mustn't end during the test
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();
            yield return BothVote();
            OnlinePlayer hostsPlayer = PlayerInSeat(OnlinePlay.Instance.Session, 0);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!hostsPlayer.Voted && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(hostsPlayer.Voted, "the host's vote shared");

            OnlinePlay.Instance.Lobby.SetFill(false);
            deadline = Time.realtimeSinceStartup + WAIT;
            while ((HostMenu().Voted || hostsPlayer.Voted) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse(HostMenu().Voted, "the host's vote cleared as the queue closed");
            Assert.IsFalse(hostsPlayer.Voted, "and shared");
            Assert.AreEqual(0, OnlineGame.Playing.Votes, "out of a queue no vote counts");
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "no start set");

            // Open again: only the other machine's (stale, here) vote is left, 1 of 2: no start
            OnlinePlay.Instance.Lobby.SetFill(true);
            yield return WaitSeconds(0.5f);
            Assert.IsTrue(OnlineGame.Playing.InQueue, "a queue again");
            Assert.IsFalse(HostMenu().Voted, "the host's old vote didn't come back");
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "the old votes don't start it");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        // Finding #4: a friends-only lobby still fills its empty seats with CPU drivers as everyone clocks in
        [UnityTest]
        public IEnumerator FriendsOnly_AllReadyStart_FillsWithCpuDrivers()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            HouseRules.Current = HouseRules.Normal; // Bots on
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(false);
            yield return JoinTheHost();

            PlayerInSeat(joiner, 1).Share(0, 0, true);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!PlayerInstantiate.Instance.IsReady(1) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(1), "the other machine's player clocked in");
            Reflect.Invoke(HostMenu(), "PlayerReadyButton", true);
            HostMenu().TickReadyHold(HoldRule.READY_HOLD); // A is held to ready
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(0), "A clocks in, friends only");

            deadline = Time.realtimeSinceStartup + COUNTDOWN + SLACK;
            while (State() == GameState.PlayerSelect && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreNotEqual(GameState.PlayerSelect, State(), "the match starts");
            yield return null;
            Assert.AreEqual(2, Bots(OnlinePlay.Instance.Session), "the two empty seats fill with CPU drivers");

            // The host is loading a match scene: leaving now isn't what this test checks
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
            yield return LeaveBoth();
        }

        [UnityTest]
        public IEnumerator Queue_OpenLobby_ClientSeesQueueTrue()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(false);
            yield return JoinTheHost();

            yield return WaitSeconds(0.5f);
            Assert.IsFalse(joiner.Match.Queue, "friends only: not a queue");
            Assert.IsFalse(OnlineGame.Playing.InQueue, "nor on the host");

            OnlinePlay.Instance.Lobby.SetFill(true);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!joiner.Match.Queue && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(joiner.Match.Queue, "open to anyone: the client sees a queue");
            Assert.IsTrue(OnlineGame.Playing.InQueue, "and so does the host");

            OnlinePlay.Instance.Lobby.SetFill(false);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (joiner.Match.Queue && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse(joiner.Match.Queue, "friends only again");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator Vote_ClientVotes_HostCountsOne()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();
            Assert.AreEqual(2, OnlineGame.Playing.SeatsTaken, "two seats taken");
            Assert.AreEqual(0, OnlineGame.Playing.Votes, "nobody has voted");

            PlayerInSeat(joiner, 1).ShareVote(true);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (OnlineGame.Playing.Votes < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(1, OnlineGame.Playing.Votes, "the client's vote counts on the host");
            yield return WaitSeconds(0.5f);
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "1 vote of 2 isn't a majority");

            // The vote taken back
            PlayerInSeat(joiner, 1).ShareVote(false);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (OnlineGame.Playing.Votes > 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(0, OnlineGame.Playing.Votes, "taken back");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator TwoSeats_BothVote_AutoStartSet()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            MatchRules.AutoStartSecondsOverride = 0; // the real AUTO_START (after entering Play Mode, which runs SetUp again)
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();
            yield return BothVote();

            float deadline = Time.realtimeSinceStartup + WAIT;
            while (!(OnlineGame.Playing.AutoStartSet && joiner.Match.AutoStartAt != 0) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(OnlineGame.Playing.AutoStartSet, "the host set a start");
            Assert.AreEqual(MatchRules.AUTO_START, OnlineGame.Playing.AutoStartRemaining, 2.0, "a full countdown on the host");
            Assert.AreEqual(MatchRules.AUTO_START, MatchRules.AutoStartRemaining(joiner.Match.AutoStartAt, joiner.Network.ServerTime.Time),
                2.0, "and on the other machine");
            Assert.IsFalse(OnlineGame.Playing.ShowNudge, "no nudge while it counts");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator TwoSeats_NoVotes_NoAutoStart()
        {
            // The old rule started two machines AUTO_START after the last one sat down: wait well past that, its grace and
            // Dispatch's countdown
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();

            yield return WaitSeconds((float)(AUTO_START + MatchRules.FORCE_GRACE) + COUNTDOWN + SLACK);
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "no start set without votes");
            Assert.AreEqual(GameState.PlayerSelect, State(), "still on Dispatch");
            Assert.IsFalse(PlayerInstantiate.Instance.IsReady(0), "the host's player wasn't readied");
            Assert.IsFalse(PlayerInstantiate.Instance.IsReady(1), "nor the other machine's");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator CountdownEnds_ForcesReady_NotVote()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            yield return JoinTheHost();
            yield return BothVote();

            // At the start the host readies its own player, FORCE_GRACE later the other machine's: Dispatch counts down
            float deadline = Time.realtimeSinceStartup + (float)(AUTO_START + MatchRules.FORCE_GRACE) + SLACK;
            while (!CountingDown() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(CountingDown(), "counting down");
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(0), "the host's player made ready");
            Assert.IsTrue(PlayerInstantiate.Instance.IsReady(1), "and the other machine's");
            Assert.IsTrue(HostMenu().Voted, "the host's vote untouched by being made ready");
            Assert.IsTrue(PlayerInSeat(OnlinePlay.Instance.Session, 0).Voted, "as shared");
            Assert.IsTrue(PlayerInSeat(OnlinePlay.Instance.Session, 1).Voted, "the other machine's vote untouched");

            // The host is about to load a match scene: leaving now isn't what this test checks
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
            yield return LeaveBoth();
        }

        [UnityTest]
        public IEnumerator LastArrival_SharedToClient()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);
            // The host's own seat may read as nobody yet (it sits down as hosting starts, at server time 0): harmless, since a
            // lone host can't pass a vote. The client's arrival is what counts
            OnlineMatch hostMatch = OnlinePlay.Instance.Session.Match;
            yield return WaitSeconds(0.5f);
            double hostArrived = hostMatch.LastArrivalAt;

            double beforeJoin = OnlinePlay.Instance.Session.Network.ServerTime.Time;
            float deadline;
            yield return JoinTheHost();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(hostMatch.LastArrivalAt > hostArrived && joiner.Match.LastArrivalAt == hostMatch.LastArrivalAt)
                && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.Greater(hostMatch.LastArrivalAt, hostArrived, "the client's first seat moved it on");
            Assert.GreaterOrEqual(hostMatch.LastArrivalAt, beforeJoin, "to when they sat down");
            Assert.AreEqual(hostMatch.LastArrivalAt, joiner.Match.LastArrivalAt, "the client has the host's value");
            Assert.IsFalse(OnlineGame.Playing.ShowNudge, "someone just arrived: no nudge");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator AutoStart_FriendsOnly_NeverStarts()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(false);
            yield return JoinTheHost();

            yield return WaitSeconds(8f);
            Assert.AreEqual(GameState.PlayerSelect, State(), "still on Dispatch");
            Assert.IsFalse(PlayerInstantiate.Instance.IsReady(0), "the host's player wasn't readied");
            Assert.IsFalse(PlayerInstantiate.Instance.IsReady(1), "nor the other machine's");
            Assert.IsFalse(CountingDown(), "no countdown");
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "no start time shared");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator AutoStart_HostAlone_NeverStarts()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return HostOnDispatch(true);

            yield return WaitSeconds(8f);
            Assert.AreEqual(GameState.PlayerSelect, State(), "still on Dispatch");
            Assert.IsFalse(PlayerInstantiate.Instance.IsReady(0), "the host's player wasn't readied");
            Assert.IsFalse(CountingDown(), "no countdown");
            Assert.AreEqual(0.0, OnlinePlay.Instance.Session.Match.AutoStartAt, "no start time shared");

            log.MachinesLeave();
            yield return LeaveBoth();
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }
    }
}
