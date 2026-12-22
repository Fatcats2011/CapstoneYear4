using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// The results screen in a real four-player local match. ResultsScreenCapture isn't a check: run by name, it films
    /// the podium to Logs/results (PNGs) for a look. The screen is an overlay canvas, so each frame is drawn through a
    /// camera of the test's own. They keep the test method bare around EnterPlayMode
    /// </summary>
    public class ResultsScreenTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const float LOADING = 90f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureFramerate = 0; // a film stopped part way
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            Loc.SetLanguage("en");
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
        }

        internal static IEnumerator Seconds(float seconds)
        {
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;)
                yield return null;
        }

        /// <summary>Players (four unless told) into a short match, with no golden round unless told, the quick way (a rematch skips the tutorial)</summary>
        internal static IEnumerator IntoAMatch(int players = 4, bool golden = false, GameMode mode = GameMode.Standard)
        {
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            // The first player joins on the title screen, the rest in player select (as ModesPlayTests)
            for (int player = 1; player <= players; player++)
            {
                TestPlayers.Add();
                deadline = Time.realtimeSinceStartup + 10;
                while (PlayerInstantiate.Instance.PlayerCount < player && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (player == 1)
                {
                    HouseRules.Current = new HouseRules(MatchLength.Short, true, golden, players >= 4, mode); // no CPU filling the seats of a smaller match
                    GameManager.Instance.SetGameState(GameState.PlayerSelect);
                }
            }
            Assert.AreEqual(players, PlayerInstantiate.Instance.PlayerCount, "the players joined");
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Begin, State(), "in the match");
            yield return null;
        }

        /// <summary>The money each seat ends on in an ordinary finish: seat 2 wins clearly</summary>
        internal static readonly int[] ORDINARY = { 420, 135, 975, 60 };

        /// <summary>A match's worth of things happen, each seat ends on its money (ORDINARY unless told), then the last wave ends: on to the results</summary>
        internal static IEnumerator PlayToTheResults(int[] money = null)
        {
            EndTheMatch(money);
            yield return UntilResults();
        }

        /// <summary>Waits for the results</summary>
        internal static IEnumerator UntilResults()
        {
            float deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.Results, State(), "the results");
        }

        /// <summary>
        /// With the golden round on, after the last wave: everyone confirms the golden round's loading screen, its cutscene is
        /// skipped, and the golden order is delivered (unless told not to), on to the results in the courtyard
        /// </summary>
        internal static IEnumerator PlayTheGoldenRound(bool deliver = true)
        {
            float deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.GoldenCutscene && Time.realtimeSinceStartup < deadline)
            {
                if (SceneFlow.Current.WaitingForConfirm)
                    SceneFlow.Current.ConfirmLoad();
                yield return null;
            }
            Assert.AreEqual(GameState.GoldenCutscene, State(), "the golden round");
            CutsceneManager.Instance.Skip();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.FinalPackage && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(GameState.FinalPackage, State(), "the golden round plays");
            if (!deliver)
                yield break;
            yield return Seconds(1f);
            OrderManager.Instance.GoldOrderDelivered();
        }

        /// <summary>Least time the round's 3, 2, 1, GO! takes on screen from the call (it may not have started yet)</summary>
        const float COUNTDOWN_SHOWN = PlayerInstantiate.DRIVE_COUNTDOWN + Scoreboard.GO_CLEAR;
        /// <summary>...and seconds after the driving starts until GO! has gone</summary>
        const float GO_GONE = 2f;

        /// <summary>Waits until the round's opening 3, 2, 1, GO! has gone from the screen (the countdown's animator at rest)</summary>
        internal static IEnumerator UntilTheCountdownHasGone()
        {
            float from = Time.time;
            float deadline = Time.realtimeSinceStartup + 20f;
            Animator countdown = CutsceneManager.Instance != null
                ? (Animator)typeof(CutsceneManager).GetField("cutsceneCountdownAnimation", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(CutsceneManager.Instance)
                : null;
            while (Time.realtimeSinceStartup < deadline
                   && (Time.time < from + COUNTDOWN_SHOWN || Time.time < PlayerInstantiate.DrivingFrom + GO_GONE
                       || (countdown != null && (countdown.IsInTransition(0) || !countdown.GetCurrentAnimatorStateInfo(0).IsName("Countdown_Idle")))))
                yield return null;
        }

        // The money each seat ends on, a match's worth of things, then the last wave ends (the results are on their way)
        internal static void EndTheMatch(int[] money = null)
        {
            // Seat 2 wins on deliveries, seat 0 steals, seat 3 swims, seat 1 is robbed
            money = money ?? ORDINARY;
            for (int seat = 0; seat < money.Length; seat++)
            {
                OrderHandler handler = OrderSync.HandlerIn(seat);
                if (handler != null)
                    handler.Score = money[seat];
            }
            if (money.Length == 4)
            {
                for (int i = 0; i < 6; i++)
                    FeatSync.Deliver(2, i < 2 ? Constants.OrderValue.Hard : Constants.OrderValue.Easy);
                FeatSync.Deliver(0, Constants.OrderValue.Medium);
                FeatSync.Deliver(1, Constants.OrderValue.Easy);
                for (int i = 0; i < 4; i++)
                {
                    FeatSync.Steal(0, false);
                    FeatSync.Rob(i < 3 ? 1 : 2);
                }
                for (int i = 0; i < 3; i++)
                    FeatSync.Sink(3);
                FeatSync.Sink(1);
                FeatSync.Bump(3, 0, 0.8f);
                FeatSync.Bump(3, 1, 0.5f);
                FeatSync.Strike(0, 2, false, false);
            }
            else
            {
                // Fewer players: a delivery and a dunk each, so there are awards to show
                for (int seat = 0; seat < money.Length; seat++)
                {
                    FeatSync.Deliver(seat, Constants.OrderValue.Easy);
                    if (seat > 0)
                        FeatSync.Sink(seat);
                }
            }

            OrderManager orders = OrderManager.Instance;
            orders.wave = Mathf.Max(orders.maxEasy.Length, orders.maxMedium.Length, orders.maxHard.Length);
            orders.InitWave();
        }

        // Where each seat's money came from, adding up to it, a different number of sources each (one to four), so a card
        // showing its rows early would stand out by its height and amounts
        static void EarnFromSources(int[] money)
        {
            for (int seat = 0; seat < money.Length; seat++)
            {
                int sources = Mathf.Min(seat + 1, MoneyRules.SOURCES), left = money[seat];
                for (int k = 0; k < sources; k++)
                {
                    int part = k == sources - 1 ? left : money[seat] / (sources + 1);
                    MoneySync.Earn(seat, (MoneySource)k, part);
                    left -= part;
                }
            }
        }

        /// <summary>Not a check: films the results screen to Logs/results for a look (run by name)</summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenCapture()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenCapture_InPlayMode("ordinary", 4, ORDINARY);
        }

        /// <summary>Not a check: a close finish (seat 2 beats seat 0 by 20 of 520)</summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenCapture_Close()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenCapture_InPlayMode("close", 4, new[] { 500, 135, 520, 60 });
        }

        /// <summary>Not a check: seats 0 and 2 tie for first</summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenCapture_TieForFirst()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenCapture_InPlayMode("tie", 4, new[] { 500, 135, 500, 60 });
        }

        /// <summary>Not a check: a three-ghost stand-off, seat 2 winning alone over seats 0 and 3 tied for second</summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenCapture_ThreeWay()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenCapture_InPlayMode("three-way", 4, new[] { 300, 60, 500, 300 });
        }

        /// <summary>Not a check: three players</summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenCapture_ThreePlayers()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenCapture_InPlayMode("three", 3, new[] { 420, 975, 135 });
        }

        /// <summary>Not a check: two players</summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenCapture_TwoPlayers()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenCapture_InPlayMode("two", 2, new[] { 420, 975 });
        }

        /// <summary>Not a check: the golden round on, so the results in the mansion courtyard</summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenCapture_CourtyardGolden()
        {
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return ResultsScreenCapture_InPlayMode("courtyard-golden", 4, ORDINARY, golden: true);
        }

        /// <summary>
        /// One filmed case of the whole-game check: the area (the courtyard after a golden round, else the city), the
        /// players and the money each ends on, the screen's shape, the language and the mode, and which extra frames to take
        /// </summary>
        internal sealed class Film
        {
            public string Name;
            public int Players = 4;
            public int[] Money;
            public bool Golden;
            public int Width = 1920, Height = 1080;
            public string Language = "en";
            public GameMode Mode = GameMode.Standard;
            public bool NoStageInTheCity; // the city as before the setup ran: the old load to the courtyard
            public bool PushIn;           // frames every 0.15 s across the Winner beat's push-in
            public bool CrownTail;        // frames every 0.25 s for 5 s after the reveal ends (the winner's crown)
            public bool ReelToWipe;       // frames as fast as they come from the match's end to the reveal, small
            public bool Sources;          // the money comes from sources (MoneySync), so the cards show where it came from
        }

        static readonly Dictionary<string, Film> FILMS = Films();

        /// <summary>The names of the films (ValueSource)</summary>
        static IEnumerable<string> FilmNames() => FILMS.Keys;

        static Dictionary<string, Film> Films()
        {
            Dictionary<string, Film> films = new Dictionary<string, Film>();
            void Add(Film film) => films[film.Name] = film;
            Dictionary<string, int[]>[] money =
            {
                null, null,
                new Dictionary<string, int[]> { ["ordinary"] = new[] { 420, 975 }, ["close"] = new[] { 500, 520 }, ["tie"] = new[] { 500, 500 } },
                new Dictionary<string, int[]> { ["ordinary"] = new[] { 420, 975, 135 }, ["close"] = new[] { 500, 520, 135 }, ["tie"] = new[] { 500, 500, 135 } },
                new Dictionary<string, int[]> { ["ordinary"] = ORDINARY, ["close"] = new[] { 500, 135, 520, 60 }, ["tie"] = new[] { 500, 135, 500, 60 } },
            };
            foreach (string area in new[] { "city", "courtyard" })
            {
                bool golden = area == "courtyard";
                for (int players = 2; players <= 4; players++)
                    foreach (KeyValuePair<string, int[]> kind in money[players])
                        Add(new Film
                        {
                            Name = area + "-" + players + "p-" + kind.Key, Players = players, Money = kind.Value, Golden = golden,
                            PushIn = players == 4 && kind.Key == "ordinary", CrownTail = players == 4 && kind.Key == "ordinary",
                        });
                foreach (string kind in new[] { "ordinary", "close" })
                    foreach ((string shape, int wide) in new[] { ("21x9", 2520), ("4x3", 1440), ("16x10", 1728) })
                    {
                        if (shape == "16x10" && kind != "ordinary")
                            continue;
                        Add(new Film { Name = area + "-4p-" + kind + "-" + shape, Money = money[4][kind], Golden = golden, Width = wide, PushIn = kind == "ordinary" });
                    }
            }
            // The longest language (German) and the most accented (Czech, Hungarian), on a close finish: TOO CLOSE TO CALL too
            foreach (string language in new[] { "de", "cs", "hu" })
                Add(new Film { Name = "city-4p-close-" + language, Money = money[4]["close"], Language = language });
            foreach (GameMode mode in new[] { GameMode.KingsCrown, GameMode.HotPotato, GameMode.Infection, GameMode.GoldRush })
                Add(new Film { Name = "city-" + mode.ToString().ToLowerInvariant(), Money = ORDINARY, Mode = mode });
            Add(new Film { Name = "city-nostage", Money = ORDINARY, NoStageInTheCity = true });
            Add(new Film { Name = "city-4p-tie3", Money = new[] { 500, 135, 500, 500 } });
            Add(new Film { Name = "city-4p-tie4", Money = new[] { 500, 500, 500, 500 } });
            Add(new Film { Name = "city-4p-close-money", Money = money[4]["close"], Sources = true });
            Add(new Film { Name = "city-reel-to-wipe", Money = ORDINARY, ReelToWipe = true, Width = 960, Height = 540 });
            return films;
        }

        /// <summary>
        /// Not a check: films one case of the whole-game check to Logs/results (run by name; DOA_FILM, a regex, picks which
        /// cases run, the rest are skipped)
        /// </summary>
        [UnityTest, Explicit]
        public IEnumerator ResultsScreenFilm([ValueSource(nameof(FilmNames))] string name)
        {
            string pick = System.Environment.GetEnvironmentVariable("DOA_FILM");
            if (string.IsNullOrEmpty(pick) || !System.Text.RegularExpressions.Regex.IsMatch(name, "^(" + pick + ")$"))
                Assert.Ignore("not picked by DOA_FILM");
            ResultsStageSetup.EnsureBuilt();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return Capture(FILMS[name]);
        }

        /// <summary>Most frames filmed between the match's end and the results (the wipe, with no golden round)</summary>
        const int BEFORE_FRAMES = 40;

        /// <summary>Seconds of the reveal between two frames of the film</summary>
        const float FRAME_EVERY = 0.5f;

        static IEnumerator ResultsScreenCapture_InPlayMode(string name, int players, int[] money, bool golden = false)
        {
            yield return Capture(new Film { Name = name, Players = players, Money = money, Golden = golden });
        }

        /// <summary>The game's frames a second while filming (Time.captureFramerate)</summary>
        const int CAPTURE_RATE = 30;

        // The picture's size for this film
        static int width = 1920, height = 1080;

        // The results camera takes the picture's shape (in batch mode the screen is 640 x 480): the cards are placed by it
        static void KeepTheShape()
        {
            Camera podium = ResultsMenu.Instance != null ? ResultsMenu.Instance.ResultsCamera : null;
            if (podium != null)
                podium.aspect = (float)width / height;
        }

        static IEnumerator Frame()
        {
            KeepTheShape();
            yield return null;
            KeepTheShape();
        }

        // The city's stage gone, as before the setup ran (the courtyard keeps its own)
        static void DestroyTheCityStage()
        {
            foreach (ResultsStage stage in Object.FindObjectsOfType<ResultsStage>(true))
                Object.DestroyImmediate(stage.gameObject);
        }

        // A frame every FRAME_EVERY seconds from the match's end (with a golden round, the golden order's delivery) to the
        // results, named before-<name>-<nn>.png (what the players see: the wipe and nothing else over the game). Then a frame every
        // FRAME_EVERY seconds of the reveal, from the wipe to two seconds past its end, named <name>-<nn>.png; the game
        // held still (time scale 0) while each is taken, so each is at its time. Push-in frames are push-<name>-<nn>.png,
        // the crown's crown-<name>-<nn>.png; every frame's time is in <name>-times.txt
        static IEnumerator Capture(Film film)
        {
            string name = film.Name;
            width = film.Width;
            height = film.Height;
            Loc.SetLanguage(film.Language);
            yield return IntoAMatch(film.Players, film.Golden, film.Mode);
            Loc.SetLanguage(film.Language);
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "results");
            Directory.CreateDirectory(folder);
            if (film.NoStageInTheCity)
                DestroyTheCityStage();
            // As a real match ends: long after its opening countdown
            yield return UntilTheCountdownHasGone();
            if (film.Mode != GameMode.Standard)
            {
                // The mode plays a while first, so its things are out in the city (the crown, the potato, the gold)
                yield return Seconds(6f);
            }
            // From the match's end the game's clock moves a set step a frame, however long a frame takes to film, so every
            // frame is at the time it says (the reel, the wipe and the reveal all run on the game's clock)
            Time.captureFramerate = CAPTURE_RATE;
            if (film.Mode == GameMode.HotPotato)
            {
                // Each holder in turn goes out until one is left: places by order out, as a real match ends
                float deadline = Time.realtimeSinceStartup + 60f;
                while (State() == GameState.Begin && Time.realtimeSinceStartup < deadline)
                {
                    ModeMatch match = ModeMatch.Current;
                    if (match == null || match.IsOver)
                        break;
                    if (match.PotatoSeat != ModeMatch.NONE)
                    {
                        match.BurnFuse(Time.time);
                        yield return Seconds(1.5f);
                    }
                    yield return null;
                }
            }
            else
            {
                EndTheMatch(film.Money);
                if (film.Sources)
                    EarnFromSources(film.Money);
            }
            if (film.Golden)
            {
                yield return PlayTheGoldenRound(deliver: false);
                yield return UntilTheCountdownHasGone();
                OrderManager.Instance.GoldOrderDelivered();
            }
            System.Text.StringBuilder times = new System.Text.StringBuilder();
            float from = Time.realtimeSinceStartup, fromGame = Time.time;
            int frames = film.ReelToWipe ? 400 : BEFORE_FRAMES;
            for (int before = 0; before < frames && State() != GameState.Results; before++)
            {
                float scale = Time.timeScale;
                Time.timeScale = 0f;
                times.AppendLine("before " + before.ToString("000") + " real " + (Time.realtimeSinceStartup - from).ToString("F2") + " game " + (Time.time - fromGame).ToString("F2")
                    + " state " + State() + " reel " + HighlightReel.Playing + " wiped " + (ResultsMenu.Instance != null && ResultsMenu.Instance.Wiped));
                yield return Shoot(Path.Combine(folder, "before-" + name + "-" + before.ToString(film.ReelToWipe ? "000" : "00") + ".png"));
                Time.timeScale = scale;
                if (film.ReelToWipe)
                {
                    // As often as the game moves on: a few frames' worth of the game's own time
                    float until = Time.time + 0.06f, cap = Time.realtimeSinceStartup + 1f;
                    while (Time.time < until && Time.realtimeSinceStartup < cap && State() != GameState.Results)
                        yield return Frame();
                    continue;
                }
                float next = Time.time + FRAME_EVERY, most = Time.realtimeSinceStartup + 10f;
                while (Time.time < next && Time.realtimeSinceStartup < most && State() != GameState.Results)
                    yield return Frame();
            }
            float resultsDeadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Results && Time.realtimeSinceStartup < resultsDeadline)
                yield return Frame();
            Assert.AreEqual(GameState.Results, State(), "the results");
            KeepTheShape();

            ResultsReveal reveal = ResultsMenu.Instance.Reveal;
            float length = reveal != null ? reveal.Plan.Length : 8f;
            float started = Time.realtimeSinceStartup;
            // Every frame to take, by the reveal's clock: the regular ones, then the push-in's and the crown's
            List<(float at, string file)> shots = new List<(float, string)>();
            float end = film.ReelToWipe ? 1.5f : length + 2f;
            for (int shot = 0; shot * FRAME_EVERY <= end + 0.001f; shot++)
                shots.Add((shot * FRAME_EVERY, name + "-" + shot.ToString("00") + ".png"));
            if (film.PushIn && reveal != null)
            {
                float winner = reveal.Plan.Beats.First(b => b.Kind == RevealBeatKind.Winner).At;
                for (int shot = 0; shot <= 10; shot++)
                    shots.Add((winner - 0.3f + shot * 0.15f, "push-" + name + "-" + shot.ToString("00") + ".png"));
            }
            if (film.CrownTail)
                for (int shot = 0; shot <= 20; shot++)
                    shots.Add((length + shot * 0.25f, "crown-" + name + "-" + shot.ToString("00") + ".png"));
            times.AppendLine("reveal length " + length.ToString("F2") + (reveal != null ? " close " + reveal.Plan.Close + " beats " + string.Join(", ", reveal.Plan.Beats.Select(b => b.Kind + "@" + b.At.ToString("F1"))) : " (no reveal)"));
            foreach ((float at, string file) in shots.OrderBy(s => s.at))
            {
                float deadline = Time.realtimeSinceStartup + 30f;
                while ((reveal != null ? reveal.Clock : Time.realtimeSinceStartup - started) < at && Time.realtimeSinceStartup < deadline)
                    yield return Frame();
                Time.timeScale = 0f;
                times.AppendLine(file + " at " + at.ToString("F2") + " clock " + (reveal != null ? reveal.Clock : Time.realtimeSinceStartup - started).ToString("F3"));
                yield return Shoot(Path.Combine(folder, file));
                Time.timeScale = 1f;
            }
            times.Append(AccentProbe());
            File.WriteAllText(Path.Combine(folder, name + "-times.txt"), times.ToString());
            Time.captureFramerate = 0;
            Loc.SetLanguage("en");
            // The stage's camera marks, for the reveal to come
            if (ResultsStage.InScene != null)
                foreach (StageShot mark in System.Enum.GetValues(typeof(StageShot)))
                    yield return Shoot(Path.Combine(folder, "mark-" + name + "-" + mark + ".png"), ResultsStage.InScene.Mark(mark));
            File.WriteAllText(Path.Combine(folder, "podium.txt"), PodiumProbe());
            yield return Seconds(0.2f);
        }

        // Every drawn accent (AccentOverlay) as the reveal ends: each mark's square and the text's letters, in the text's own
        // units, to check the marks against their letters off the film
        static string AccentProbe()
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            foreach (AccentOverlay overlay in Object.FindObjectsOfType<AccentOverlay>())
            {
                TMPro.TMP_Text shown = overlay.GetComponent<TMPro.TMP_Text>();
                text.AppendLine($"accents on {NameOf(overlay.transform)} '{shown.text}' size {shown.fontSize:F1} scale {overlay.transform.lossyScale.x:F4} layer {overlay.gameObject.layer}");
                foreach (UnityEngine.UI.Image mark in overlay.GetComponentsInChildren<UnityEngine.UI.Image>(false))
                    text.AppendLine($"  mark at {mark.rectTransform.localPosition:F1} size {mark.rectTransform.sizeDelta.x:F1} colour {mark.color} material {(mark.material != null ? mark.material.name : "-")} layer {mark.gameObject.layer}");
                for (int i = 0; i < shown.textInfo.characterCount; i++)
                {
                    TMPro.TMP_CharacterInfo letter = shown.textInfo.characterInfo[i];
                    if (letter.isVisible)
                        text.AppendLine($"  '{letter.character}' #{letter.index} x {letter.bottomLeft.x:F1}..{letter.topRight.x:F1} y {letter.bottomLeft.y:F1}..{letter.topLeft.y:F1} ascender {letter.ascender:F1} size {letter.pointSize:F1}");
                }
            }
            return text.ToString();
        }

        // Where the camera, the spots the players stand on, and every renderer between the camera and them are
        static string PodiumProbe()
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            Camera cam = ResultsMenu.Instance.ResultsCamera;
            text.AppendLine($"camera {cam.transform.position:F2} euler {cam.transform.eulerAngles:F1} fov {cam.fieldOfView} path {NameOf(cam.transform)}");
            Vector3 centre = Vector3.zero;
            ResultsStage stage = ResultsStage.InScene;
            if (stage != null)
            {
                // The stage's steps, and its marks
                for (int step = 0; step < 4; step++)
                {
                    Vector3 spot = stage.StepSpot(new RevealSpot { Step = step });
                    text.AppendLine($"step {step} {spot:F2} viewport {cam.WorldToViewportPoint(spot):F3} group x {stage.ViewportX(new RevealSpot { Step = step }, 16f / 9f, cam.fieldOfView):F3}");
                    centre += spot / 4f;
                }
                foreach (StageShot shot in System.Enum.GetValues(typeof(StageShot)))
                    text.AppendLine($"mark {shot} {stage.Mark(shot).position:F2} euler {stage.Mark(shot).eulerAngles:F1}");
                text.AppendLine($"stage {stage.transform.position:F2} euler {stage.transform.eulerAngles:F1} open {stage.IsOpen}");
            }
            else
            {
                ResultsMovementController moves = Object.FindObjectOfType<ResultsMovementController>(true);
                Transform[] spots = (Transform[])typeof(ResultsMovementController).GetField("playerSpawns", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(moves);
                foreach (Transform spot in spots)
                {
                    text.AppendLine($"spot {NameOf(spot)} {spot.position:F2} viewport {cam.WorldToViewportPoint(spot.position):F3}");
                    centre += spot.position / spots.Length;
                }
            }
            for (int i = 0; i < PlayerInstantiate.Instance.PlayerCount; i++)
            {
                OrderHandler h = ScoreManager.Instance.GetHandlerOfIndex(i);
                Rigidbody ball = h.transform.parent.GetComponentInChildren<Rigidbody>();
                Transform model = h.transform.parent.Find(ScooterLook.MODEL);
                text.AppendLine($"place {i} ball {ball.position:F2} vp {cam.WorldToViewportPoint(ball.position):F3} model {(model != null ? model.position.ToString("F2") + " vp " + cam.WorldToViewportPoint(model.position).ToString("F3") : "none")} handler {h.transform.position:F2} vp {cam.WorldToViewportPoint(h.transform.position):F3}");
            }
            foreach (Renderer r in Object.FindObjectsOfType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                Bounds b = r.bounds;
                if (Vector3.Distance(b.center, centre) > 60f)
                    continue;
                Vector3 v = cam.WorldToViewportPoint(b.center);
                text.AppendLine($"renderer {NameOf(r.transform)} centre {b.center:F1} size {b.size:F1} viewport {v:F2} depth {v.z:F1}");
            }
            return text.ToString();
        }

        static string NameOf(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent)
                path = p.name + "/" + path;
            return t.gameObject.scene.name + ":" + path;
        }

        // The podium through the results camera, then every overlay canvas over it through a camera far from the world
        // (an overlay canvas draws to no picture), put together here: 1920 x 1080. The podium goes into a float picture:
        // URP draws a camera's scene in its target's format, and the game's (the screen) gets an HDR buffer, so an 8-bit
        // picture would clamp everything brighter than white before the exposure and tonemapping and film it too dark
        static IEnumerator Shoot(string file, Transform pose = null)
        {
            int WIDTH = width, HEIGHT = height;
            KeepTheShape();
            RenderTexture world = RenderTexture.GetTemporary(WIDTH, HEIGHT, 24, RenderTextureFormat.DefaultHDR, RenderTextureReadWrite.Linear);
            RenderTexture overlay = RenderTexture.GetTemporary(WIDTH, HEIGHT, 24);
            Camera camera = new GameObject("Results Capture").AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, -20000f, 0f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.targetTexture = overlay;

            List<Canvas> overlays = new List<Canvas>();
            foreach (Canvas canvas in Object.FindObjectsOfType<Canvas>())
            {
                if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay || !canvas.isActiveAndEnabled)
                    continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 50f;
                overlays.Add(canvas);
            }
            WideScreens.FitAll(); // for the picture's shape, not the batch window's
            // The canvas takes the picture's size at the end of a frame, and the views that lay themselves out by it
            // do so in the next one's LateUpdate
            yield return null;
            yield return null;
            yield return null;
            if (!File.Exists(file + ".txt"))
                File.WriteAllText(file + ".txt", Layout());
            Canvas.ForceUpdateCanvases();
            camera.Render();

            Camera podium = ResultsMenu.Instance != null ? ResultsMenu.Instance.ResultsCamera : null;
            if (podium == null || !podium.enabled)
            {
                // Before the results: every view drawn to the screen, lowest first, as the screen shows them
                foreach (Camera view in Camera.allCameras.Where(c => c != camera && c.targetTexture == null).OrderBy(c => c.depth))
                {
                    view.targetTexture = world;
                    view.Render();
                    view.targetTexture = null;
                }
            }
            else
            {
                // From a pose: the camera moved there for this picture only (its animation puts it back next frame)
                Vector3 position = podium.transform.position;
                Quaternion rotation = podium.transform.rotation;
                if (pose != null)
                    podium.transform.SetPositionAndRotation(pose.position, pose.rotation);
                podium.targetTexture = world;
                podium.Render();
                podium.targetTexture = null;
                podium.transform.SetPositionAndRotation(position, rotation);
            }

            Color32[] back = ReadLinear(world, WIDTH, HEIGHT);
            Color32[] front = Read(overlay, WIDTH, HEIGHT);
            for (int i = 0; i < back.Length; i++)
            {
                // The overlay's colours are already multiplied by their alpha; its alpha came out squared
                float through = 1f - Mathf.Sqrt(front[i].a / 255f);
                back[i] = new Color32((byte)Mathf.Min(255f, front[i].r + back[i].r * through), (byte)Mathf.Min(255f, front[i].g + back[i].g * through),
                    (byte)Mathf.Min(255f, front[i].b + back[i].b * through), 255);
            }
            Texture2D frame = new Texture2D(WIDTH, HEIGHT, TextureFormat.RGBA32, false);
            frame.SetPixels32(back);
            File.WriteAllBytes(file, frame.EncodeToPNG());
            Object.Destroy(frame);

            foreach (Canvas canvas in overlays)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
            camera.targetTexture = null;
            Object.Destroy(camera.gameObject);
            RenderTexture.ReleaseTemporary(world);
            RenderTexture.ReleaseTemporary(overlay);
        }

        // The results canvas's boxes, for a look at where everything is
        static string Layout()
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            text.AppendLine("screen " + Screen.width + " x " + Screen.height);
            if (ResultsMenu.Instance != null)
                Describe(ResultsMenu.Instance.GetComponentInParent<Canvas>().rootCanvas.transform, 0, text);
            return text.ToString();
        }

        static void Describe(Transform box, int depth, System.Text.StringBuilder text)
        {
            RectTransform rect = box as RectTransform;
            UnityEngine.UI.Graphic graphic = box.GetComponent<UnityEngine.UI.Graphic>();
            text.AppendLine(new string(' ', depth * 2) + box.name + (box.gameObject.activeSelf ? "" : " (off)") + " at " + box.localPosition.ToString("F0")
                + " scale " + box.localScale.x.ToString("F2") + (rect != null ? " size " + rect.rect.size.ToString("F0") : "")
                + (graphic != null ? " " + graphic.GetType().Name + (graphic.enabled ? "" : " (not drawn)") : "")
                + (box.GetComponent<CanvasGroup>() != null ? " alpha " + box.GetComponent<CanvasGroup>().alpha.ToString("F2") : "") + " layer " + box.gameObject.layer);
            if (depth < 4)
            {
                foreach (Transform child in box)
                    Describe(child, depth + 1, text);
            }
        }

        // A float picture in linear light, as the screen would show it (encoded as an ordinary picture is)
        static Color32[] ReadLinear(RenderTexture picture, int width, int height)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = picture;
            Texture2D frame = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true);
            frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            frame.Apply();
            RenderTexture.active = before;
            Color[] pixels = frame.GetPixels();
            Object.Destroy(frame);
            Color32[] encoded = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
                encoded[i] = pixels[i].gamma;
            return encoded;
        }

        static Color32[] Read(RenderTexture picture, int width, int height)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = picture;
            Texture2D frame = new Texture2D(width, height, TextureFormat.RGBA32, false);
            frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            frame.Apply();
            RenderTexture.active = before;
            Color32[] pixels = frame.GetPixels32();
            Object.Destroy(frame);
            return pixels;
        }
    }
}
