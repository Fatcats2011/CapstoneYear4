using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// Not a check: a polish tour. Plays a local 4-player game from the title screen to the results with test pads and films
    /// each screen along the way (every camera plus every screen canvas, at 1920 x 1080), plus short bursts across each
    /// change of screen, to Logs/screen-tour. A step that doesn't arrive is noted in tour.txt and the tour goes on. Run by name
    /// </summary>
    public class ScreenTourCapture
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const float PRESS_EVERY = 0.5f;
        static Vector2Int SIZE = new Vector2Int(1920, 1080);

        static string folder;
        static readonly StringBuilder notes = new StringBuilder();
        static int shot;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            SIZE = new Vector2Int(1920, 1080);
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
        }

        [UnityTest, Explicit]
        public IEnumerator ScreenTourCapture_FilmsEveryScreen()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "screen-tour");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            notes.Clear();
            shot = 0;

            // Splash and title
            yield return Burst("splash", 3, 0.4f);
            yield return Until(() => State() == GameState.Menu, 60f, "the title screen", (Gamepad)null, GamepadButton.South);
            yield return Wait(3f);
            yield return Shoot("title");
            TestPlayers.Add();
            yield return Until(() => Players() >= 1, 10f, "player 1 to join", (Gamepad)null, GamepadButton.South);
            Gamepad host = TestPlayers.Pads[0];
            yield return Wait(1f);
            yield return Shoot("title-joined");

            // Options: every page
            yield return Until(() => State() == GameState.Options, 15f, "Options", host,
                () => MainMenu.Instance.Selected == TitleEntry.Options ? GamepadButton.South : GamepadButton.DpadDown);
            yield return Burst("options-open", 4, 0.12f);
            for (int page = 0; page < 4 && OptionsMenu.Instance != null; page++)
            {
                yield return Shoot("options-page" + page);
                OptionsMenu.Instance.TurnPage(true);
                yield return Wait(0.6f);
            }
            yield return Until(() => State() == GameState.Menu, 10f, "back to the title", host, GamepadButton.East);
            yield return Wait(1f);

            // Credits
            yield return Until(() => State() == GameState.Credits, 10f, "Credits", host,
                () => MainMenu.Instance.Selected == TitleEntry.Credits ? GamepadButton.South : GamepadButton.DpadDown);
            yield return Burst("credits", 8, 3f);
            yield return Until(() => State() == GameState.Menu, 10f, "back to the title from Credits", host, GamepadButton.East);
            yield return Wait(1f);

            // Local play: player select with one, then four
            yield return Until(() => State() == GameState.PlayerSelect, 15f, "player select", host,
                () => MainMenu.Instance.Selected == TitleEntry.Local ? GamepadButton.South : GamepadButton.DpadUp);
            yield return Burst("playerselect-open", 4, 0.15f);
            yield return Wait(1.5f);
            yield return Shoot("playerselect-1");
            for (int joined = 2; joined <= Constants.MAX_PLAYERS; joined++)
            {
                TestPlayers.Add();
                yield return Until(() => Players() >= joined, 10f, "player " + joined + " to join", (Gamepad)null, GamepadButton.South);
            }
            yield return Wait(2f);
            yield return Shoot("playerselect-4");
            Gamepad[] pads = TestPlayers.Pads.ToArray();
            PressOnAll(pads, GamepadButton.South);
            yield return Wait(1f);
            yield return Shoot("playerselect-ready");

            // Loading (the controls screen) and the opening cutscene
            yield return Until(() => State() == GameState.Loading, 30f, "the loading screen", pads, GamepadButton.South);
            yield return Burst("loading", 4, 0.5f);
            yield return Until(() => State() != GameState.Loading, 240f, "the game scene", pads, GamepadButton.South);
            yield return Burst("cutscene", 6, 1.5f);
            yield return Until(() => State() == GameState.Tutorial, 60f, "the tutorial", (Gamepad)null, GamepadButton.South);
            yield return Wait(4f);
            yield return Shoot("tutorial");

            foreach (TutorialHandler handler in Object.FindObjectsOfType<TutorialHandler>())
                handler.TeachHandler(TutorialType.Final);
            if (OrderManager.Instance != null)
                OrderManager.Instance.DeleteActiveOrders();
            yield return Until(() => State() == GameState.Begin, 20f, "the first wave", (Gamepad)null, GamepadButton.South);
            yield return Burst("round-start", 6, 0.5f);

            // Driving: hold the throttle and film the HUD
            for (float until = Time.realtimeSinceStartup + 8f; Time.realtimeSinceStartup < until;)
            {
                foreach (Gamepad pad in pads)
                    InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f, leftStick = new Vector2(0.3f, 0f) });
                yield return null;
            }
            foreach (Gamepad pad in pads)
                InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Shoot("driving");

            // Pause
            Press(host, GamepadButton.Start);
            yield return Until(() => Time.timeScale == 0f, 5f, "the pause menu", (Gamepad)null, GamepadButton.South);
            yield return Burst("pause", 3, 0.2f);
            yield return Until(() => Time.timeScale == 1f, 10f, "the game to resume", host, GamepadButton.South);

            // Run the clock down: the golden round, the reel, the results
            SetClock(3f);
            yield return Until(() => State() == GameState.GoldenCutscene || State() == GameState.FinalPackage, 30f, "the golden round", pads, GamepadButton.South);
            yield return Burst("golden", 6, 1f);
            yield return Until(() => State() == GameState.FinalPackage, 30f, "the golden round to play", pads, GamepadButton.South);
            yield return Wait(3f);
            yield return Shoot("golden-round");
            OrderManager.Instance.StartCoroutine(OrderManager.Instance.PostGameClarity(true)); // as the golden parcel's delivery ends it
            notes.AppendLine("golden round ended by hand");
            yield return Burst("match-end", 10, 1.5f);
            yield return Until(() => State() == GameState.Results, 120f, "the results", pads, GamepadButton.South);
            yield return Burst("results", 12, 1.5f);

            log.Dispose();
            notes.AppendLine();
            notes.AppendLine("Errors and warnings in the log: " + log.Problems.Count);
            foreach (string problem in log.Problems.Take(40))
                notes.AppendLine("- " + problem.Split('\n')[0]);
            File.WriteAllText(Path.Combine(folder, "tour.txt"), notes.ToString());
            Debug.Log("Screen tour: " + shot + " shots in " + folder);
        }

        // The match clock, set by hand (the waves run it down from here)
        static void SetClock(float seconds)
        {
            if (OrderManager.Instance == null)
                return;
            const BindingFlags ANY = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(OrderManager).GetField("gameTimer", ANY).SetValue(OrderManager.Instance, seconds);
            typeof(OrderManager).GetField("waveTimer", ANY).SetValue(OrderManager.Instance, seconds);
            OrderManager.Instance.wave = Mathf.Max(OrderManager.Instance.wave, HouseRules.Playing.WavesPlayed - 1); // the last wave
            notes.AppendLine("clock set to " + seconds + " s in " + State());
        }

        /// <summary>Options only: every page, the lift picture moving, and the controls screen over Options, to Logs/screen-tour</summary>
        [UnityTest, Explicit]
        public IEnumerator ScreenTourCapture_FilmsOptions()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "screen-tour");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            notes.Clear();
            shot = 0;
            yield return Until(() => State() == GameState.Menu, 60f, "the title screen", (Gamepad)null, GamepadButton.South);
            TestPlayers.Add();
            yield return Until(() => Players() >= 1, 10f, "player 1 to join", (Gamepad)null, GamepadButton.South);
            Gamepad host = TestPlayers.Pads[0];
            yield return Wait(1f);
            yield return Until(() => State() == GameState.Options, 15f, "Options", host,
                () => MainMenu.Instance.Selected == TitleEntry.Options ? GamepadButton.South : GamepadButton.DpadDown);
            yield return Wait(1.5f);
            yield return Burst("options-lift", 6, 0.35f);
            for (int page = 0; page < 5 && OptionsMenu.Instance != null; page++)
            {
                yield return Shoot("options-page" + page + "-" + OptionsMenu.Instance.Book.Current.Name);
                OptionsMenu.Instance.TurnPage(true);
                yield return Wait(0.6f);
            }
            typeof(OptionsMenu).GetMethod("OpenControls", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(OptionsMenu.Instance, null);
            yield return Wait(1f);
            yield return Shoot("options-controls");
            File.WriteAllText(Path.Combine(folder, "tour.txt"), notes.ToString());
        }

        /// <summary>
        /// The 2026-12-16 playtest items, to Logs/screen-tour: a scooter turned round in the local lobby, the hold ring on the
        /// cutscene's skip, the tutorial driven flat out by every player (where each gets to is in tour.txt), and the HUD
        /// with a keyboard player in 4-player split-screen
        /// </summary>
        [UnityTest, Explicit]
        public IEnumerator ScreenTourCapture_FilmsLobbySpinAndTutorial()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "screen-tour");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            notes.Clear();
            shot = 0;
            // A keyboard reaches the game only with focus, which a batch run never has (KeyboardPlayerTests)
            InputSettings.EditorInputBehaviorInPlayMode focus = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keys = InputSystem.AddDevice<Keyboard>("DoA Tour Keyboard");
            yield return Until(() => State() == GameState.Menu, 60f, "the title screen", (Gamepad)null, GamepadButton.South);
            TestPlayers.Add();
            yield return Until(() => Players() >= 1, 10f, "player 1 to join", (Gamepad)null, GamepadButton.South);
            Gamepad host = TestPlayers.Pads[0];
            yield return Wait(1f);
            yield return Until(() => State() == GameState.PlayerSelect, 15f, "player select", host,
                () => MainMenu.Instance.Selected == TitleEntry.Local ? GamepadButton.South : GamepadButton.DpadUp);
            yield return Wait(3f);
            TestPlayers.Add();
            TestPlayers.Add();
            for (float until = Time.realtimeSinceStartup + 15f; Players() < 4 && Time.realtimeSinceStartup < until;)
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
                yield return Wait(0.2f);
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return Wait(0.5f);
            }
            yield return Wait(3f);
            NoteLights();
            yield return Shoot("lobby-before");
            for (int turn = 1; turn <= 4; turn++)
            {
                for (float turned = 0f; turned < 90f;)
                {
                    InputSystem.QueueStateEvent(host, new GamepadState { rightStick = new Vector2(1f, 0f) });
                    turned += LobbySpin.DEGREES_PER_SECOND * Time.unscaledDeltaTime;
                    yield return null;
                }
                InputSystem.QueueStateEvent(host, new GamepadState());
                yield return Wait(0.3f);
                yield return Shoot("lobby-turned-" + turn * 90);
            }

            // Into the match; the opening cutscene's skip held halfway (a pad, then the keyboard)
            Gamepad[] pads = TestPlayers.Pads.ToArray();
            for (float until = Time.realtimeSinceStartup + 240f; State() != GameState.MainLoop && State() != GameState.StartingCutscene && Time.realtimeSinceStartup < until;)
            {
                PressOnAll(pads, GamepadButton.South);
                TapKey(Key.Space);
                yield return Wait(PRESS_EVERY);
            }
            yield return Wait(SkipHold.SHOW_AFTER + 1.5f);
            InputSystem.QueueStateEvent(host, new GamepadState().WithButton(GamepadButton.South));
            yield return Wait(0.3f);
            yield return Shoot("hold-ring-pad");
            InputSystem.QueueStateEvent(host, new GamepadState());
            yield return Wait(0.5f);
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
            yield return Wait(0.3f);
            yield return Shoot("hold-ring-keyboard");
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Until(() => State() == GameState.Tutorial, 60f, "the tutorial", (Gamepad)null, GamepadButton.South);

            // Everyone flat out down their lane, boosting whenever the ring is full
            float started = Time.realtimeSinceStartup, nextNote = 0f;
            int second = 0;
            while (State() == GameState.Tutorial && Time.realtimeSinceStartup < started + 60f)
            {
                second = (int)((Time.realtimeSinceStartup - started) * 2f);
                bool boost = second % 4 < 2;
                foreach (Gamepad pad in pads)
                {
                    GamepadState held = new GamepadState { rightTrigger = 1f };
                    InputSystem.QueueStateEvent(pad, boost ? held.WithButton(GamepadButton.South) : held);
                }
                InputSystem.QueueStateEvent(keys, boost ? new KeyboardState(Key.W, Key.Space) : new KeyboardState(Key.W));
                if (Time.realtimeSinceStartup >= nextNote)
                {
                    nextNote = Time.realtimeSinceStartup + 5f;
                    NoteSeats();
                    yield return Shoot("tutorial-" + (int)(Time.realtimeSinceStartup - started));
                }
                yield return null;
            }
            NoteSeats();
            foreach (Gamepad pad in pads)
                InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Wait(10f);
            NoteSeats();
            yield return Shoot("round-hud");
            File.WriteAllText(Path.Combine(folder, "tour.txt"), notes.ToString());
            if (keys != null && keys.added)
                InputSystem.RemoveDevice(keys);
            InputSystem.settings.editorInputBehaviorInPlayMode = focus;
            InputSystem.settings.backgroundBehavior = background;
        }

        /// <summary>
        /// A local match with MATCH RULES' Tutorial off and its bots: the tutorial's area is gone before the opening
        /// cutscene, the match goes straight to the first wave, and every bot drives
        /// </summary>
        [UnityTest, Explicit]
        public IEnumerator ScreenTourCapture_PlaysWithTheTutorialOff()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "screen-tour");
            Directory.CreateDirectory(folder);
            shot = 100;
            yield return Until(() => State() == GameState.Menu, 60f, "the title screen", (Gamepad)null, GamepadButton.South);
            TestPlayers.Add();
            yield return Until(() => Players() >= 1, 10f, "player 1 to join", (Gamepad)null, GamepadButton.South);
            Gamepad host = TestPlayers.Pads[0];
            yield return Wait(1f);
            yield return Until(() => State() == GameState.PlayerSelect, 15f, "player select", host,
                () => MainMenu.Instance.Selected == TitleEntry.Local ? GamepadButton.South : GamepadButton.DpadUp);
            yield return Wait(2f);
            RulesPanel.Instance.Open(HouseRules.Normal);
            yield return Wait(0.5f);
            yield return Shoot("rules");
            RulesPanel.Instance.Close();
            HouseRules.Current = new HouseRules(MatchLength.Short, true, true, tutorial: false);
            Gamepad[] pads = TestPlayers.Pads.ToArray();
            for (float until = Time.realtimeSinceStartup + 240f; State() != GameState.MainLoop && State() != GameState.Begin && Time.realtimeSinceStartup < until;)
            {
                PressOnAll(pads, GamepadButton.South);
                yield return Wait(PRESS_EVERY);
            }
            yield return Wait(1f);
            Assert.IsNull(GameObject.Find("TutorialAreaParent"), "the area is gone");
            Assert.AreEqual(0, Object.FindObjectsOfType<CutoutHandler>().Length, "with its cutouts");
            Assert.AreEqual(0, Object.FindObjectsOfType<TutorialTrigger>().Length, "and its triggers");
            yield return Shoot("off-cutscene");
            yield return Until(() => State() == GameState.Begin || State() == GameState.MainLoop, 90f, "the first wave", (Gamepad)null, GamepadButton.South);
            yield return Wait(4f);
            notes.Clear();
            NoteSeats();
            yield return Wait(8f);
            NoteSeats();
            yield return Shoot("off-round");
            File.WriteAllText(Path.Combine(folder, "off.txt"), notes.ToString());
        }

        /// <summary>
        /// The screens where text and HUD parts have crossed, in any language, player count and screen shape, to
        /// Logs/hud-tour/DOA_TOUR_NAME: set DOA_TOUR_LANG (en, de...), DOA_TOUR_PLAYERS (1 to 4) and DOA_TOUR_SIZE
        /// (1920x1080, 1920x1200, 2560x1080, 1024x768)
        /// </summary>
        [UnityTest, Explicit]
        public IEnumerator ScreenTourCapture_FilmsTheHud()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            string[] size = (System.Environment.GetEnvironmentVariable("DOA_TOUR_SIZE") ?? "1920x1080").Split('x');
            SIZE = new Vector2Int(int.Parse(size[0]), int.Parse(size[1]));
            int players = int.Parse(System.Environment.GetEnvironmentVariable("DOA_TOUR_PLAYERS") ?? "4");
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "hud-tour", System.Environment.GetEnvironmentVariable("DOA_TOUR_NAME") ?? "tour");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            notes.Clear();
            shot = 0;
            yield return Until(() => State() == GameState.Menu, 60f, "the title screen", (Gamepad)null, GamepadButton.South);
            Loc.SetLanguage(System.Environment.GetEnvironmentVariable("DOA_TOUR_LANG") ?? "en");
            TestPlayers.Add();
            yield return Until(() => Players() >= 1, 10f, "player 1 to join", (Gamepad)null, GamepadButton.South);
            Gamepad host = TestPlayers.Pads[0];
            yield return Wait(2f);
            yield return Shoot("title");
            yield return Until(() => State() == GameState.Options, 15f, "Options", host,
                () => MainMenu.Instance.Selected == TitleEntry.Options ? GamepadButton.South : GamepadButton.DpadDown);
            yield return Wait(1.5f);
            for (int page = 0; page < 4 && OptionsMenu.Instance != null; page++)
            {
                yield return Shoot("options-" + page);
                OptionsMenu.Instance.TurnPage(true);
                yield return Wait(0.6f);
            }
            typeof(OptionsMenu).GetMethod("OpenControls", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(OptionsMenu.Instance, null);
            yield return Wait(0.8f);
            yield return Shoot("controls");
            yield return Until(() => State() == GameState.Menu, 20f, "back to the title", host, GamepadButton.East);
            yield return Wait(1f);
            yield return Until(() => State() == GameState.PlayerSelect, 15f, "player select", host,
                () => MainMenu.Instance.Selected == TitleEntry.Local ? GamepadButton.South : GamepadButton.DpadUp);
            for (int joined = 2; joined <= players; joined++)
            {
                TestPlayers.Add();
                yield return Until(() => Players() >= joined, 10f, "player " + joined + " to join", (Gamepad)null, GamepadButton.South);
            }
            yield return Wait(2.5f);
            yield return Shoot("lobby");
            HouseRules.Current = new HouseRules(MatchLength.Short, false, false, false, GameMode.Standard, 3, 150, true);
            yield return Wait(0.5f);
            yield return Shoot("lobby-rules-changed");
            RulesPanel.Instance.Open(HouseRules.Current);
            yield return Wait(0.6f);
            yield return Shoot("rules");
            RulesPanel.Instance.Open(HouseRules.Normal); // every row it has
            yield return Wait(0.3f);
            yield return Shoot("rules-every-row");
            RulesPanel.Instance.Close();
            HouseRules.Current = HouseRules.Normal;
            Gamepad[] pads = TestPlayers.Pads.ToArray();
            PressOnAll(pads, GamepadButton.South);
            yield return Wait(1f);
            yield return Shoot("lobby-ready");
            yield return Until(() => State() == GameState.Loading, 30f, "the loading screen", pads, GamepadButton.South);
            yield return Wait(1.5f);
            yield return Shoot("loading");
            yield return Until(() => State() == GameState.Tutorial, 300f, "the tutorial", pads, GamepadButton.South);
            yield return Wait(3f);
            yield return Shoot("tutorial");
            yield return Wait(3f);
            yield return Shoot("tutorial-lesson");
            foreach (Respawn respawn in Object.FindObjectsOfType<Respawn>())
                respawn.StartRespawnCoroutine();
            foreach (TutorialHandler handler in Object.FindObjectsOfType<TutorialHandler>())
                handler.TeachHandler(TutorialType.Final);
            if (OrderManager.Instance != null)
                OrderManager.Instance.DeleteActiveOrders();
            yield return Until(() => State() == GameState.Begin, 20f, "the first wave", (Gamepad)null, GamepadButton.South);
            yield return Burst("round-start", 5, 1.2f);

            // Every player gets a package, then drives and boosts
            for (float until = Time.realtimeSinceStartup + 20f; OrderManager.Instance.ActiveOrders.Count < players && Time.realtimeSinceStartup < until;)
                yield return null;
            int seat = 0;
            foreach (Order order in OrderManager.Instance.ActiveOrders.Where(o => o.PlayerHolding == null).Take(players).ToList())
                OrderSync.HandlerIn(seat++).AddOrder(order);
            for (int i = 0; i < 3; i++)
            {
                yield return Drive(pads, 1.2f, false);
                yield return Shoot("carrying-" + i);
            }
            for (int press = 0; press < 2; press++)
            {
                foreach (Gamepad pad in pads)
                    InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f }.WithButton(GamepadButton.South));
                for (int frame = 0; frame < 4; frame++)
                    yield return Shoot("boost-" + press + "-" + frame);
                yield return Drive(pads, 6f, false);
            }
            yield return Shoot("later");
            Press(host, GamepadButton.Start);
            yield return Until(() => Time.timeScale == 0f, 5f, "the pause menu", (Gamepad)null, GamepadButton.South);
            yield return Shoot("pause");
            yield return Until(() => Time.timeScale == 1f, 10f, "the game to resume", host, GamepadButton.South);
            SetClock(3f);
            yield return Until(() => State() == GameState.FinalPackage, 60f, "the golden round", pads, GamepadButton.South);
            yield return Wait(4f);
            yield return Shoot("golden");
            OrderManager.Instance.StartCoroutine(OrderManager.Instance.PostGameClarity(true));
            yield return Until(() => State() == GameState.Results, 120f, "the results", pads, GamepadButton.South);
            yield return Wait(9f);
            yield return Shoot("results");
            yield return Until(() => State() == GameState.PlayerSelect, 60f, "the lobby after the results", host, GamepadButton.South);
            yield return Wait(3f);
            yield return Shoot("lobby-after");
            File.WriteAllText(Path.Combine(folder, "tour.txt"), notes.ToString());
        }

        static IEnumerator Drive(Gamepad[] pads, float seconds, bool boost)
        {
            GamepadState held = new GamepadState { rightTrigger = 1f, leftStick = new Vector2(0.25f, 0f) };
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;)
            {
                foreach (Gamepad pad in pads)
                    InputSystem.QueueStateEvent(pad, boost ? held.WithButton(GamepadButton.South) : held);
                yield return null;
            }
        }

        static Keyboard keys;

        static void TapKey(Key key)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(key));
            InputSystem.QueueStateEvent(keys, new KeyboardState());
        }

        static void NoteSeats()
        {
            notes.AppendLine("seats at " + Time.realtimeSinceStartup.ToString("F1") + " in " + State());
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
            {
                BallDriving ball = slot.Player.GetComponentInChildren<BallDriving>(true);
                TutorialHandler handler = slot.Player.GetComponentInChildren<TutorialHandler>(true);
                OrderHandler orders = slot.Player.GetComponentInChildren<OrderHandler>(true);
                notes.AppendLine("  seat " + slot.Index + (slot.IsBot ? " CPU" : "") + " at " + ball.transform.position + " learnt " + (handler != null && handler.HasLearnt)
                    + " holds " + (orders != null ? orders.HeldCount : 0));
            }
        }

        static void NoteLights()
        {
            foreach (Light light in Object.FindObjectsOfType<Light>())
                notes.AppendLine("light " + light.transform.root.name + "/../" + light.name + " " + light.type + " on " + light.isActiveAndEnabled + " intensity " + light.intensity
                    + " range " + light.range + " at " + light.transform.position + " facing " + light.transform.forward + " mask " + light.cullingMask);
        }

        static IEnumerator Wait(float seconds)
        {
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;)
                yield return null;
        }

        static IEnumerator Until(System.Func<bool> done, float seconds, string step, Gamepad pad, System.Func<GamepadButton> button)
        {
            float until = Time.realtimeSinceStartup + seconds, nextPress = Time.realtimeSinceStartup + PRESS_EVERY;
            while (!done())
            {
                if (Time.realtimeSinceStartup > until)
                {
                    notes.AppendLine("NOT REACHED: " + step + " (state " + State() + ", scene " + ActiveScene() + ")");
                    yield return Shoot("stuck-" + step.Replace(' ', '-'));
                    yield break;
                }
                if (pad != null && Time.realtimeSinceStartup >= nextPress)
                {
                    Press(pad, button());
                    nextPress = Time.realtimeSinceStartup + PRESS_EVERY;
                }
                yield return null;
            }
            notes.AppendLine("reached " + step + " at " + Time.realtimeSinceStartup.ToString("F1") + " s");
        }

        static IEnumerator Until(System.Func<bool> done, float seconds, string step, Gamepad pad, GamepadButton button)
        {
            return Until(done, seconds, step, pad, () => button);
        }

        static IEnumerator Until(System.Func<bool> done, float seconds, string step, Gamepad[] pads, GamepadButton button)
        {
            float until = Time.realtimeSinceStartup + seconds, nextPress = 0f;
            while (!done())
            {
                if (Time.realtimeSinceStartup > until)
                {
                    notes.AppendLine("NOT REACHED: " + step + " (state " + State() + ", scene " + ActiveScene() + ")");
                    yield return Shoot("stuck-" + step.Replace(' ', '-'));
                    yield break;
                }
                if (Time.realtimeSinceStartup >= nextPress)
                {
                    PressOnAll(pads, button);
                    nextPress = Time.realtimeSinceStartup + PRESS_EVERY;
                }
                yield return null;
            }
            notes.AppendLine("reached " + step + " at " + Time.realtimeSinceStartup.ToString("F1") + " s");
        }

        // Several shots a set time apart, to see a change of screen as it plays
        static IEnumerator Burst(string name, int count, float apart)
        {
            for (int i = 0; i < count; i++)
            {
                yield return Shoot(name + "-" + i);
                yield return Wait(apart);
            }
        }

        /// <summary>
        /// The screen as a player would see it: every camera drawing to the screen, in depth order with its own viewport, then
        /// every screen canvas over them (moved for the shot onto a camera of their own, by sorting order)
        /// </summary>
        static IEnumerator Shoot(string name)
        {
            RenderTexture picture = RenderTexture.GetTemporary(SIZE.x, SIZE.y, 24);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = picture;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = before;

            // URP draws cameras in its own loop (Camera.Render here gave black): for a frame, every Base camera drawing to
            // the screen draws into the picture instead, in its own viewport, with its stack of Overlay cameras
            List<Camera> retargeted = Camera.allCameras.Where(c => c.targetTexture == null).ToList(); // the Overlay ones too: their canvases are laid out for their own target's shape, else the batch window's
            foreach (Camera camera in retargeted)
                camera.targetTexture = picture;

            // The screen canvases on a camera of their own, over clear (URP's base cameras always clear, so it can't draw over the world)
            RenderTexture uiPicture = RenderTexture.GetTemporary(SIZE.x, SIZE.y, 24, RenderTextureFormat.ARGB32);
            Camera ui = new GameObject("Tour UI Camera").AddComponent<Camera>();
            ui.transform.position = new Vector3(0f, -20000f, 0f);
            ui.clearFlags = CameraClearFlags.SolidColor;
            ui.backgroundColor = new Color(0f, 0f, 0f, 0f);
            ui.depth = 1000f;
            ui.cullingMask = 0;
            ui.targetTexture = uiPicture;
            StringBuilder shown = new StringBuilder();
            foreach (Canvas canvas in Object.FindObjectsOfType<Canvas>())
            {
                if (canvas.isRootCanvas && canvas.isActiveAndEnabled)
                    shown.AppendLine("    canvas " + canvas.name + " " + canvas.renderMode + " order " + canvas.sortingOrder
                        + (canvas.worldCamera != null ? " on " + canvas.worldCamera.name : "") + " scale " + canvas.transform.lossyScale);
            }
            foreach (Camera camera in Object.FindObjectsOfType<Camera>(true))
            {
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                shown.AppendLine("    camera " + camera.name + " " + camera.isActiveAndEnabled + " " + data.renderType + " rect " + camera.rect + " pixels " + camera.pixelRect + " stack "
                    + (data.renderType == CameraRenderType.Base && data.cameraStack != null ? string.Join(", ", data.cameraStack.Select(c => c != null ? c.name + (c.isActiveAndEnabled ? "" : " (off)") : "none")) : ""));
            }
            List<Canvas> overlays = new List<Canvas>();
            foreach (Canvas canvas in Object.FindObjectsOfType<Canvas>())
            {
                if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay || !canvas.isActiveAndEnabled)
                    continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = ui;
                canvas.planeDistance = 50f + (1000 - Mathf.Clamp(canvas.sortingOrder, -1000, 1000)) * 0.01f;
                ui.cullingMask |= 1 << canvas.gameObject.layer;
                overlays.Add(canvas);
            }
            Canvas.ForceUpdateCanvases();
            WideScreens.FitAll(); // for the picture's shape, not the batch window's
            yield return null;
            yield return null;

            Texture2D frame = Read(picture), over = Read(uiPicture);
            Color32[] world = frame.GetPixels32(), drawn = over.GetPixels32();
            for (int i = 0; i < world.Length; i++)
            {
                float cover = Mathf.Sqrt(drawn[i].a / 255f); // drawn over clear: colour premultiplied, alpha squared
                world[i] = new Color32((byte)Mathf.Min(255f, drawn[i].r + world[i].r * (1f - cover)), (byte)Mathf.Min(255f, drawn[i].g + world[i].g * (1f - cover)),
                    (byte)Mathf.Min(255f, drawn[i].b + world[i].b * (1f - cover)), 255);
            }
            frame.SetPixels32(world);
            Object.Destroy(over);
            string file = (++shot).ToString("D3") + "-" + name;
            File.WriteAllBytes(Path.Combine(folder, file + ".jpg"), frame.EncodeToJPG(88));
            Object.Destroy(frame);

            foreach (Camera camera in retargeted)
            {
                if (camera != null && camera.targetTexture == picture)
                    camera.targetTexture = null;
            }
            foreach (Canvas canvas in overlays)
            {
                if (canvas == null)
                    continue;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
            ui.targetTexture = null;
            Object.Destroy(ui.gameObject);
            RenderTexture.ReleaseTemporary(picture);
            RenderTexture.ReleaseTemporary(uiPicture);
            notes.AppendLine("shot " + file + " (state " + State() + ", scene " + ActiveScene() + ", time scale " + Time.timeScale + ")");
            notes.Append(shown);
        }

        static Texture2D Read(RenderTexture texture)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = texture;
            Texture2D frame = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            frame.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            frame.Apply();
            RenderTexture.active = before;
            return frame;
        }

        static int Players()
        {
            return PlayerInstantiate.Instance == null ? 0 : PlayerInstantiate.Instance.PlayerCount;
        }

        static void PressOnAll(IEnumerable<Gamepad> pads, GamepadButton button)
        {
            foreach (Gamepad pad in pads)
                Press(pad, button);
        }
    }
}
