using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// The results reveal in a real four-player local match, in the mansion courtyard after the golden round and in the
    /// city with none: it runs, the prompt opens only when it ends, the results raised twice run one reveal, a rematch or
    /// the way back to the lobby from the city works, and with no stage anywhere the courtyard still shows the results the
    /// old way. Enters Play Mode and loads the match scenes (a minute or so each). No lambda captures a local: after
    /// EnterPlayMode even assigning one throws
    /// </summary>
    public class ResultsRevealPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const float REVEAL_LONGEST = 20f; // seconds, wall clock, for any reveal to end

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= DestroyTheStage;
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
        }

        static IEnumerator IntoTheResults()
        {
            yield return ResultsScreenTests.IntoAMatch();
            yield return ResultsScreenTests.PlayToTheResults();
        }

        static IEnumerator UntilDone(ResultsReveal reveal)
        {
            float deadline = Time.realtimeSinceStartup + REVEAL_LONGEST;
            while (reveal != null && !reveal.Done && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        static int CardsUp(ResultsAwardsView cards)
        {
            return Enumerable.Range(0, 4).Count(i => cards.CardOf(i) != null && cards.CardOf(i).activeSelf);
        }

        static int AwardsShown(ResultsAwardsView cards)
        {
            return Enumerable.Range(0, 4).Count(i => cards.AwardShown(i));
        }

        // Each player's horns as the results show them: how many glow less than their material (ResultsStage.HORN_GLOW)
        static int HornsTonedDown()
        {
            int toned = 0;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            for (int place = 0; place < PlayerInstantiate.Instance.PlayerCount; place++)
            {
                OrderHandler handler = ScoreManager.Instance.GetHandlerOfIndex(place);
                foreach (Renderer renderer in handler.transform.parent.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] slots = renderer.sharedMaterials;
                    for (int slot = 0; slot < slots.Length; slot++)
                    {
                        if (slots[slot] == null || !slots[slot].name.StartsWith(ResultsStage.HORN_MATERIAL))
                            continue;
                        renderer.GetPropertyBlock(block, slot);
                        if (!block.isEmpty && block.GetColor("_EmissionColor").maxColorComponent < slots[slot].GetColor("_EmissionColor").maxColorComponent * 0.5f)
                            toned++;
                    }
                }
            }
            return toned;
        }

        static Rigidbody BallOf(int place)
        {
            OrderHandler handler = ScoreManager.Instance.GetHandlerOfIndex(place);
            return handler.transform.parent.GetComponentInChildren<Rigidbody>();
        }

        // What an online leaver does to the match, as PlayerInstantiate.RemoveRemotePlayer does it: their orders back, the
        // seat left, their player gone, and ScoreManager's handlers rebuilt from the roster (seat order, one shorter)
        static void LeaveLikeARemotePlayer(int seat)
        {
            PlayerRoster roster = PlayerInstantiate.Instance.Roster;
            PlayerSlot slot = roster[seat];
            OrderHandler orders = slot.Player.GetComponentInChildren<OrderHandler>(true);
            if (orders != null)
                orders.ReleaseOrders();
            roster.LeaveSlot(seat);
            Object.Destroy(slot.Player);
            ScoreManager.Instance.UpdateOrderHandlers(roster);
        }

        [UnityTest]
        public IEnumerator ALeaverOnline_RebuildsTheHandlers_EveryoneElseStillLandsOnTheirOwnStep()
        {
            const int LEAVER = 1; // second place: in the stand-off, so gone before their beat
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoTheResults();

            ResultsReveal reveal = ResultsMenu.Instance.Reveal;
            Assert.IsNotNull(reveal, "the reveal runs");
            RevealPlan plan = reveal.Plan;
            Rigidbody[] balls = new Rigidbody[4];
            for (int place = 0; place < 4; place++)
                balls[place] = BallOf(place);
            int seat = OrderSync.SeatOf(ScoreManager.Instance.GetHandlerOfIndex(LEAVER));
            Assert.AreNotEqual(LEAVER, seat, "the seat isn't the place, so the rebuilt list shifts (ORDINARY: seat 0 is second)");
            while (reveal != null && reveal.Clock < 1f)
                yield return null;

            LeaveLikeARemotePlayer(seat);
            yield return null;
            Assert.AreEqual(3, PlayerInstantiate.Instance.PlayerCount, "one left");
            yield return UntilDone(reveal);

            Assert.IsTrue(reveal != null && reveal.Done, "the reveal ends");
            for (int place = 0; place < 4; place++)
            {
                if (place == LEAVER)
                    continue;
                Assert.Less(Vector3.Distance(balls[place].transform.position, ResultsStage.InScene.StepSpot(plan.Spots[place])), 0.1f, "place " + place + " on its own step");
            }
            ResultsAwardsView cards = ResultsMenu.Instance.Cards;
            Assert.IsFalse(cards.CardOf(LEAVER).activeSelf, "the leaver's card never comes up");
            Assert.AreEqual(3, CardsUp(cards), "everyone else's does");
        }

        // An online client's own wipe (its results arrive with nothing covering): a remote player leaves in it, so
        // ScoreManager's list is rebuilt in seat order (SomeScores: seat 3 leads, seat 0 last, the reverse). The reveal
        // still crowns the leader: their ghost on the top step, their score on the first card
        [UnityTest]
        public IEnumerator ALeaverOnline_DuringTheClientsWipe_TheLeaderStillWins()
        {
            const int LEAVER = 1, LEADER = 3; // SomeScores: seat 1 200, seat 3 400 (the most)
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch();
            SomeScores();
            Rigidbody leaderBall = OrderSync.HandlerIn(LEADER).transform.parent.GetComponentInChildren<Rigidbody>();

            GameManager.Instance.SetGameState(GameState.Results);
            yield return ResultsScreenTests.Seconds(0.4f);
            Assert.IsTrue(ResultsMenu.Instance.Wiped, "still under the wipe");
            LeaveLikeARemotePlayer(LEAVER);
            yield return null;
            Assert.AreEqual(3, PlayerInstantiate.Instance.PlayerCount, "one left");

            float deadline = Time.realtimeSinceStartup + 5f;
            while (ResultsMenu.Instance.Reveal == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            ResultsReveal reveal = ResultsMenu.Instance.Reveal;
            Assert.IsNotNull(reveal, "the reveal runs");
            yield return UntilDone(reveal);
            Assert.IsTrue(reveal != null && reveal.Done, "the reveal ends");

            Vector3 top = ResultsStage.InScene.StepSpot(new RevealSpot { Step = 0, Slot = 0 });
            Assert.Less(Vector3.Distance(leaderBall.transform.position, top), 0.1f, "the leader on the top step: " + leaderBall.transform.position + " top " + top);
            Assert.AreEqual(ResultsScoreRules.ScoreText(HouseRules.Playing.Mode, 400, 1), ResultsMenu.Instance.Cards.Money(0), "the first card is the leader's, with their score");
        }

        // With no stage (the old page, in the courtyard) the scores wait for the camera's move: a remote player leaving in
        // that wait rebuilds ScoreManager's list in seat order (ORDINARY: seat 2 leads, seat 3 last). The first card is
        // still the leader's
        [UnityTest]
        public IEnumerator NoStage_ALeaverBeforeTheScores_TheLeaderStillFirst()
        {
            const int LEAVER = 3;
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch();
            DestroyTheStage(default, default); // the city's: the match ends by loading the courtyard
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += DestroyTheStage;
            yield return ResultsScreenTests.PlayToTheResults();
            Assert.IsNull(ResultsStage.InScene, "no stage");

            yield return ResultsScreenTests.Seconds(1f);
            Assert.IsFalse(ResultsMenu.Instance.ScoresShown, "the scores not up yet");
            LeaveLikeARemotePlayer(LEAVER);
            yield return null;
            int best = 0;
            for (int seat = 0; seat < 4; seat++)
            {
                if (seat != LEAVER)
                    best = Mathf.Max(best, OrderSync.HandlerIn(seat).Score);
            }
            Assert.AreNotEqual(best, ScoreManager.Instance.GetHandlerOfIndex(0).Score, "the rebuilt list doesn't start with the leader");

            float deadline = Time.realtimeSinceStartup + 12f;
            while (!ResultsMenu.Instance.canQuit && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(ResultsMenu.Instance.ScoresShown, "the scores came up");
            Assert.AreEqual(ResultsScoreRules.ScoreText(HouseRules.Playing.Mode, best, 1), ResultsMenu.Instance.Cards.Money(0), "the first card is the leader's, with their score");
        }

        static string ActiveScene()
        {
            return UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
        }

        [UnityTest]
        public IEnumerator GoldenOn_TheRevealRuns_ThenThePromptOpens()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch(4, golden: true);
            ResultsScreenTests.EndTheMatch();
            yield return ResultsScreenTests.PlayTheGoldenRound();
            yield return ResultsScreenTests.UntilResults();

            Assert.AreEqual(ResultsStageSetup.COURTYARD, ActiveScene(), "the results in the courtyard");
            yield return RevealThenPrompt();
        }

        [UnityTest]
        public IEnumerator GoldenOff_TheRevealRunsInTheCity_ThenThePromptOpens()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoTheResults();

            Assert.AreEqual(ResultsCitySetup.CITY, ActiveScene(), "the results in the city");
            yield return RevealThenPrompt();
        }

        // The reveal runs with the prompt shut, then it opens with every card and award up
        static IEnumerator RevealThenPrompt()
        {
            ResultsMenu menu = ResultsMenu.Instance;
            ResultsReveal reveal = menu.Reveal;
            Assert.IsNotNull(ResultsStage.InScene, "the stage");
            Assert.IsTrue(ResultsStage.InScene.IsOpen, "open");
            Assert.IsNotNull(reveal, "the reveal runs");
            ResultsAwardsView cards = menu.Cards;
            Assert.IsNotNull(cards, "the cards");
            Assert.IsNotNull(reveal.Plan, "the reveal's plan");
            Assert.GreaterOrEqual(HornsTonedDown(), 4, "every player's horns glow less on the stage");
            float length = reveal.Plan.Length;

            while (reveal.Clock < length - 0.3f && !reveal.Done)
            {
                Assert.IsFalse(menu.canQuit, "the prompt can't be answered during the reveal: " + reveal.Clock);
                yield return null;
            }
            for (int i = 0; i < 4; i++)
                Assert.IsFalse(cards.AwardShown(i), "no award before the Hold beat: " + i);

            yield return UntilDone(reveal);
            Assert.IsTrue(reveal.Done, "the reveal ends");
            yield return null;
            Assert.IsTrue(menu.canQuit, "the prompt opens as it ends");
            Transform prompt = cards.transform.parent.Find("Back To Lobby");
            Assert.IsTrue(prompt != null && prompt.gameObject.activeInHierarchy, "the return prompt shows");
            Assert.AreEqual(4, CardsUp(cards), "every card is up");
            yield return ResultsScreenTests.Seconds(2f);
            Assert.Greater(AwardsShown(cards), 0, "the awards fill in on the cards");
        }

        [UnityTest]
        public IEnumerator GoldenOff_RematchFromTheCity_StartsANewMatch()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoTheResults();
            yield return UntilDone(ResultsMenu.Instance.Reveal);

            SceneFlow.Current.Rematch(); // as the vote does online, and the pause menu's Restart
            float deadline = Time.realtimeSinceStartup + 90f;
            while (State() == GameState.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.AreEqual(GameState.Begin, State(), "a fresh match, the tutorial skipped");
            Assert.AreEqual(ResultsCitySetup.CITY, ActiveScene(), "in the city");
            Assert.IsNotNull(ResultsStage.InScene, "the fresh city's stage");
            Assert.IsFalse(ResultsStage.InScene.IsOpen, "hidden for the match");
            Assert.IsFalse(ResultsStage.InScene.transform.Find("Show").gameObject.activeInHierarchy, "nothing of it shows");
            Assert.IsFalse(ResultsMenu.Instance.ResultsCameraOn, "the players' own views");
            Assert.IsNull(ResultsMenu.Instance.Reveal, "no reveal");
            Assert.AreEqual(4, PlayerInstantiate.Instance.PlayerCount, "everyone still in");
        }

        [UnityTest]
        public IEnumerator GoldenOff_BackToLobbyFromTheCity_ReachesPlayerSelect()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoTheResults();
            yield return UntilDone(ResultsMenu.Instance.Reveal);
            yield return null;
            Assert.IsTrue(ResultsMenu.Instance.canQuit, "the prompt is open");

            ResultsMenu.Instance.ConfirmMenu(); // any player's A or B, in a local match
            float deadline = Time.realtimeSinceStartup + 90f;
            while (State() != GameState.PlayerSelect && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.AreEqual(GameState.PlayerSelect, State(), "the lobby");
            Assert.AreNotEqual(ResultsCitySetup.CITY, ActiveScene(), "out of the city");
            Assert.AreEqual(4, PlayerInstantiate.Instance.PlayerCount, "everyone still in it");
        }

        const float WIPE_CLOSES = 1.2f; // game seconds the results' wipe takes to cover the screen (ResultsMenu.WIPE_SECONDS 1.25)

        // The match's music, as loud as it plays now (SoundManager fades it for the reveal)
        static float MusicVolume()
        {
            AudioSource music = (AudioSource)typeof(SoundManager).GetField("musicSource",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(SoundManager.Instance);
            return music.volume;
        }

        // A score each, the match still on (its end would start the local wipe of its own)
        static void SomeScores()
        {
            for (int seat = 0; seat < 4; seat++)
                OrderSync.HandlerIn(seat).Score = 100 * (seat + 1);
        }

        // Nothing of the results is on screen or started yet: no results camera, no stage, no reveal, no cards, the
        // music as it was
        static void NothingOfTheResults(float music, string when)
        {
            Assert.IsFalse(ResultsMenu.Instance.ResultsCameraOn, "no results camera " + when);
            Assert.IsNull(ResultsMenu.Instance.Reveal, "no reveal " + when);
            Assert.IsFalse(ResultsStage.InScene.IsOpen, "the stage shut " + when);
            ResultsAwardsView cards = ResultsMenu.Instance.Cards;
            Assert.IsTrue(cards == null || CardsUp(cards) == 0, "no card " + when);
            Assert.IsFalse(ResultsMenu.Instance.canQuit, "no prompt " + when);
            Assert.AreEqual(music, MusicVolume(), 0.001f, "the music untouched " + when);
        }

        // Results that arrive with nothing covering the screen (an online client: its host played the wipe) wait for their
        // own wipe to close before anything of them shows or starts, then the reveal runs
        [UnityTest]
        public IEnumerator GoldenOff_ResultsWithNothingCovering_WaitForTheWipe()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch();
            SomeScores();
            Assert.IsFalse(ResultsMenu.Instance.Wiped, "nothing covers the screen");

            float music = MusicVolume();
            GameManager.Instance.SetGameState(GameState.Results);
            float from = Time.time;
            yield return null;
            Assert.IsTrue(ResultsMenu.Instance.Wiped, "the wipe plays");
            while (Time.time < from + WIPE_CLOSES)
            {
                NothingOfTheResults(music, "at " + (Time.time - from).ToString("0.00") + " s");
                yield return null;
            }

            float deadline = Time.realtimeSinceStartup + 5f;
            while (ResultsMenu.Instance.Reveal == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(ResultsMenu.Instance.Reveal, "the reveal starts once the wipe has closed");
            Assert.IsTrue(ResultsMenu.Instance.ResultsCameraOn, "the results camera");
            Assert.IsTrue(ResultsStage.InScene.IsOpen, "the stage open");
            Assert.IsFalse(ResultsMenu.Instance.Wiped, "the wipe opens on it");
        }

        // Results left while their wipe still closes (a rematch, the menus): nothing of them opens later, and the wipe
        // doesn't stay over what came next
        [UnityTest]
        public IEnumerator GoldenOff_ResultsLeftUnderTheWipe_NothingOpensLater()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch();
            SomeScores();

            float music = MusicVolume();
            GameManager.Instance.SetGameState(GameState.Results);
            yield return ResultsScreenTests.Seconds(0.4f);
            GameManager.Instance.ApplyGameState(GameState.Begin);
            yield return ResultsScreenTests.Seconds(2f);

            NothingOfTheResults(music, "after leaving");
            Assert.IsFalse(ResultsMenu.Instance.Wiped, "the wipe opened again");
        }

        // The local city path: the scoreboard and a match's hint go as the wipe starts, the match still on under it
        [UnityTest]
        public IEnumerator GoldenOff_TheWipeToTheResults_HidesTheScoreboardAndHints()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch();
            yield return ResultsScreenTests.UntilTheCountdownHasGone();
            yield return null;
            Assert.IsTrue(Scoreboard.Showing, "the scoreboard shows in the match");
            ControllerPrompts.Instance.ShowHint("a match's hint", 10f);

            ResultsMenu.Instance.StartCoroutine(ResultsMenu.Instance.WipeThenResults());
            yield return null;
            yield return null;
            Assert.AreEqual(GameState.Begin, State(), "the match is still on under the wipe");
            Assert.IsFalse(Scoreboard.Showing, "no scoreboard over the wipe");
            Assert.IsFalse(ControllerPrompts.Instance.IsHintShown, "no hint over the wipe");
            yield return ResultsScreenTests.UntilResults();
            Assert.IsFalse(Scoreboard.Showing, "none over the results");
        }

        // Hot Potato's out players' WATCHING labels (their own overlay canvas, ModeVisuals) and whether one shows now
        static Canvas SpectateCanvas()
        {
            GameObject holder = GameObject.Find("Spectating");
            return holder != null ? holder.GetComponent<Canvas>() : null;
        }

        static int WatchingLabels()
        {
            Canvas canvas = SpectateCanvas();
            if (canvas == null)
                return 0;
            int labels = 0;
            foreach (Transform child in canvas.transform)
                if (child.name.StartsWith("Watching") && child.gameObject.activeInHierarchy)
                    labels++;
            return labels;
        }

        static bool AWatchingLabelShows()
        {
            Canvas canvas = SpectateCanvas();
            return canvas != null && canvas.enabled && WatchingLabels() > 0;
        }

        // Hot Potato, a local player out and watching: their WATCHING label shows in the match, never over the wipe to the
        // results (it would name the last player in, the winner), and is gone in the results
        [UnityTest]
        public IEnumerator HotPotato_TheWipeToTheResults_HidesTheWatchingLabel()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch(4, mode: GameMode.HotPotato);

            ModeMatch match = ModeMatch.Current;
            Assert.IsNotNull(match, "a Hot Potato match");
            float deadline = Time.realtimeSinceStartup + TimedModeRules.POTATO_DELAY + 8f;
            while (match.PotatoSeat != 0 && Time.realtimeSinceStartup < deadline)
            {
                if (match.PotatoSeat != ModeMatch.NONE)
                    match.Touch(match.PotatoSeat, 0, Time.time);
                yield return null;
            }
            Assert.AreEqual(0, match.PotatoSeat, "seat 0 holds it");
            match.BurnFuse(Time.time);
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.IsTrue(match.IsOut(0), "seat 0 is out");
            Assert.IsTrue(AWatchingLabelShows(), "their WATCHING label shows in the match");

            ResultsMenu.Instance.StartCoroutine(ResultsMenu.Instance.WipeThenResults());
            yield return null;
            while (ResultsMenu.Instance.Wiped && State() != GameState.Results)
            {
                Assert.IsFalse(AWatchingLabelShows(), "no WATCHING label over the wipe");
                yield return null;
            }
            yield return ResultsScreenTests.UntilResults();
            yield return null;
            Assert.AreEqual(0, WatchingLabels(), "the label is gone in the results");
        }

        // The pause menu's Main Menu under the local city wipe (PauseMenu.ReturnToMenu): the way to the menu starts, and the
        // results are never applied on top of it, nor does the wipe stay up
        [UnityTest]
        public IEnumerator GoldenOff_MenuUnderTheWipeToTheResults_NoResultsLater()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch();

            ResultsMenu.Instance.StartCoroutine(ResultsMenu.Instance.WipeThenResults());
            yield return ResultsScreenTests.Seconds(0.4f);
            Assert.IsTrue(ResultsMenu.Instance.Wiped, "the wipe plays");
            SceneFlow.Current.ReturnToMenu();
            yield return null;
            Assert.AreEqual(GameState.Loading, State(), "on the way to the menu");

            float from = Time.time;
            while (Time.time < from + 2f && ResultsMenu.Instance != null)
            {
                Assert.AreNotEqual(GameState.Results, State(), "no results at " + (Time.time - from).ToString("0.00") + " s");
                yield return null;
            }
            Assert.IsNotNull(ResultsMenu.Instance, "the game scene still up behind the loading screen");
            Assert.IsFalse(ResultsMenu.Instance.Wiped, "the wipe opened again");
            Assert.IsNull(ResultsMenu.Instance.Reveal, "no reveal");
        }

        [UnityTest]
        public IEnumerator ResultsTwice_OneRevealRuns()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoTheResults();

            ResultsReveal first = ResultsMenu.Instance.Reveal;
            float deadline = Time.realtimeSinceStartup + REVEAL_LONGEST;
            while (first != null && first.Clock < 5.5f && Time.realtimeSinceStartup < deadline)
                yield return null; // two cards and the stand-off up, two ghosts on their steps
            Assert.Greater(PodiumPerformer.Count, 0, "the first reveal's ghosts are performing");

            // A client's queued state, a late joiner: the results again
            GameManager.Instance.ApplyGameState(GameState.Results);
            yield return null;

            Assert.IsTrue(first == null, "the first reveal stopped");
            Assert.AreEqual(1, Object.FindObjectsOfType<ResultsReveal>().Length, "one reveal");
            ResultsReveal reveal = ResultsMenu.Instance.Reveal;
            Assert.Less(reveal.Clock, 1f, "the reveal starts again");
            Assert.AreEqual(0, PodiumPerformer.Count, "nobody performs before arriving again");
            Assert.AreEqual(0, CardsUp(ResultsMenu.Instance.Cards), "every card down again");
            Assert.IsFalse(ResultsMenu.Instance.canQuit);

            yield return UntilDone(reveal);
            Assert.IsTrue(reveal.Done);
            yield return ResultsScreenTests.Seconds(0.5f);

            Assert.AreEqual(1, Object.FindObjectsOfType<ResultsReveal>().Length, "still one reveal");
            Assert.AreEqual(4, PodiumPerformer.Count, "four ghosts performing");
            Assert.AreEqual(1, Object.FindObjectsOfType<ResultsAwardsView>().Length, "one set of cards");
            Assert.AreEqual(4, CardsUp(ResultsMenu.Instance.Cards), "four cards");
            Light[] stepLights = ResultsStage.InScene.GetComponentsInChildren<Light>().Where(l => l.name.StartsWith("Step Light")).ToArray();
            Assert.AreEqual(4, stepLights.Count(l => l.enabled), "four steps lit");
            RevealPlan plan = reveal.Plan;
            for (int place = 0; place < 4; place++)
            {
                Rigidbody ball = BallOf(place);
                Assert.Less(Vector3.Distance(ball.transform.position, ResultsStage.InScene.StepSpot(plan.Spots[place])), 0.1f, "place " + place + " on its step: " + ball.name + " at " + ball.transform.position + " body " + ball.position + " step " + ResultsStage.InScene.StepSpot(plan.Spots[place]));
                Assert.IsTrue(ball.isKinematic, "held there by the reveal");
            }
            Assert.IsTrue(ResultsMenu.Instance.canQuit);
        }

        // The city and courtyard as they were before the setup tool ran: no stage. The courtyard's is destroyed as it loads,
        // before its Start sets the results
        static void DestroyTheStage(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            foreach (ResultsStage stage in Object.FindObjectsOfType<ResultsStage>(true))
                Object.DestroyImmediate(stage.gameObject);
        }

        [UnityTest]
        public IEnumerator NoStage_ResultsStillShowAndOpenThePrompt()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenTests.IntoAMatch();
            DestroyTheStage(default, default); // the city's: the match ends by loading the courtyard
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += DestroyTheStage;
            yield return ResultsScreenTests.PlayToTheResults();

            Assert.IsNull(ResultsStage.InScene, "no stage");
            Assert.IsNull(ResultsMenu.Instance.Reveal, "no reveal without a stage");
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!ResultsMenu.Instance.canQuit && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.IsTrue(ResultsMenu.Instance.ResultsCameraOn, "the results camera");
            Assert.IsTrue(ResultsMenu.Instance.ScoresShown, "the scores came up");
            Assert.AreEqual(4, CardsUp(ResultsMenu.Instance.Cards), "every card");
            Assert.IsTrue(ResultsMenu.Instance.canQuit, "the prompt opens");
            Transform prompt = ResultsMenu.Instance.Cards.transform.parent.Find("Back To Lobby");
            Assert.IsTrue(prompt != null && prompt.gameObject.activeInHierarchy, "the return prompt shows");

            // Each ball on its old spot, P1 to P4 (held across: it can still settle downwards)
            ResultsMovementController moves = Object.FindObjectOfType<ResultsMovementController>(true);
            Transform[] spots = (Transform[])typeof(ResultsMovementController).GetField("playerSpawns", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(moves);
            for (int place = 0; place < 4; place++)
            {
                Vector3 ball = BallOf(place).position, spot = spots[place].position;
                Assert.Less(Vector2.Distance(new Vector2(ball.x, ball.z), new Vector2(spot.x, spot.z)), 0.05f, "place " + place + " over P" + (place + 1));
                Assert.LessOrEqual(ball.y, spot.y + 0.05f, "and not above it");
            }
        }
    }
}
