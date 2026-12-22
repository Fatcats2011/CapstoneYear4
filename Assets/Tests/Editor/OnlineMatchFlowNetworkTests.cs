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
    /// The host's match moments on a client, on this computer (127.0.0.1). This machine joins with the game; the host is a
    /// session without the game. Its opening cutscene ends when the host's next state comes, and only the host can skip
    /// it. The host's clock rings here: a new wave's bells, then time up, when this machine's player stops and the
    /// whistle blows. Loads the game scene: a minute or two. No lambda captures a local: after EnterPlayMode even
    /// assigning one throws.
    /// The end of a match, both areas: with no golden round a client's results show in the city with no load, and with
    /// one in the courtyard after it; either way its reveal runs on the host's places and scores and its vote opens. A
    /// host whose match had no golden round rematches from the city on every machine
    /// </summary>
    public class OnlineMatchFlowNetworkTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const string GAME = "Design Scene(Main)";
        const string THIS_COMPUTER = "127.0.0.1";
        const ushort PORT = 7808;
        const string VERSION = "test";
        const float WAIT = 15f;
        const float LOADING = 180f; // loading the game scene in batch mode

        // Which machines told the host they have the game loaded
        class ReportRecorder
        {
            public readonly List<ulong> Machines = new List<ulong>();

            public ReportRecorder(OnlineMatch match)
            {
                match.MachineLoaded += OnLoaded;
            }

            void OnLoaded(ulong machine, MatchScene scene)
            {
                if (scene == MatchScene.Game)
                    Machines.Add(machine);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            GameAuthority.Role = NetworkRole.Offline;
            SceneFlow.Current = null;
            OrderSync.Reset();
            TutorialSync.Reset();
            RespawnSync.Reset();
            CueSync.Reset();
            RematchSync.Reset();
            TutorialManager.SkipNextTutorial = false;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            hostSession = mySession = null;
        }

        // Whether this machine shows a cutscene
        static bool CutsceneOn()
        {
            return CutsceneManager.Instance != null && CutsceneManager.Instance.cutsceneCamera.enabled;
        }

        // Whether this machine's player's ball is held still (the end of the main game)
        static bool Stopped(Rigidbody ball)
        {
            return (ball.constraints & RigidbodyConstraints.FreezePositionX) != 0;
        }

        [UnityTest]
        public IEnumerator Joining_TheHostsCutscenesAndClock_PlayHereAsOnTheHost()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;

            OnlineSession host = OnlineSession.Create(VERSION); // another machine hosting: a session without the game
            host.HostDirect(THIS_COMPUTER, PORT);
            OnlineSession mine = OnlineSession.Create(VERSION);
            OnlineGame.Attach(mine);
            mine.JoinDirect(THIS_COMPUTER, PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && Slot(1).IsLocal && Slot(0) != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(Slot(1) != null && Slot(1).IsLocal, "this machine's player moved to seat 2");
            ReportRecorder reports = new ReportRecorder(host.Match);

            // The host's match comes up here, with its opening cutscene
            host.Match.RequestLoad(MatchScene.Game);
            deadline = Time.realtimeSinceStartup + LOADING;
            while (reports.Machines.Count == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Match.RequestShow(MatchScene.Game);
            host.Match.SendState(GameState.StartingCutscene);
            deadline = Time.realtimeSinceStartup + 60;
            while (!(ActiveScene() == GAME && State() == GameState.StartingCutscene && CutsceneOn()) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(CutsceneOn(), "the opening cutscene plays here");
            float started = Time.realtimeSinceStartup;

            // Only the host can skip it
            CutsceneManager.Instance.Skip();
            for (float until = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < until;)
                yield return null;
            Assert.IsTrue(CutsceneOn(), "only the host can skip");
            Assert.AreEqual(GameState.StartingCutscene, State());

            // The host skipped: its next state ends the cutscene here at once
            host.Match.SendState(GameState.Tutorial);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(State() == GameState.Tutorial && !CutsceneOn()) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Tutorial, State());
            Assert.IsFalse(CutsceneOn(), "it ends with the host's");
            Assert.Less(Time.realtimeSinceStartup - started, 8f, "long before its own 9.2 s ran out");

            // The host's clock: a new wave's bells
            AudioSource clock = OrderManager.Instance.clockSource;
            clock.clip = null; // whatever the scene left on it
            AudioClip bells = SoundManager.Instance.GetSFX("bells").clip;
            host.Match.RingClock(ClockCue.WaveBells);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (clock.clip != bells && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreSame(bells, clock.clip, "the bells ring here");

            // Time up: this machine's player stops, and the whistle blows
            Rigidbody ball = ScooterIn(1).Sphere.GetComponent<Rigidbody>();
            Assert.IsFalse(Stopped(ball), "driving before the whistle");
            host.Match.RingClock(ClockCue.TimeUp);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!Stopped(ball) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(Stopped(ball), "this machine's player stops");
            Assert.AreSame(SoundManager.Instance.GetSFX("timeout").clip, clock.clip, "the whistle");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            mine.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        // ---- The end of a match, both areas ----

        const ushort CITY_PORT = 7840;
        const ushort COURTYARD_PORT = 7841;
        const ushort REMATCH_PORT = 7842;
        const float REVEAL_LONGEST = 30f; // seconds, wall clock: the results' wipe, then any reveal

        // The host's final scores by seat: seat 1 (the joining machine's player) wins
        static readonly int[] FINAL = { 300, 700 };
        // ...so the seat in each place
        static readonly int[] SEAT_BY_PLACE = { 1, 0 };

        static OnlineSession hostSession, mySession; // JoinTheHostsMatch's sessions

        // Every state this machine switched to
        class States
        {
            public readonly List<GameState> Applied = new List<GameState>();

            public States(GameManager game)
            {
                game.StateApplied += Applied.Add;
            }
        }

        // What the other machine heard from the host
        class Heard
        {
            public int Rematches;
            public readonly List<MatchScene> Loads = new List<MatchScene>();
            public readonly List<MatchScene> Shows = new List<MatchScene>();

            public Heard(OnlineMatch match)
            {
                match.RematchRequested += OnRematch;
                match.LoadRequested += Loads.Add;
                match.ShowRequested += Shows.Add;
            }

            void OnRematch() { Rematches++; }
        }

        // How many machines reported the golden round's scene loaded
        class GoldenReports
        {
            public int Loaded;

            public GoldenReports(OnlineMatch match)
            {
                match.MachineLoaded += OnLoaded;
            }

            void OnLoaded(ulong machine, MatchScene scene)
            {
                if (scene == MatchScene.FinalOrder)
                    Loaded++;
            }
        }

        // This machine joins another's session (a session without the game), which plays by these rules, and the host's
        // match comes up here with its opening cutscene
        static IEnumerator JoinTheHostsMatch(ushort port, bool golden)
        {
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;

            hostSession = OnlineSession.Create(VERSION);
            hostSession.HostDirect(THIS_COMPUTER, port);
            mySession = OnlineSession.Create(VERSION);
            OnlineGame.Attach(mySession);
            mySession.JoinDirect(THIS_COMPUTER, port);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && Slot(1).IsLocal && Slot(0) != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(Slot(1) != null && Slot(1).IsLocal, "this machine's player moved to seat 2");
            hostSession.Match.ShareRules(new HouseRules(MatchLength.Short, true, golden, false)); // applied here as the waves start
            ReportRecorder reports = new ReportRecorder(hostSession.Match);

            hostSession.Match.RequestLoad(MatchScene.Game);
            deadline = Time.realtimeSinceStartup + LOADING;
            while (reports.Machines.Count == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            hostSession.Match.RequestShow(MatchScene.Game);
            hostSession.Match.SendState(GameState.StartingCutscene);
            deadline = Time.realtimeSinceStartup + 60;
            while (!(ActiveScene() == GAME && State() == GameState.StartingCutscene) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GAME, ActiveScene(), "the host's match is up here");
        }

        // The host's final scores, and its results in the same frame: the state's message leaves first (a variable's
        // change goes out on Netcode's next tick), the latest a client can have the scores
        static void ScoresThenResultsAtOnce(OnlineSession host)
        {
            for (int seat = 0; seat < FINAL.Length; seat++)
                PlayerInSeat(host, seat).ShareScore(FINAL[seat]);
            host.Match.SendState(GameState.Results);
        }

        // This machine's reveal runs once its wipe has closed, on the host's places and scores in the host's order; the
        // host's player stands on their own step whatever pose (and flags) the host shares meanwhile; the vote opens as it ends
        static IEnumerator TheHostsResultsRevealHere(OnlineSession host, DriveFlags hostsFlags = default(DriveFlags))
        {
            float deadline = Time.realtimeSinceStartup + REVEAL_LONGEST;
            while (ResultsMenu.Instance.Reveal == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            ResultsReveal reveal = ResultsMenu.Instance.Reveal;
            Assert.IsNotNull(reveal, "the reveal runs here");
            Assert.AreEqual(2, PlayerInstantiate.Instance.PlayerCount);
            for (int place = 0; place < SEAT_BY_PLACE.Length; place++)
            {
                OrderHandler handler = ScoreManager.Instance.GetHandlerOfIndex(place);
                Assert.AreEqual(SEAT_BY_PLACE[place], OrderSync.SeatOf(handler), "place " + (place + 1) + "'s seat, as on the host");
                Assert.AreEqual(FINAL[SEAT_BY_PLACE[place]], handler.Score, "place " + (place + 1) + "'s score, the host's");
            }

            Rigidbody hostsBall = ScoreManager.Instance.GetHandlerOfIndex(1).transform.parent.GetComponentInChildren<Rigidbody>();
            OnlineScooter hosts = ScooterInSeat(host, 0);
            Vector3 elsewhere = ResultsStage.InScene.transform.position + new Vector3(30, 0, 30);
            while (!reveal.Done && Time.realtimeSinceStartup < deadline)
            {
                if (hosts != null) // the host's own reveal moves its player: its pose keeps coming
                    hosts.Share(new ScooterPose { Ball = elsewhere, ModelPosition = elsewhere, ModelRotation = Quaternion.identity }, hostsFlags);
                yield return null;
            }
            Assert.IsTrue(reveal.Done, "the reveal ends");
            ResultsAwardsView cards = ResultsMenu.Instance.Cards;
            for (int place = 0; place < SEAT_BY_PLACE.Length; place++)
                Assert.AreEqual(ResultsScoreRules.ScoreText(HouseRules.Playing.Mode, FINAL[SEAT_BY_PLACE[place]], place + 1), cards.Money(place),
                    "place " + (place + 1) + "'s card shows the host's score");
            Assert.Less(Vector3.Distance(ResultsStage.InScene.StepSpot(reveal.Plan.Spots[1]), hostsBall.transform.position), 0.1f,
                "the host's player on their step, not where the host has them");

            deadline = Time.realtimeSinceStartup + WAIT;
            while (ResultsVote.Current == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(ResultsVote.Current, "the vote opens");
        }

        // The other machine leaves, then this one: on one computer Windows reports the closed port as an error, which
        // isn't a problem once the session is ending (LogCollector.CLOSED_PORT)
        static IEnumerator EndSession(LogCollector log, OnlineSession leaving, OnlineSession staying)
        {
            log.MachinesLeave();
            leaving.Leave();
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (staying.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            staying.Leave();
            yield return Wait(1f);
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator Joining_GoldenOff_TheResultsShowInTheCity_WithNoLoad()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return JoinTheHostsMatch(CITY_PORT, false);
            OnlineSession host = hostSession;
            OnlineSession mine = mySession;

            host.Match.SendState(GameState.Begin);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "the host's match plays here");
            Assert.IsFalse(HouseRules.Playing.GoldenOn, "by the host's rules: no golden round");
            States states = new States(GameManager.Instance);

            ScoresThenResultsAtOnce(host);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (State() != GameState.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Results, State(), "the host's results");
            yield return TheHostsResultsRevealHere(host);

            CollectionAssert.AreEqual(new[] { GameState.Results }, states.Applied, "from the match straight to the results: no load");
            Assert.AreEqual(GAME, ActiveScene(), "the results in the city");
            yield return EndSession(log, mine, host);
        }

        [UnityTest]
        public IEnumerator Joining_GoldenOn_TheResultsShowInTheCourtyard()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return JoinTheHostsMatch(COURTYARD_PORT, true);
            OnlineSession host = hostSession;
            OnlineSession mine = mySession;

            // The host's golden round comes up here
            host.Match.SendState(GameState.MainLoop);
            GoldenReports golds = new GoldenReports(host.Match);
            host.Match.RequestLoad(MatchScene.FinalOrder);
            float deadline = Time.realtimeSinceStartup + LOADING;
            while (golds.Loaded == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Match.RequestShow(MatchScene.FinalOrder);
            host.Match.SendState(GameState.GoldenCutscene);
            host.Match.SendState(GameState.FinalPackage);
            deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.FinalPackage && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.FinalPackage, State(), "the golden round, as the host says");
            States states = new States(GameManager.Instance);

            ScoresThenResultsAtOnce(host);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (State() != GameState.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Results, State(), "the host's results");
            yield return TheHostsResultsRevealHere(host);

            CollectionAssert.AreEqual(new[] { GameState.Results }, states.Applied, "the golden round straight to the results");
            Assert.AreEqual(ResultsStageSetup.COURTYARD, UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, "the results in the courtyard");
            yield return EndSession(log, mine, host);
        }

        // Every machine loads the match (the other machine says it has it, as its game would), it shows on every machine,
        // its opening cutscene is skipped and the first wave starts
        static IEnumerator EveryoneIntoTheMatch(OnlineSession other, Heard heard, int loads)
        {
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (heard.Loads.Count < loads && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(loads, heard.Loads.Count, "the other machine is asked to load the match");
            Assert.AreEqual(MatchScene.Game, heard.Loads[loads - 1]);

            other.Match.ReportLoaded(MatchScene.Game);
            deadline = Time.realtimeSinceStartup + LOADING;
            while (!(heard.Shows.Count >= loads && ActiveScene() == GAME && State() != GameState.Results && CutsceneOn()) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(loads, heard.Shows.Count, "shown on every machine");
            Assert.IsTrue(CutsceneOn(), "the opening cutscene");
            CutsceneManager.Instance.Skip();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "the first wave");
        }

        [UnityTest]
        public IEnumerator Hosting_GoldenOff_ARematchFromTheCity_StartsOnEveryMachine()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Short, true, false, false); // no golden round, no CPU drivers

            OnlineSession host = OnlineSession.Create(VERSION);
            OnlineGame.Attach(host);
            Assert.IsTrue(host.HostDirect(THIS_COMPUTER, REMATCH_PORT), "hosting");
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            OnlineSession other = OnlineSession.Create(VERSION); // another machine: a session without the game
            other.JoinDirect(THIS_COMPUTER, REMATCH_PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && other.Match != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(Slot(1), "their scooter is in seat 2");
            Heard heard = new Heard(other.Match);

            // The match, the quick way (a rematch skips the tutorial)
            SceneFlow.Current.Rematch();
            yield return EveryoneIntoTheMatch(other, heard, 1);

            // No golden round: the results in the city, with no load, and the vote once the reveal ends
            ResultsScreenTests.EndTheMatch(FINAL);
            yield return ResultsScreenTests.UntilResults();
            Assert.AreEqual(GAME, ActiveScene(), "the results in the city");
            deadline = Time.realtimeSinceStartup + REVEAL_LONGEST;
            while (ResultsVote.Current == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(ResultsVote.Current, "the vote opens");
            GameObject oldCity = new GameObject("Something of the city before the rematch");

            // Both vote for a rematch: the city loads again on every machine, and the next match starts
            other.Match.SendVote(1, true);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!ResultsVote.Current.Voted(1) && Time.realtimeSinceStartup < deadline)
                yield return null;
            ResultsVote.Current.Press(0, true);
            yield return EveryoneIntoTheMatch(other, heard, 2);

            Assert.AreEqual(2, heard.Rematches, "the other machine starts the next match fresh");
            Assert.IsTrue(oldCity == null, "the city loaded again here");
            Assert.AreEqual(GAME, ActiveScene());
            Assert.IsFalse(ResultsStage.InScene.IsOpen, "the fresh city's stage is hidden for the match");
            Assert.IsNull(ResultsMenu.Instance.Reveal, "no reveal");
            yield return EndSession(log, other, host);
        }

        const ushort HIDDEN_PORT = 7844;
        const ushort LEAVING_PORT = 7845;

        // A seat's rider, its wisp and its horns: shown with no wisp, its horns toned down on the stage
        static void AssertOnTheStage(int seat, string who)
        {
            Respawn respawn = ScooterIn(seat).Sphere.GetComponent<Respawn>();
            Assert.IsFalse(respawn.RiderHidden, who + "'s rider shows on the stage");
            Assert.IsFalse(respawn.deathWisp.enabled, who + ": no wisp");
            Assert.IsFalse(ScooterIn(seat).Boosting || ScooterIn(seat).Drifting || ScooterIn(seat).Phasing, who + ": at rest");
            int horns = 0, toned = 0;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            foreach (Renderer renderer in Slot(seat).Player.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int slot = 0; slot < slots.Length; slot++)
                {
                    if (slots[slot] == null || !slots[slot].name.StartsWith(ResultsStage.HORN_MATERIAL))
                        continue;
                    horns++;
                    renderer.GetPropertyBlock(block, slot);
                    if (!block.isEmpty && block.GetColor("_EmissionColor").maxColorComponent < slots[slot].GetColor("_EmissionColor").maxColorComponent * 0.5f)
                        toned++;
                }
            }
            Assert.Greater(horns, 0, who + "'s horns");
            Assert.AreEqual(horns, toned, who + "'s horns glow less on the stage");
        }

        // Both riders were hidden at time up (fallen in the water): the host's, as the host shares it, and this machine's
        // own, respawning. On the stage both show, at rest, their horns toned down, the host's on its step, even though
        // the host never shares its rider shown again
        [UnityTest]
        public IEnumerator Joining_RidersHiddenAtTimeUp_ShowOnTheStage()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return JoinTheHostsMatch(HIDDEN_PORT, false);
            OnlineSession host = hostSession;
            OnlineSession mine = mySession;

            host.Match.SendState(GameState.Begin);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "the host's match plays here");

            // The host's rider falls in the water mid-boost: hidden here, only its wisp showing
            DriveFlags fell = new DriveFlags(true, true, true, 2, false, true, true);
            OnlineScooter hosts = ScooterInSeat(host, 0);
            Respawn theirs = ScooterIn(0).Sphere.GetComponent<Respawn>();
            Vector3 where = ScooterIn(0).Sphere.transform.position;
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!theirs.RiderHidden && Time.realtimeSinceStartup < deadline)
            {
                hosts.Share(new ScooterPose { Ball = where, ModelPosition = where, ModelRotation = Quaternion.identity }, fell);
                yield return null;
            }
            Assert.IsTrue(theirs.RiderHidden, "the host's rider hidden here");

            // This machine's player falls in the water too
            Respawn own = ScooterIn(1).Sphere.GetComponent<Respawn>();
            own.LastGroundedPos = ScooterIn(1).Sphere.transform.position;
            own.StartRespawnCoroutine();
            Assert.IsTrue(own.RiderHidden, "this machine's rider hidden");

            ScoresThenResultsAtOnce(host);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (State() != GameState.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Results, State(), "the host's results");
            yield return TheHostsResultsRevealHere(host, fell);

            AssertOnTheStage(0, "the host's player");
            AssertOnTheStage(1, "this machine's player");
            Assert.IsFalse(own.IsRespawning, "this machine's respawn stopped");
            yield return EndSession(log, mine, host);
        }

        // The host leaves while the reveal runs in the city: this machine goes back to the menu, as from the courtyard's
        // results, with the reveal stopped, the stage gone with the city, nothing of the show still sounding or performing
        // and nothing held still
        [UnityTest]
        public IEnumerator Joining_TheHostLeavesMidReveal_InTheCity_BackToTheMenu()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            yield return JoinTheHostsMatch(LEAVING_PORT, false);
            OnlineSession host = hostSession;
            OnlineSession mine = mySession;

            host.Match.SendState(GameState.Begin);
            float deadline = Time.realtimeSinceStartup + WAIT;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            ScoresThenResultsAtOnce(host);

            // The reveal is under way: its drum roll sounds, the balls are held
            deadline = Time.realtimeSinceStartup + REVEAL_LONGEST;
            while (!(ResultsMenu.Instance.Reveal != null && ResultsStage.InScene.Sound.DrumsPlaying > 0) && Time.realtimeSinceStartup < deadline)
                yield return null;
            ResultsReveal reveal = ResultsMenu.Instance.Reveal;
            Assert.IsNotNull(reveal, "the reveal runs");
            Assert.IsFalse(reveal.Done, "and isn't over");
            ResultsStage stage = ResultsStage.InScene;
            AudioSource[] sources = stage.GetComponentsInChildren<AudioSource>(true);
            Rigidbody ball = ScooterIn(1).Sphere.GetComponent<Rigidbody>();
            Collider collider = ScooterIn(1).Sphere.GetComponent<SphereCollider>();

            // The host leaves
            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            host.Leave();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (!(ActiveScene() != GAME && LobbyRules.InTheMenus(State())) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return Wait(1f);

            Assert.AreEqual(System.IO.Path.GetFileNameWithoutExtension(MENU_SCENE), ActiveScene(), "back in the menu");
            Assert.IsTrue(LobbyRules.InTheMenus(State()), "in the menus: " + State());
            Assert.IsTrue(reveal == null, "the reveal stopped");
            Assert.IsTrue(stage == null, "the stage went with the city");
            foreach (AudioSource source in sources)
                Assert.IsTrue(source == null || !source.isPlaying, "nothing of the show sounds");
            Assert.AreEqual(0, PodiumPerformer.Count, "nobody performs");
            Assert.AreEqual(1f, Time.timeScale, "time runs");
            if (ball != null)
            {
                Assert.IsFalse(ball.isKinematic, "this machine's ball is given back");
                Assert.IsTrue(collider.enabled, "with its collider");
            }
            mine.Leave();
            yield return Wait(1f);
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }
    }
}
