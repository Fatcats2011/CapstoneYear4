using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DoA.Tests
{
    /// <summary>
    /// Not a check: films the Dispatch board's prompt row (the host's, Find and MATCH RULES included) on each device, the
    /// ALL DRIVERS READY banner and the MATCH RULES panel, at 1920 x 1080 and 1280 x 800, to Logs/lobby-looks (PNGs, and
    /// a .txt of where each prompt sits) for a look. Run by name. The board is the builder's, run by hand (its own Update
    /// would hide it offline). They keep the test method bare around EnterPlayMode
    /// </summary>
    public class LobbyLooksCapture
    {
        static string folder;
        static readonly StringBuilder notes = new StringBuilder();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            HouseRules.Current = HouseRules.Normal;
        }

        [UnityTest, Explicit]
        public IEnumerator LobbyLooksCapture_FilmsThePromptsAndTheRules()
        {
            EditorSceneManager.playModeStartScene = null;
            LocalizationSetup.Reimport(); // the tables the game reads first, as the CSV has them now (a build does it too)
            yield return new EnterPlayMode();
            yield return Film();
        }

        // The menu scene's own board, as saved (its prompts can be an older builder's): the row as players see it
        [UnityTest, Explicit]
        public IEnumerator LobbyLooksCapture_TheSavedScenesPromptRow()
        {
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>("Assets/Scenes/Alex Player Testing.unity");
            yield return new EnterPlayMode();
            yield return FilmSaved();
        }

        // The CUSTOMIZE card on a player's real preview (the menu scene's player 1 view), and the whole preview beside it, to
        // Logs/lobby-looks: customize-card.png and customize-preview.png, the numbers in customize.txt
        [UnityTest, Explicit]
        public IEnumerator LobbyLooksCapture_TheCustomizeCardCentresTheGhost()
        {
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>("Assets/Scenes/Alex Player Testing.unity");
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "lobby-looks");
            Directory.CreateDirectory(folder);
            for (float until = Time.realtimeSinceStartup + 60f; (GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < until;)
                yield return null;
            TestPlayers.Add();
            for (float until = Time.realtimeSinceStartup + 10f; PlayerInstantiate.Instance.Roster[0] == null && Time.realtimeSinceStartup < until;)
                yield return null;
            Assert.IsNotNull(PlayerInstantiate.Instance.Roster[0], "a player joined");
            for (int i = 0; i < 30; i++)
                yield return null;

            PlayerCameraResizer view = PlayerInstantiate.Instance.Roster[0].Player.GetComponentInChildren<PlayerCameraResizer>(true);
            Camera preview = view.PlayerRenderCamera;
            Assert.IsNotNull(preview.targetTexture, "the preview picture");
            preview.enabled = true;
            preview.Render();
            Texture picture = preview.targetTexture;
            float centre = CustomizeCard.GhostCentreOf(picture);
            Rect crop = DispatchRules.CustomizeCrop(centre);
            Save(picture, "customize-preview");

            RectTransform canvasRect = new GameObject("Customize Canvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<RectTransform>();
            Canvas canvas = canvasRect.GetComponent<Canvas>();
            foreach (Canvas other in Object.FindObjectsOfType<Canvas>())
            {
                if (other.isRootCanvas)
                    other.enabled = false; // the title screen and the rest: only the card in the picture
            }
            canvas.enabled = true;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasRect.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            CustomizeCard card = CustomizeCard.Build(canvasRect);
            card.Show(picture, Object.FindObjectOfType<CustomizationSelector>(true), null);
            File.WriteAllText(Path.Combine(folder, "customize.txt"), "preview " + picture.width + "x" + picture.height + " ghost centre " + centre.ToString("F3")
                + " (old fixed 0.565) crop " + card.Picture.uvRect + " view " + view.name + "\n");
            yield return Shoot("customize-card", new Vector2Int(1920, 1080), null);
        }

        static void Save(Texture texture, string name)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture copy = RenderTexture.GetTemporary(texture.width, texture.height, 0);
            Graphics.Blit(texture, copy);
            RenderTexture.active = copy;
            Texture2D frame = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            frame.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            frame.Apply();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(copy);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
            Object.Destroy(frame);
        }

        static IEnumerator FilmSaved()
        {
            LogAssert.ignoreFailingMessages = true;
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "lobby-looks");
            Directory.CreateDirectory(folder);
            notes.Clear();
            for (float until = Time.realtimeSinceStartup + 5f; Time.realtimeSinceStartup < until;)
                yield return null;
            DispatchBoard board = Object.FindObjectOfType<DispatchBoard>(true);
            Assert.IsNotNull(board, "the menu scene's board");
            board.enabled = false;
            Call(board, "ShowFindPrompt", true, false);
            Call(board, "ShowRulesPrompt", true);
            GameObject root = (GameObject)typeof(DispatchBoard).GetField("root", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(board);
            root.SetActive(true);
            foreach (TicketView ticket in (TicketView[])typeof(DispatchBoard).GetField("tickets", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(board))
                ticket.gameObject.SetActive(false);
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            DualShock4GamepadHID dualShock = InputSystem.AddDevice<DualShock4GamepadHID>();
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            InputDevice[] devices = { pad, dualShock, keys };
            string[] deviceNames = { "xbox", "ps", "keyboard" };
            for (int d = 0; d < devices.Length; d++)
            {
                LastDevice.Use(devices[d]);
                yield return Shoot("saved-prompts-" + deviceNames[d], new Vector2Int(1920, 1080), board);
            }
            // FIND PLAYERS held part way (HoldRing), on a pad and a keyboard
            for (int d = 0; d < devices.Length; d += 2)
            {
                LastDevice.Use(devices[d]);
                Call(board, "ShowFindHold", 0.6f);
                Call(board, "ShowReadyHold", 0.35f);
                yield return Shoot("saved-hold-" + deviceNames[d], new Vector2Int(1920, 1080), board);
            }
            Call(board, "ShowFindHold", 0f);
            Call(board, "ShowReadyHold", 0f);
            File.WriteAllText(Path.Combine(folder, "saved-layout.txt"), notes.ToString());
            InputSystem.RemoveDevice(pad);
            InputSystem.RemoveDevice(dualShock);
            InputSystem.RemoveDevice(keys);
        }

        static IEnumerator Film()
        {
            LogAssert.ignoreFailingMessages = true;
            folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "lobby-looks");
            Directory.CreateDirectory(folder);
            notes.Clear();

            DispatchBoard board = DispatchLobbyBuilder.BuildBoard();
            board.enabled = false;
            Call(board, "ShowFindPrompt", true, false);
            Call(board, "ShowRulesPrompt", true);
            GameObject root = (GameObject)typeof(DispatchBoard).GetField("root", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(board);
            root.SetActive(true);
            TicketView[] tickets = (TicketView[])typeof(DispatchBoard).GetField("tickets", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(board);
            foreach (TicketView ticket in tickets)
                ticket.gameObject.SetActive(false);

            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            DualShock4GamepadHID dualShock = InputSystem.AddDevice<DualShock4GamepadHID>();
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            InputDevice[] devices = { pad, dualShock, keys };
            string[] deviceNames = { "xbox", "ps", "keyboard" };
            Vector2Int[] sizes = { new Vector2Int(1920, 1080), new Vector2Int(1280, 800) };

            foreach (Vector2Int size in sizes)
            {
                for (int d = 0; d < devices.Length; d++)
                {
                    LastDevice.Use(devices[d]);
                    yield return Shoot("prompts-" + deviceNames[d] + "-" + size.x, size, board);
                }
            }

            LastDevice.Use(pad);
            board.SetBanner(true);
            yield return Shoot("banner-1920", sizes[0], board);
            board.SetBanner(false);

            RulesPanel panel = RulesPanel.Instance;
            panel.Kept = null;
            panel.Open(HouseRules.Normal);
            foreach (Vector2Int size in sizes)
            {
                LastDevice.Use(pad);
                yield return Shoot("rules-xbox-" + size.x, size, board);
                LastDevice.Use(keys);
                panel.Move(true);
                panel.Move(true);
                yield return Shoot("rules-keyboard-row3-" + size.x, size, board);
                panel.Move(false);
                panel.Move(false);
            }
            GameMode[] playable = GameModes.Playable;
            GameModes.Playable = new[] { GameMode.Standard, GameMode.KingsCrown, GameMode.GoldRush };
            panel.Open(new HouseRules(MatchLength.Normal, true, true, true, GameMode.GoldRush));
            LastDevice.Use(dualShock);
            panel.Move(true);
            panel.Move(true);
            yield return Shoot("rules-goldrush-ps-1920", sizes[0], board);
            panel.Open(new HouseRules(MatchLength.Short, false, false), true);
            LastDevice.Use(pad);
            yield return Shoot("rules-public-1280", sizes[1], board);
            // A longer language: German's names, the hint and the buttons' words
            Loc.SetLanguage("de");
            panel.Open(new HouseRules(MatchLength.Normal, true, false, true, GameMode.Standard));
            panel.Move(false);
            yield return Shoot("rules-german-golden-off-1280", sizes[1], board);
            Loc.SetLanguage("en");
            panel.Close();
            GameModes.Playable = playable;

            File.WriteAllText(Path.Combine(folder, "layout.txt"), notes.ToString());
            InputSystem.RemoveDevice(pad);
            InputSystem.RemoveDevice(dualShock);
            InputSystem.RemoveDevice(keys);
        }

        static void Call(object on, string method, params object[] args)
        {
            on.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Invoke(on, args);
        }

        // Every overlay canvas through a camera of the test's own, size big, the board's Update's relayout run each frame
        static IEnumerator Shoot(string name, Vector2Int size, DispatchBoard board)
        {
            RenderTexture picture = RenderTexture.GetTemporary(size.x, size.y, 24);
            Camera camera = new GameObject("Lobby Capture").AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, -20000f, 0f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.16f, 0.05f, 0.33f, 1f);
            camera.targetTexture = picture;

            List<Canvas> overlays = new List<Canvas>();
            foreach (Canvas canvas in Object.FindObjectsOfType<Canvas>())
            {
                if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay || !canvas.isActiveAndEnabled)
                    continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 50f + (1000 - canvas.sortingOrder) * 0.01f;
                overlays.Add(canvas);
            }
            for (int i = 0; i < 4; i++)
            {
                if (board != null)
                    Call(board, "RelayoutPrompts");
                yield return null;
            }
            Canvas.ForceUpdateCanvases();
            if (board != null)
                Describe(name, board);
            camera.Render();

            RenderTexture before = RenderTexture.active;
            RenderTexture.active = picture;
            Texture2D frame = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
            frame.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
            frame.Apply();
            RenderTexture.active = before;
            Color32[] pixels = frame.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                pixels[i].a = 255;
            frame.SetPixels32(pixels);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
            Object.Destroy(frame);

            foreach (Canvas canvas in overlays)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
            camera.targetTexture = null;
            Object.Destroy(camera.gameObject);
            RenderTexture.ReleaseTemporary(picture);
        }

        // Where the prompt row and each prompt's button and word sit, in the board canvas's units from its centre
        static void Describe(string name, DispatchBoard board)
        {
            RectTransform canvas = (RectTransform)board.transform;
            Transform row = canvas.Find("Dispatch Root/Prompts");
            notes.AppendLine(name + ": canvas " + canvas.rect.size.ToString("F0") + (row == null ? " no row" : " row scale " + row.localScale.x.ToString("F2")));
            if (row == null)
                return;
            float left = float.MaxValue, right = float.MinValue;
            foreach (Transform prompt in row)
            {
                if (!prompt.gameObject.activeSelf)
                    continue;
                Rect box = Box(canvas, (RectTransform)prompt);
                left = Mathf.Min(left, box.xMin);
                right = Mathf.Max(right, box.xMax);
                Image button = prompt.GetComponentInChildren<Image>();
                TMP_Text word = prompt.GetComponentInChildren<TMP_Text>();
                Rect buttonBox = button != null ? Box(canvas, button.rectTransform) : default;
                Bounds ink = word != null ? word.textBounds : default;
                Vector3 inkCentre = word != null ? canvas.InverseTransformPoint(word.transform.TransformPoint(ink.center)) : Vector3.zero;
                notes.AppendLine("  " + prompt.name + " x " + box.xMin.ToString("F0") + ".." + box.xMax.ToString("F0") + " y " + box.center.y.ToString("F1")
                    + " h " + box.height.ToString("F0") + " | button x " + buttonBox.xMin.ToString("F0") + ".." + buttonBox.xMax.ToString("F0")
                    + " centre y " + buttonBox.center.y.ToString("F1") + " scale " + (button != null ? button.transform.localScale.x.ToString("F2") : "-")
                    + " | word '" + (word != null ? word.text : "") + "' ink centre y " + inkCentre.y.ToString("F1") + " ink h " + (ink.size.y * (word != null ? word.transform.lossyScale.y / canvas.lossyScale.y : 0)).ToString("F0"));
            }
            notes.AppendLine("  prompts span " + left.ToString("F0") + ".." + right.ToString("F0") + " (centre " + ((left + right) / 2f).ToString("F1") + ")");
        }

        static Rect Box(RectTransform canvas, RectTransform rect)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector3 a = canvas.InverseTransformPoint(corners[0]);
            Vector3 b = canvas.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }
    }
}
