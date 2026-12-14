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
    /// The Fullscreen and Resolution rows in the real menu scene (DISPLAY): left and right only change what they show, A
    /// applies it and asks "Keep these settings?", REVERT or running out puts the old ones back, KEEP saves, and a press
    /// right after an apply is ignored. Enters Play Mode (about 10 s)
    /// </summary>
    public class ResolutionRowMenuTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";

        // A saves the settings file, which the editor shares with the game on this PC: it's put back afterwards
        // (the backup is a file: entering Play Mode reloads the scripts, which clears fields)
        static string SettingsFile => Path.Combine(Application.persistentDataPath, "settings.cfg");
        static string Backup => Path.GetFullPath("Temp/settings.cfg.test-backup");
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

            if (!File.Exists(Backup))
                yield break;
            string saved = File.ReadAllText(Backup);
            if (saved != NONE)
                File.WriteAllText(SettingsFile, saved);
            else if (File.Exists(SettingsFile))
                File.Delete(SettingsFile);
            File.Delete(Backup);
        }

        // Entering play mode must be yielded by the test itself (EditMode), so each test does that and then waits here
        IEnumerator Open()
        {
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while ((GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Display_FullscreenAndResolution_WaitForA_ThenAskToKeep()
        {
            File.WriteAllText(SettingsFile, "fullscreen=0\n");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return Open();

            OptionsMenu options = OptionsMenu.Instance;
            options.TurnPage(true);
            Assert.AreEqual("DISPLAY", options.Book.Current.Name);
            Assert.AreSame(options.FullscreenRowSetting, options.Book.Selected, "Fullscreen is DISPLAY's top row");
            Assert.AreEqual("RESOLUTION", options.RowsOn(1)[1].LabelText, "Resolution under it");
            float gap = ((RectTransform)options.RowsOn(1)[0].transform).anchoredPosition.y - ((RectTransform)options.RowsOn(1)[1].transform).anchoredPosition.y; // local: the canvas is at scale 0 until it draws
            Assert.Greater(gap, 0f);

            // Stepping only changes what's shown
            options.ScrollMenuLeftRight(true);
            StringAssert.StartsWith("ON", options.RowsOn(1)[0].Value.text);
            StringAssert.Contains("apply", options.RowsOn(1)[0].Value.text, "A applies it");
            Assert.IsFalse(options.KeepPrompt.IsOpen);
            StringAssert.DoesNotContain("fullscreen=1", File.ReadAllText(SettingsFile));

            // A applies it and asks
            options.Confirm();
            Assert.IsTrue(options.KeepPrompt.IsOpen);
            Assert.AreEqual(DisplayKeepPrompt.REVERT, options.KeepPrompt.Choice, "starts on REVERT");
            StringAssert.Contains("Keep these settings? 10", options.KeepPrompt.TitleText);
            Assert.AreEqual("ON", options.RowsOn(1)[0].Value.text, "applied: no hint now");
            StringAssert.DoesNotContain("fullscreen=1", File.ReadAllText(SettingsFile), "not saved until KEEP");

            // The prompt takes the buttons: another row can't be reached, a page can't be turned
            options.TurnPage(true);
            Assert.AreEqual("DISPLAY", options.Book.Current.Name);
            options.Confirm(); // an A right behind the first: ignored while the screen settles
            Assert.IsTrue(options.KeepPrompt.IsOpen);

            // REVERT
            yield return new WaitForSecondsRealtime(DisplayKeepRules.SETTLE + 0.1f);
            options.Confirm();
            Assert.IsFalse(options.KeepPrompt.IsOpen);
            Assert.AreEqual("OFF", options.RowsOn(1)[0].Value.text, "back to windowed");
            StringAssert.DoesNotContain("fullscreen=1", File.ReadAllText(SettingsFile));

            // Another apply is ignored until it has settled, then KEEP saves it
            options.ScrollMenuLeftRight(true);
            Assert.IsFalse(options.ApplyDisplayChange(), "ignored: the revert was just now");
            yield return new WaitForSecondsRealtime(DisplayKeepRules.SETTLE + 0.1f);
            Assert.IsTrue(options.ApplyDisplayChange());
            options.ScrollMenuLeftRight(true); // to KEEP
            Assert.AreEqual(DisplayKeepPrompt.KEEP, options.KeepPrompt.Choice);
            yield return new WaitForSecondsRealtime(DisplayKeepRules.SETTLE + 0.1f);
            options.Confirm();
            Assert.IsFalse(options.KeepPrompt.IsOpen);
            Assert.AreEqual("ON", options.RowsOn(1)[0].Value.text);
            StringAssert.Contains("fullscreen=1", File.ReadAllText(SettingsFile), "KEEP saves it");
        }

        [UnityTest]
        public IEnumerator Display_ResolutionPick_IsDroppedOnLeavingWithoutA_AndBRevertsThePrompt()
        {
            File.WriteAllText(SettingsFile, "fullscreen=0\n");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return Open();

            OptionsMenu options = OptionsMenu.Instance;
            options.TurnPage(true);
            options.ScrollMenuUpDown(true); // Resolution
            Assert.AreSame(options.ResolutionRowSetting, options.Book.Selected);
            int applied = options.ResolutionRowSetting.Value;
            options.ScrollMenuLeftRight(false);
            options.ScrollMenuLeftRight(true);
            options.ScrollMenuLeftRight(false);
            if (options.ResolutionRowSetting.Value == applied)
                options.ScrollMenuLeftRight(true); // it was at the end: the other way
            Assert.AreNotEqual(applied, options.ResolutionRowSetting.Value, "picked another size");

            options.ExitMenu();
            Assert.AreEqual(applied, options.ResolutionRowSetting.Value, "a size picked without A isn't kept");

            // B on the prompt reverts and stays in Options
            options.TurnPage(true);
            options.ScrollMenuUpDown(true);
            options.ScrollMenuLeftRight(false);
            options.ScrollMenuLeftRight(true);
            options.ScrollMenuLeftRight(false);
            if (options.ResolutionRowSetting.Value == applied)
                options.ScrollMenuLeftRight(true);
            Assert.IsTrue(options.ApplyDisplayChange());
            options.ExitMenu();
            Assert.IsFalse(options.KeepPrompt.IsOpen);
            Assert.AreEqual(applied, options.ResolutionRowSetting.Value, "B put the old size back");
            Assert.AreEqual("DISPLAY", options.Book.Current.Name, "still in Options");
        }
    }
}
