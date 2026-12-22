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
    /// The match rules in a real local match: with the Golden Order off, the end of the last wave goes to the results with
    /// no golden round, in the city where the match was (no load); a short match's waves are shorter. Enters Play Mode
    /// and loads the match scenes (a minute or so).
    /// No lambda captures a local: after EnterPlayMode even assigning one throws
    /// </summary>
    public class MatchRulesPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const float LOADING = 90f;

        static readonly List<GameState> seen = new List<GameState>();

        static void Saw(GameState state) { seen.Add(state); }
        static bool IsNullReference(string problem) { return problem.Contains("NullReferenceException"); }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.StateApplied -= Saw;
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            seen.Clear();
        }

        [UnityTest]
        public IEnumerator NoGoldenOrder_TheLastWaveEndsInTheResults()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Short, true, false, false); // no local CPU drivers (LocalBots): the player alone

            // Into a match the quick way: a rematch skips the loading screen's A and the tutorial
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "in the match");
            yield return null;
            Assert.IsFalse(HouseRules.Playing.GoldenOrder, "the match plays by the rules picked");
            Assert.AreEqual(MatchLength.Short, HouseRules.Playing.Length);

            string gameScene = ActiveScene();
            Assert.IsNotNull(ResultsStage.InScene, "the city has its stage");
            Assert.IsFalse(ResultsStage.InScene.IsOpen, "closed during the match");

            // Past the last wave
            GameManager.Instance.StateApplied += Saw;
            OrderManager orders = OrderManager.Instance;
            orders.wave = Mathf.Max(orders.maxEasy.Length, orders.maxMedium.Length, orders.maxHard.Length);
            orders.InitWave();

            // No golden round: the results show where the match was, behind the wipe, with no load
            LogCollector log = new LogCollector();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Results, State(), "the results; states seen: " + string.Join(", ", seen));
            Assert.AreEqual(gameScene, ActiveScene(), "still the game scene");
            CollectionAssert.DoesNotContain(seen, GameState.Loading, "no load on the way");
            Assert.IsTrue(ResultsMenu.Instance.ResultsCameraOn, "the results camera");
            Assert.IsTrue(ResultsStage.InScene != null && ResultsStage.InScene.IsOpen, "the city's stage opens");
            ResultsReveal reveal = ResultsMenu.Instance.Reveal;
            Assert.IsNotNull(reveal, "the reveal runs");
            deadline = Time.realtimeSinceStartup + 20f;
            while (!reveal.Done && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(reveal.Done, "the reveal ends");
            Assert.IsTrue(ResultsMenu.Instance.ScoresShown, "the scores came up");
            FinalOrder golden = Object.FindObjectOfType<FinalOrder>();
            Assert.IsTrue(golden == null || !golden.Live, "no golden order over the podium");
            log.Dispose();
            foreach (string problem in log.Problems)
                Assert.IsFalse(IsNullReference(problem), problem);
            CollectionAssert.DoesNotContain(seen, GameState.GoldenCutscene, "no golden round");
            CollectionAssert.DoesNotContain(seen, GameState.FinalPackage);
        }

        [UnityTest]
        public IEnumerator SixWaves_LastSixWaveLengths_AndEndAfterTheSixth()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Short, true, false, false, GameMode.Standard, 6);

            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "in the match");
            yield return null;

            OrderManager orders = OrderManager.Instance;
            Assert.AreEqual(orders.WaveLength * 6, orders.TotalGameTime, 0.01f, "six waves' time");

            orders.wave = 5;
            orders.InitWave();
            Assert.IsFalse(orders.FinalOrderActive, "the sixth wave still plays");
            yield return null; // a frame of the sixth wave reads its quotas without throwing

            orders.wave = 6;
            orders.InitWave();
            Assert.IsTrue(orders.FinalOrderActive, "past the sixth wave");
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Results, State(), "no golden order: the results");
        }

        [UnityTest]
        public IEnumerator GoldRush_TheMotherLode_SlowsItsCarrier_AndPaysOnDelivery()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Normal, false, true, false, GameMode.GoldRush);

            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "in the match");
            yield return null;
            Assert.IsTrue(HouseRules.Playing.StealsOn, "Gold Rush locks steals on");

            OrderHandler player = ScoreManager.Instance.orderHandlers[0];
            Assert.IsTrue(OrderManager.Instance.SpawnLode(), "a free order to send out");
            Order lode = Order.CurrentLode;
            Assert.IsNotNull(lode);
            Assert.IsTrue(lode.IsLode);
            Assert.AreEqual(GoldRushRules.LODE_WORTH, lode.Worth);

            player.AddOrder(lode);
            Assert.IsTrue(player.CarryingLode);
            lode.CountSteal();
            Assert.AreEqual(GoldRushRules.LODE_WORTH, lode.Worth, "a steal doesn't double it");

            int before = player.Score;
            player.DeliverOrder(lode);
            Assert.AreEqual(before + GoldRushRules.LODE_WORTH, player.Score);
            Assert.IsFalse(player.CarryingLode);
        }

        [UnityTest]
        public IEnumerator OneWave_EndsAfterTheFirst_IntoTheGoldenRound()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Normal, true, true, false, GameMode.Standard, 1);

            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "in the match");
            yield return null;

            OrderManager orders = OrderManager.Instance;
            Assert.AreEqual(orders.WaveLength, orders.TotalGameTime, 0.01f, "one wave's time");
            Assert.IsFalse(orders.FinalOrderActive);

            orders.wave = 1;
            orders.InitWave();

            Assert.IsTrue(orders.FinalOrderActive, "past the only wave: the golden round is next");
        }
    }
}
