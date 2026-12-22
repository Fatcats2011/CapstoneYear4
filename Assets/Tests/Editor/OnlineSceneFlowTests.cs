using System;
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
    // The local loader's held loads, as the online flow sees them
    class FakeMatchLoader : IMatchLoader
    {
        public readonly List<MatchScene> HeldLoads = new List<MatchScene>();
        public int Shows;

        public event Action HeldSceneReady;
        public event Action SceneUp;

        public void LoadHeld(MatchScene scene) { HeldLoads.Add(scene); }
        public void ShowHeld() { Shows++; }

        public void RaiseHeldSceneReady() { HeldSceneReady?.Invoke(); }
        public void RaiseSceneUp() { SceneUp?.Invoke(); }
    }

    // A session's match, as the online flow sees it: what this machine sent, and messages to raise
    class FakeMatchLink : IMatchLink
    {
        public bool IsHost { get; set; }
        public readonly List<MatchScene> Loads = new List<MatchScene>();
        public readonly List<MatchScene> Shows = new List<MatchScene>();
        public readonly List<MatchScene> Reported = new List<MatchScene>();
        public int Returns;
        public readonly List<string> Calls = new List<string>(); // rematch and load requests, in order

        public event Action<MatchScene> LoadRequested;
        public event Action<MatchScene> ShowRequested;
        public event Action ReturnRequested;
        public event Action RematchRequested;
        public event Action<ulong, MatchScene> MachineLoaded;

        public void RequestLoad(MatchScene scene) { Loads.Add(scene); Calls.Add("load " + scene); }
        public void RequestRematch() { Calls.Add("rematch"); }
        public void RequestShow(MatchScene scene) { Shows.Add(scene); }
        public void RequestReturn() { Returns++; }
        public void ReportLoaded(MatchScene scene) { Reported.Add(scene); }

        public void RaiseLoadRequested(MatchScene scene) { LoadRequested?.Invoke(scene); }
        public void RaiseShowRequested(MatchScene scene) { ShowRequested?.Invoke(scene); }
        public void RaiseReturnRequested() { ReturnRequested?.Invoke(); }
        public void RaiseRematchRequested() { RematchRequested?.Invoke(); }
        public void RaiseMachineLoaded(ulong machine, MatchScene scene) { MachineLoaded?.Invoke(machine, scene); }
    }

    /// <summary>
    /// The scene flow while online, with a fake loader and a fake session:
    /// - The host starts every load on every machine, and shows the scene once every machine has it loaded or has left.
    /// - A client loads what the host asks, says when it's ready, shows it when told, and is "changing" until the new
    ///   scene is up.
    /// - Only the host starts loads. The host takes everyone back to the menu; a client going back alone leaves the
    ///   session first.
    /// - The loading screen never waits for A.
    /// - With the real loader (Play Mode, the game scene): a rematch from the city's results loads the game scene again
    ///   on the host and on a client; during a match a load of the game scene still does nothing.
    /// </summary>
    public class OnlineSceneFlowTests
    {
        const ulong HOST = 0;
        const ulong CLIENT = 1;

        FakeSceneFlow local;
        FakeMatchLoader loader;
        FakeMatchLink link;
        OnlineSceneFlow flow;
        int leaves;
        int sceneChanges;
        float now;            // the clock the flow times loads by
        List<string> reports; // the load times it reported

        [SetUp]
        public void SetUp()
        {
            local = new FakeSceneFlow();
            loader = new FakeMatchLoader();
            link = new FakeMatchLink();
            now = 0f;
            flow = new OnlineSceneFlow(local, loader, Now);
            leaves = 0;
            sceneChanges = 0;
            reports = new List<string>();
            flow.SceneChanged += CountSceneChange;
            flow.LoadTimed += reports.Add;
        }

        float Now() { return now; }

        void CountSceneChange() { sceneChanges++; }

        void Leave() { leaves++; }

        static IEnumerable<ulong> BothMachines() { return new[] { HOST, CLIENT }; }

        void LinkAsHost()
        {
            link.IsHost = true;
            flow.Link(link, BothMachines, HOST, Leave);
        }

        void LinkAsClient()
        {
            link.IsHost = false;
            flow.Link(link, BothMachines, CLIENT, Leave);
        }

        [Test]
        public void Host_LoadingTheGame_AsksEveryMachine_AndHoldsItHereToo()
        {
            LinkAsHost();

            flow.LoadGameScene();

            CollectionAssert.AreEqual(new[] { MatchScene.Game }, link.Loads, "every machine is asked");
            CollectionAssert.AreEqual(new[] { MatchScene.Game }, loader.HeldLoads, "it loads here, held behind the loading screen");
            Assert.AreEqual(0, loader.Shows, "nothing shown yet");
            CollectionAssert.IsEmpty(link.Shows);
        }

        [Test]
        public void Host_ShowsTheScene_OnlyOnceEveryMachineHasItLoaded()
        {
            LinkAsHost();
            flow.LoadGameScene();

            loader.RaiseHeldSceneReady();
            now = LoadingTiming.ONLINE_MIN_SECONDS; flow.Tick(); // time alone isn't what holds it
            Assert.AreEqual(0, loader.Shows, "the other machine is still loading");

            link.RaiseMachineLoaded(CLIENT, MatchScene.Game);
            now = LoadingTiming.ONLINE_MIN_SECONDS; flow.Tick(); // the screen has been up its minimum
            Assert.AreEqual(1, loader.Shows, "shown here");
            CollectionAssert.AreEqual(new[] { MatchScene.Game }, link.Shows, "and on every machine");

            loader.RaiseSceneUp();
            Assert.AreEqual(0, sceneChanges, "the host holds no states for its scene");
        }

        [Test]
        public void Host_AReportForAnotherScene_DoesntCount()
        {
            LinkAsHost();
            flow.LoadGameScene();
            loader.RaiseHeldSceneReady();

            link.RaiseMachineLoaded(CLIENT, MatchScene.FinalOrder);

            Assert.AreEqual(0, loader.Shows);
        }

        [Test]
        public void Host_AMachineThatLeavesDuringTheLoad_IsNoLongerWaitedFor()
        {
            LinkAsHost();
            flow.LoadGameScene();
            loader.RaiseHeldSceneReady();

            flow.MachineLeft(CLIENT);
            now = LoadingTiming.ONLINE_MIN_SECONDS; flow.Tick();

            Assert.AreEqual(1, loader.Shows, "the match starts without it");
        }

        [Test]
        public void Host_EveryoneLoadedInTwoSeconds_ShowsAtEight()
        {
            LinkAsHost();
            flow.LoadGameScene();
            now = 2f; loader.RaiseHeldSceneReady();
            link.RaiseMachineLoaded(CLIENT, MatchScene.Game);

            for (now = 2f; now < 8f; now += 0.5f)
                flow.Tick();
            CollectionAssert.IsEmpty(link.Shows, "everyone has it, but the screen hasn't been up 8 s");
            Assert.AreEqual(0, loader.Shows);

            now = 8f; flow.Tick();
            now = 9f; flow.Tick();
            CollectionAssert.AreEqual(new[] { MatchScene.Game }, link.Shows, "exactly one show");
            Assert.AreEqual(1, loader.Shows);
        }

        [Test]
        public void Host_AMachineLeavesMidLoad_StillWaitsForEight_ThenShows()
        {
            LinkAsHost();
            flow.LoadGameScene();
            now = 2f; loader.RaiseHeldSceneReady();

            now = 3f; flow.MachineLeft(CLIENT);
            CollectionAssert.IsEmpty(link.Shows, "the one that left doesn't show the match early");

            now = 7.9f; flow.Tick();
            CollectionAssert.IsEmpty(link.Shows);
            now = 8f; flow.Tick();
            CollectionAssert.AreEqual(new[] { MatchScene.Game }, link.Shows, "and it isn't stranded");
        }

        [Test]
        public void Host_ReturnToMenuWhileWaitingOutTheMinimum_NeverShowsTheMatch()
        {
            LinkAsHost();
            flow.LoadGameScene();
            now = 2f; loader.RaiseHeldSceneReady();
            link.RaiseMachineLoaded(CLIENT, MatchScene.Game);

            flow.ReturnToMenu();
            now = 9f; flow.Tick();

            CollectionAssert.IsEmpty(link.Shows);
            Assert.AreEqual(0, loader.Shows);
        }

        [Test]
        public void Host_LeaveToMenuWhileWaitingOutTheMinimum_NeverShowsTheMatch()
        {
            LinkAsHost();
            flow.LoadGameScene();
            now = 2f; loader.RaiseHeldSceneReady();
            link.RaiseMachineLoaded(CLIENT, MatchScene.Game);

            flow.LeaveToMenu();
            now = 9f; flow.Tick();

            CollectionAssert.IsEmpty(link.Shows);
            Assert.AreEqual(0, loader.Shows);
        }

        [Test]
        public void Host_ARematch_ShowsAsSoonAsEveryoneHasIt()
        {
            LinkAsHost();
            try
            {
                flow.Rematch();
                loader.RaiseHeldSceneReady();
                link.RaiseMachineLoaded(CLIENT, MatchScene.Game);

                CollectionAssert.AreEqual(new[] { MatchScene.Game }, link.Shows, "no minimum on a rematch");
            }
            finally
            {
                TutorialManager.SkipNextTutorial = false;
            }
        }

        [Test]
        public void Host_TheGoldenRoundsScene_LoadsTheSameWay()
        {
            LinkAsHost();

            flow.LoadFinalOrderScene();
            link.RaiseMachineLoaded(CLIENT, MatchScene.FinalOrder);
            loader.RaiseHeldSceneReady();
            now = LoadingTiming.ONLINE_MIN_SECONDS; flow.Tick();

            CollectionAssert.AreEqual(new[] { MatchScene.FinalOrder }, link.Loads);
            CollectionAssert.AreEqual(new[] { MatchScene.FinalOrder }, loader.HeldLoads);
            Assert.AreEqual(1, loader.Shows);
        }

        [Test]
        public void Host_ReturnToMenu_TakesEveryoneBack()
        {
            LinkAsHost();

            flow.ReturnToMenu();

            Assert.AreEqual(1, link.Returns, "every machine");
            Assert.AreEqual(1, local.MenuReturns, "and this one");
            Assert.AreEqual(0, leaves, "the host stays in its session");
        }

        [Test]
        public void Client_NeverStartsALoadItself()
        {
            LinkAsClient();

            flow.LoadGameScene();
            flow.LoadFinalOrderScene();

            CollectionAssert.IsEmpty(link.Loads, "the host starts every load");
            CollectionAssert.IsEmpty(loader.HeldLoads);
        }

        [Test]
        public void Client_LoadsWhatTheHostAsks_AndSaysWhenItsReady()
        {
            LinkAsClient();

            link.RaiseLoadRequested(MatchScene.Game);
            CollectionAssert.AreEqual(new[] { MatchScene.Game }, loader.HeldLoads, "held behind the loading screen");
            CollectionAssert.IsEmpty(link.Reported, "not loaded yet");

            loader.RaiseHeldSceneReady();
            CollectionAssert.AreEqual(new[] { MatchScene.Game }, link.Reported, "the host hears it's ready");
            Assert.AreEqual(0, loader.Shows, "until the host says");
        }

        [Test]
        public void Client_ShowsWhenTheHostSays_AndIsChangingUntilTheSceneIsUp()
        {
            LinkAsClient();
            link.RaiseLoadRequested(MatchScene.Game);
            loader.RaiseHeldSceneReady();

            link.RaiseShowRequested(MatchScene.Game);
            Assert.AreEqual(1, loader.Shows, "shown");
            Assert.IsTrue(flow.Changing, "the scene is coming up");
            Assert.AreEqual(0, sceneChanges);

            loader.RaiseSceneUp();
            Assert.IsFalse(flow.Changing);
            Assert.AreEqual(1, sceneChanges, "the held states can go");
        }

        [Test]
        public void Client_TheHostTakingEveryoneBack_BringsItBackToo()
        {
            LinkAsClient();

            link.RaiseReturnRequested();
            Assert.AreEqual(1, local.MenuReturns, "back to the menu");
            Assert.IsTrue(flow.Changing, "the menu is coming up");
            Assert.AreEqual(0, leaves, "still in the session");

            loader.RaiseSceneUp();
            Assert.IsFalse(flow.Changing);
            Assert.AreEqual(1, sceneChanges);
        }

        [Test]
        public void Client_ReturnToMenu_LeavesTheSessionFirst()
        {
            LinkAsClient();

            flow.ReturnToMenu();

            Assert.AreEqual(1, leaves, "it can't come back into the host's match");
            Assert.AreEqual(1, local.MenuReturns);
            Assert.AreEqual(0, link.Returns, "only the host takes everyone");
        }

        [Test]
        public void Unlinked_ItFollowsNoSessionAnyMore()
        {
            LinkAsClient();
            flow.Unlink();

            link.RaiseLoadRequested(MatchScene.Game);
            loader.RaiseHeldSceneReady();
            flow.LoadGameScene();

            CollectionAssert.IsEmpty(loader.HeldLoads);
            CollectionAssert.IsEmpty(link.Reported);
        }

        [Test]
        public void ReturnToMenu_ListenersHearTheLocalLoader()
        {
            int heard = 0;
            flow.OnReturnToMenu += () => heard++;

            flow.ReturnToMenu();

            Assert.AreEqual(1, local.MenuReturns, "not in a session: straight back");
            Assert.AreEqual(1, heard, "listeners of the online flow hear the local loader");
        }

        [Test]
        public void TheLoadingScreen_NeverWaitsForA()
        {
            FakeSceneFlow waiting = new FakeSceneFlow { WaitingForConfirm = true };
            OnlineSceneFlow online = new OnlineSceneFlow(waiting, loader, Now);

            Assert.IsFalse(online.WaitingForConfirm);
            online.ConfirmLoad();
            Assert.AreEqual(0, waiting.Confirms);
        }

        [Test]
        public void LeavingForMenu_IsTheLocalLoaders()
        {
            Assert.IsFalse(flow.LeavingForMenu);

            local.LeavingForMenu = true; // a match scene shown only on the way back to the menu

            Assert.IsTrue(flow.LeavingForMenu, "online too, it starts nothing");
        }

        [Test]
        public void Client_TimesItsLoad_AndReportsItOnceTheSceneIsUp()
        {
            LinkAsClient();
            now = 10f; link.RaiseLoadRequested(MatchScene.Game);
            now = 13f; flow.Tick();                         // a 3 s frame
            now = 14f; loader.RaiseHeldSceneReady();        // ready after 4 s
            link.RaiseShowRequested(MatchScene.Game);
            loader.RaiseSceneUp();
            now = 16.5f; flow.Tick();                       // the activation: 3.5 s
            now = 16.6f; flow.Tick();

            CollectionAssert.AreEqual(new[] { LoadWatch.Report(MatchScene.Game, 4f, 3.5f) }, reports);
        }

        [Test]
        public void Host_ReportsHowLongItsOwnLoadTook_NotTheWaitForOthers()
        {
            LinkAsHost();
            now = 10f; flow.LoadGameScene();
            now = 11f; flow.Tick();
            now = 12f; loader.RaiseHeldSceneReady();        // ready here after 2 s
            for (now = 12f; now <= 30f; now += 1f)
                flow.Tick();                                // the other machine takes its time
            link.RaiseMachineLoaded(CLIENT, MatchScene.Game);
            loader.RaiseSceneUp();
            now = 31.5f; flow.Tick();
            now = 32f; flow.Tick();

            CollectionAssert.AreEqual(new[] { LoadWatch.Report(MatchScene.Game, 2f, 1.5f) }, reports);
        }

        [Test]
        public void Client_SessionEndsMidLoad_ReportsNothing()
        {
            LinkAsClient();
            now = 10f; link.RaiseLoadRequested(MatchScene.Game);
            flow.Unlink();
            now = 20f; loader.RaiseHeldSceneReady();
            loader.RaiseSceneUp();
            now = 21f; flow.Tick();
            now = 22f; flow.Tick();

            CollectionAssert.IsEmpty(reports);
        }

        [Test]
        public void Rematch_OnTheHost_AsksClientsToRematchThenLoadsTheMatch()
        {
            LinkAsHost();
            try
            {
                flow.Rematch();

                CollectionAssert.AreEqual(new[] { "rematch", "load Game" }, link.Calls, "clients reset before the load reaches them");
                CollectionAssert.AreEqual(new[] { MatchScene.Game }, loader.HeldLoads);
                Assert.IsTrue(TutorialManager.SkipNextTutorial, "no tutorial here either");
            }
            finally
            {
                TutorialManager.SkipNextTutorial = false;
            }
        }

        [Test]
        public void Rematch_OnAClient_DoesNothing()
        {
            LinkAsClient();

            flow.Rematch();

            CollectionAssert.IsEmpty(link.Calls);
            CollectionAssert.IsEmpty(loader.HeldLoads);
            Assert.IsFalse(TutorialManager.SkipNextTutorial);
        }

        [Test]
        public void RematchRequested_OnAClient_SkipsTheNextTutorial()
        {
            LinkAsClient();
            try
            {
                link.RaiseRematchRequested();

                Assert.IsTrue(TutorialManager.SkipNextTutorial);
            }
            finally
            {
                TutorialManager.SkipNextTutorial = false;
            }
        }

        // ---- The real loader (Play Mode, the game scene). No lambda captures a local: after EnterPlayMode even
        // assigning one throws, so nothing here uses the fields SetUp filled ----

        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const float RELOAD = 90f; // seconds, wall clock, for the game scene to load again in batch mode

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (!Application.isPlaying)
                yield break;

            yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            TutorialManager.SkipNextTutorial = false;
        }

        static float RealNow() { return Time.realtimeSinceStartup; }

        static IEnumerable<ulong> HostAlone() { return new[] { HOST }; }

        // Play Mode starts in the menu (the test yields EnterPlayMode itself: an Edit Mode test can't from a nested one)
        static EnterPlayMode InTheMenu()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            return new EnterPlayMode();
        }

        // Then a local match in the city with no golden round, its results showing there as such a match ends
        static IEnumerator IntoTheCitysResults()
        {
            yield return ResultsScreenTests.IntoAMatch(1);
            GameManager.Instance.SetGameState(GameState.Results);
            yield return null;
            Assert.AreEqual(GameState.Results, State(), "the results in the city");
        }

        static bool WaitingForA() { return ((ISceneFlow)SceneManager.Instance).WaitingForConfirm; }

        // The loading screen's page before a match, as seen while a rematch loads: whether it showed, and whether its online
        // bar (shown only before a first online match, not a rematch: LoadingScreenView.ShowPreMatch) ever showed with it
        static bool pageSeen, barSeen;

        static void WatchThePage()
        {
            foreach (LoadingScreenView view in UnityEngine.Object.FindObjectsOfType<LoadingScreenView>(true))
            {
                if (!view.PageShowing)
                    continue;
                pageSeen = true;
                barSeen |= view.BarShowing;
            }
        }

        [UnityTest]
        public IEnumerator Host_RematchFromTheGameScene_LoadsItAgain()
        {
            yield return InTheMenu();
            yield return IntoTheCitysResults();
            GameObject oldCity = new GameObject("Something of the city before the rematch");
            FakeMatchLink session = new FakeMatchLink { IsHost = true };
            OnlineSceneFlow online = new OnlineSceneFlow(SceneManager.Instance, SceneManager.Instance, RealNow);
            online.Link(session, HostAlone, HOST, null);

            pageSeen = barSeen = false;
            online.Rematch();
            bool waitedForA = false;
            float deadline = Time.realtimeSinceStartup + RELOAD;
            while (!(session.Shows.Count > 0 && oldCity == null) && Time.realtimeSinceStartup < deadline)
            {
                waitedForA |= WaitingForA();
                WatchThePage();
                yield return null;
            }

            CollectionAssert.AreEqual(new[] { MatchScene.Game }, session.Shows, "loaded here (HeldSceneReady): shown on every machine");
            Assert.IsTrue(oldCity == null, "the game scene loaded again");
            Assert.AreNotEqual(GameState.Results, State(), "the results are over");
            Assert.IsFalse(waitedForA, "a rematch never waits for a press to start");
            Assert.IsTrue(pageSeen, "the page before the match shows while it loads");
            Assert.IsFalse(barSeen, "as a rematch's: no online bar");
            online.Unlink();
        }

        [UnityTest]
        public IEnumerator Client_RematchFromTheGameScene_LoadsItAgain()
        {
            yield return InTheMenu();
            yield return IntoTheCitysResults();
            GameObject oldCity = new GameObject("Something of the city before the rematch");
            FakeMatchLink session = new FakeMatchLink { IsHost = false };
            OnlineSceneFlow online = new OnlineSceneFlow(SceneManager.Instance, SceneManager.Instance, RealNow);
            online.Link(session, BothMachines, CLIENT, null);

            pageSeen = barSeen = false;
            session.RaiseRematchRequested();
            session.RaiseLoadRequested(MatchScene.Game);
            bool waitedForA = false;
            float deadline = Time.realtimeSinceStartup + RELOAD;
            while (session.Reported.Count == 0 && Time.realtimeSinceStartup < deadline)
            {
                waitedForA |= WaitingForA();
                WatchThePage();
                yield return null;
            }
            CollectionAssert.AreEqual(new[] { MatchScene.Game }, session.Reported, "loaded here (HeldSceneReady): the host hears it");
            Assert.IsTrue(oldCity != null, "held until the host shows it");

            session.RaiseShowRequested(MatchScene.Game);
            deadline = Time.realtimeSinceStartup + RELOAD;
            while (oldCity != null && Time.realtimeSinceStartup < deadline)
            {
                waitedForA |= WaitingForA();
                WatchThePage();
                yield return null;
            }

            Assert.IsTrue(oldCity == null, "the game scene loaded again");
            Assert.IsFalse(waitedForA, "a rematch never waits for a press to start");
            Assert.IsTrue(pageSeen, "the page before the match shows while it loads");
            Assert.IsFalse(barSeen, "as a rematch's: no online bar");
            online.Unlink();
        }

        [UnityTest]
        public IEnumerator LoadHeldGame_DuringAMatch_StillDoesNotReload()
        {
            yield return InTheMenu();
            yield return ResultsScreenTests.IntoAMatch(1);
            GameObject city = new GameObject("Something of the city");
            FakeMatchLink session = new FakeMatchLink { IsHost = false };
            OnlineSceneFlow online = new OnlineSceneFlow(SceneManager.Instance, SceneManager.Instance, RealNow);
            online.Link(session, BothMachines, CLIENT, null);

            session.RaiseLoadRequested(MatchScene.Game);
            yield return Wait(3f);

            Assert.AreEqual(GameState.Begin, State(), "the match goes on");
            Assert.IsTrue(city != null, "the game scene isn't loaded again under it");
            CollectionAssert.IsEmpty(session.Reported, "nothing loaded");
            online.Unlink();
        }
    }
}
