using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace DoA.Tests
{
    /// <summary>
    /// The Options pages in the real menu scene: the shoulders turn from GENERAL (Language, Units, Split-screen, Button
    /// prompts, Player names, Pause on focus loss) to DISPLAY (Fullscreen and Resolution first), AUDIO (Music, Effects) and ACCESSIBILITY and round again, each page shows only its own
    /// rows, a row's change applies at once (VSync off un-dims Frame cap), and leaving goes back to GENERAL. Enters Play
    /// Mode (about 10 s)
    /// </summary>
    public class OptionsPagesMenuTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";

        // Leaving saves the settings file, which the editor shares with the game on this PC: it's put back afterwards
        static string SettingsFile => Path.Combine(Application.persistentDataPath, "settings.cfg");
        static string Backup => Path.GetFullPath("Temp/settings.cfg.pages-test-backup");
        const string NONE = "<none>";

        [SetUp]
        public void SetUp()
        {
            File.WriteAllText(Backup, File.Exists(SettingsFile) ? File.ReadAllText(SettingsFile) : NONE);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            Comfort.ReduceMotion = false;
            SplitScreenLayout.TwoPlayers = SplitLayout.Boxed;
            GlyphRules.Mode = PromptMode.Auto;
            PlayerNames.Floating = true;
            PauseOnFocusLoss.Enabled = false;

            if (!File.Exists(Backup))
                yield break;
            string saved = File.ReadAllText(Backup);
            if (saved != NONE)
                File.WriteAllText(SettingsFile, saved);
            else if (File.Exists(SettingsFile))
                File.Delete(SettingsFile);
            File.Delete(Backup);
        }

        [UnityTest]
        public IEnumerator Language_RightOnTheRow_SwitchesTheGame()
        {
            File.WriteAllText(SettingsFile, "language=en\n");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while ((GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;

            OptionsMenu options = OptionsMenu.Instance;
            Assert.AreEqual("en", Loc.Language);
            Assert.AreEqual(0, options.Book.Page, "Options opens on GENERAL");
            OptionRow languageRow = options.RowsOn(0)[0];
            Assert.AreEqual("LANGUAGE", languageRow.LabelText, "the top row");
            Assert.AreSame(languageRow.Setting, options.Book.Selected);

            options.ScrollMenuLeftRight(true);

            Assert.AreEqual("fr", Loc.Language);
            Assert.AreEqual("FRANÇAIS", languageRow.Value.text);
            StringAssert.Contains("language=fr", File.ReadAllText(SettingsFile), "saved at once");
            bool frenchWord = false;
            foreach (DrawnWord word in Object.FindObjectsOfType<DrawnWord>(true))
                frenchWord |= word.Text != null && word.Text.gameObject.activeInHierarchy && word.Text.text == Loc.Get("word.options");
            Assert.IsTrue(frenchWord, "the title screen's drawn OPTIONS reads in French");
            LanguageFlag flag = Object.FindObjectOfType<LanguageFlag>();
            Assert.AreSame(FlagSet.Game.Of("fr"), flag.GetComponent<UnityEngine.UI.Image>().sprite);

            options.ScrollMenuLeftRight(false);
            Assert.AreEqual("en", Loc.Language);
        }

        [UnityTest]
        public IEnumerator Pages_GeneralHoldsLanguageAndUnits_DisplayHoldsFullscreenAndResolution()
        {
            File.WriteAllText(SettingsFile, "fullscreen=0\n");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while ((GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;

            OptionsMenu options = OptionsMenu.Instance;
            CollectionAssert.AreEqual(new[] { "LANGUAGE", "UNITS", "SPLIT-SCREEN", "BUTTON PROMPTS", "PLAYER NAMES", "PAUSE ON FOCUS LOSS" },
                System.Linq.Enumerable.Select(options.RowsOn(0), row => row.LabelText));
            CollectionAssert.AreEqual(new[] { "FULLSCREEN", "RESOLUTION", "FULLSCREEN STYLE", "VSYNC", "FRAME CAP", "QUALITY" },
                System.Linq.Enumerable.Select(options.RowsOn(1), row => row.LabelText));
            CollectionAssert.AreEqual(new[] { "FULLSCREEN", "RESOLUTION", "FULLSCREEN STYLE" },
                System.Linq.Enumerable.Take(System.Linq.Enumerable.Select(options.RowsOn(1), row => row.LabelText), 3));
            Assert.AreEqual("OFF", options.RowsOn(1)[0].Value.text);

            // Local positions: the canvas is at scale 0 until it draws. Rows run down the page at one spacing
            for (int page = 0; page < 2; page++)
            {
                for (int i = 1; i < options.RowsOn(page).Count; i++)
                {
                    float gap = ((RectTransform)options.RowsOn(page)[i - 1].transform).anchoredPosition.y - ((RectTransform)options.RowsOn(page)[i].transform).anchoredPosition.y;
                    Assert.AreEqual(OptionsMenu.RowSpacing(options.RowsOn(page).Count), gap, 0.01f, "page " + page + " row " + i);
                }
            }
            Assert.AreEqual(((RectTransform)options.RowsOn(0)[0].transform).anchoredPosition, ((RectTransform)options.RowsOn(1)[0].transform).anchoredPosition, "every page starts at the same spot");
            float lastY = ((RectTransform)options.RowsOn(1)[options.RowsOn(1).Count - 1].transform).anchoredPosition.y;
            Assert.AreEqual(((RectTransform)options.RowsOn(1)[0].transform).anchoredPosition.y - (options.RowsOn(1).Count - 1) * ResolutionRow.ROW_SPACING, lastY, 0.01f, "DISPLAY's six rows keep the drawn spacing");

            // The scene's own rows stay hidden: only the built pages show
            Assert.IsTrue(options.RowsOn(0)[0].gameObject.activeInHierarchy);
            Assert.IsFalse(options.RowsOn(1)[0].gameObject.activeInHierarchy, "DISPLAY shows once turned to");
            Assert.IsFalse(options.RowsOn(0)[0].transform.parent.parent.Find("Positions").gameObject.activeSelf, "the drawn rows are hidden");

            // Up and down wrap on GENERAL: six rows
            options.ScrollMenuUpDown(false);
            Assert.AreEqual("PAUSE ON FOCUS LOSS", options.Book.Selected.Label);
            options.ScrollMenuUpDown(true);
            Assert.AreEqual("LANGUAGE", options.Book.Selected.Label);

            // Units: GENERAL's, changed at once
            options.ScrollMenuUpDown(true);
            options.ScrollMenuLeftRight(true);
            Assert.IsTrue(Units.Imperial);
            StringAssert.Contains("units=1", File.ReadAllText(SettingsFile));
            options.ScrollMenuLeftRight(false);
            Assert.IsFalse(Units.Imperial);
        }

        [UnityTest]
        public IEnumerator Options_ThePagesTurn_AndTheirRowsWork()
        {
            File.WriteAllText(SettingsFile, "vsync=1\nframecap=0\nreducemotion=0\nmaster=2\n");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            float deadline = Time.realtimeSinceStartup + 60;
            while ((GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;

            OptionsMenu options = OptionsMenu.Instance;
            Assert.IsNotNull(options.Book, "the pages were built");
            Assert.AreEqual(5, options.Book.Pages.Count);
            GameObject generalRow = options.RowsOn(0)[0].gameObject;

            // Music and Effects are on AUDIO, not GENERAL (playtest, 2026-10-24), and there's no Master row (2026-12-12):
            // a low master saved by an older build leaves the game at full volume
            Assert.AreEqual(0, options.Book.Page);
            Assert.AreEqual("AUDIO", options.Book.Pages[2].Name);
            CollectionAssert.AreEqual(new[] { "MUSIC", "EFFECTS", "IN THE BACKGROUND" },
                System.Linq.Enumerable.Select(options.RowsOn(2), row => row.LabelText));
            Assert.AreEqual(1f, AudioListener.volume, 0.0001f, "master=2 in the file is ignored");

            options.TurnPage(true);
            Assert.AreEqual("DISPLAY", options.Book.Current.Name);
            Assert.AreEqual(6, options.RowsOn(1).Count); // Fullscreen, Resolution, ... Quality
            Assert.IsTrue(options.RowsOn(1)[0].gameObject.activeInHierarchy, "DISPLAY's rows show");
            Assert.IsFalse(generalRow.activeInHierarchy, "GENERAL's rows hide");

            // VSync is on, so Frame cap is dimmed and doesn't change
            OptionRow frameCap = options.RowsOn(1)[4];
            Assert.AreEqual("FRAME CAP", frameCap.LabelText);
            for (int i = 0; i < 4; i++)
                options.ScrollMenuUpDown(true);
            options.ScrollMenuLeftRight(true);
            Assert.AreEqual("OFF", frameCap.Value.text, "dimmed while VSync is on");

            // VSync off: Frame cap works
            options.ScrollMenuUpDown(false);
            options.ScrollMenuLeftRight(false);
            Assert.AreEqual("OFF", options.RowsOn(1)[3].Value.text, "VSync off");
            options.ScrollMenuUpDown(true);
            options.ScrollMenuLeftRight(true);
            Assert.AreEqual("30", frameCap.Value.text);

            // ACCESSIBILITY, the other way round: Reduce motion applies at once
            options.TurnPage(false);
            options.TurnPage(false);
            Assert.AreEqual("CONTROLS", options.Book.Current.Name);
            options.TurnPage(false);
            Assert.AreEqual("ACCESSIBILITY", options.Book.Current.Name);
            options.ScrollMenuLeftRight(true);
            Assert.IsTrue(Comfort.ReduceMotion);
            StringAssert.Contains("reducemotion=1", File.ReadAllText(SettingsFile), "saved at once: leaving any other way, or quitting, keeps it");

            options.ExitMenu();
            Assert.AreEqual(0, options.Book.Page, "back to GENERAL");
            Assert.IsTrue(generalRow.activeInHierarchy);
            StringAssert.Contains("framecap=30", File.ReadAllText(SettingsFile));
            StringAssert.Contains("reducemotion=1", File.ReadAllText(SettingsFile));

            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator General_ButtonPromptsPlayerNamesAndPauseOnFocusLoss_ChangeAndSave()
        {
            File.WriteAllText(SettingsFile, "fullscreen=0\n");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while ((GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;

            OptionsMenu options = OptionsMenu.Instance;
            OptionRow split = options.RowsOn(0)[2];
            OptionRow prompts = options.RowsOn(0)[3];
            OptionRow names = options.RowsOn(0)[4];
            OptionRow pause = options.RowsOn(0)[5];
            Assert.AreEqual("AUTO", prompts.Value.text);
            Assert.AreEqual("ON", names.Value.text, "names float by default");
            Assert.AreEqual("OFF", pause.Value.text, "no pausing on focus loss by default");

            // Split-screen moved here from DISPLAY: same setting, saved at once
            options.ScrollMenuUpDown(true);
            options.ScrollMenuUpDown(true);
            Assert.AreSame(split.Setting, options.Book.Selected);
            options.ScrollMenuLeftRight(true);
            Assert.AreEqual(SplitLayout.Stacked, SplitScreenLayout.TwoPlayers);
            StringAssert.Contains("split=1", File.ReadAllText(SettingsFile));

            // Button prompts: AUTO, XBOX, PLAYSTATION, KEYBOARD
            options.ScrollMenuUpDown(true);
            options.ScrollMenuLeftRight(true);
            Assert.AreEqual("XBOX", prompts.Value.text);
            Assert.AreEqual(PromptMode.Xbox, GlyphRules.Mode);
            options.ScrollMenuLeftRight(true);
            options.ScrollMenuLeftRight(true);
            Assert.AreEqual("KEYBOARD", prompts.Value.text);
            Assert.AreEqual(PromptMode.Keyboard, GlyphRules.Mode);
            StringAssert.Contains("prompts=3", File.ReadAllText(SettingsFile));

            // Player names off
            options.ScrollMenuUpDown(true);
            options.ScrollMenuLeftRight(false);
            Assert.AreEqual("OFF", names.Value.text);
            Assert.IsFalse(PlayerNames.Floating);
            StringAssert.Contains("playernames=0", File.ReadAllText(SettingsFile));

            // Pause on focus loss on
            options.ScrollMenuUpDown(true);
            options.ScrollMenuLeftRight(true);
            Assert.AreEqual("ON", pause.Value.text);
            Assert.IsTrue(PauseOnFocusLoss.Enabled);
            StringAssert.Contains("pausefocus=1", File.ReadAllText(SettingsFile));

            // Back down the pick to AUTO
            options.ScrollMenuUpDown(false);
            options.ScrollMenuUpDown(false);
            options.ScrollMenuLeftRight(false);
            options.ScrollMenuLeftRight(false);
            options.ScrollMenuLeftRight(false);
            Assert.AreEqual(PromptMode.Auto, GlyphRules.Mode);
        }
    }
}
