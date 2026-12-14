using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.UI;

namespace DoA.Tests
{
    /// <summary>
    /// GENERAL's BUTTON PROMPTS, PLAYER NAMES and PAUSE ON FOCUS LOSS rows: their defaults, what they save, the art a pick
    /// forces, the reel and Steam picture following PLAYER NAMES, and when losing focus pauses (pure rules)
    /// </summary>
    public class GeneralOptionsTests
    {
        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            GlyphRules.Mode = PromptMode.Auto;
            PlayerNames.Floating = true;
            PauseOnFocusLoss.Enabled = false;
        }

        static GameSettings Defaults => new GameSettings(5, 6, 1);

        [Test]
        public void Defaults_PromptsAuto_NamesOn_PauseOff()
        {
            GameSettings settings = Defaults;
            Assert.AreEqual((int)PromptMode.Auto, settings.promptMode);
            Assert.AreEqual(1, settings.playerNames);
            Assert.AreEqual(0, settings.pauseOnFocusLoss);
            Assert.AreEqual(PromptMode.Auto, GlyphRules.Mode);
            Assert.IsTrue(PlayerNames.Floating);
            Assert.IsFalse(PauseOnFocusLoss.Enabled);
        }

        [Test]
        public void SaveAndLoad_RoundTripsTheThreeKeys()
        {
            GameSettings saved = Defaults;
            saved.promptMode = (int)PromptMode.PlayStation;
            saved.playerNames = 0;
            saved.pauseOnFocusLoss = 1;

            string text = saved.ToText();
            StringAssert.Contains("prompts=2", text);
            StringAssert.Contains("playernames=0", text);
            StringAssert.Contains("pausefocus=1", text);

            GameSettings loaded = GameSettings.Parse(text, Defaults);
            Assert.AreEqual((int)PromptMode.PlayStation, loaded.promptMode);
            Assert.AreEqual(0, loaded.playerNames);
            Assert.AreEqual(1, loaded.pauseOnFocusLoss);
        }

        [Test]
        public void Load_MissingOrWildValues_KeepDefaultsOrClamp()
        {
            GameSettings none = GameSettings.Parse("bgm=3\n", Defaults);
            Assert.AreEqual((int)PromptMode.Auto, none.promptMode);
            Assert.AreEqual(1, none.playerNames);
            Assert.AreEqual(0, none.pauseOnFocusLoss);

            GameSettings wild = GameSettings.Parse("prompts=9\nplayernames=-3\npausefocus=7\n", Defaults);
            Assert.AreEqual((int)PromptMode.Keyboard, wild.promptMode);
            Assert.AreEqual(0, wild.playerNames);
            Assert.AreEqual(1, wild.pauseOnFocusLoss);
        }

        [Test]
        public void Copy_KeepsTheKeys_WhenTheMenuSaves()
        {
            GameSettings settings = Defaults;
            settings.promptMode = (int)PromptMode.Keyboard;
            settings.playerNames = 0;
            settings.pauseOnFocusLoss = 1;
            GameSettings copy = settings.WithMenuPositions(1, 2, 0, 1);
            Assert.AreEqual((int)PromptMode.Keyboard, copy.promptMode);
            Assert.AreEqual(0, copy.playerNames);
            Assert.AreEqual(1, copy.pauseOnFocusLoss);
        }

        [Test]
        public void StyleFor_Auto_IsTheDevicesOwn()
        {
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            DualShock4GamepadHID ps = InputSystem.AddDevice<DualShock4GamepadHID>();
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            try
            {
                Assert.AreEqual(GlyphStyle.Xbox, GlyphRules.StyleFor(pad, PromptMode.Auto));
                Assert.AreEqual(GlyphStyle.PlayStation, GlyphRules.StyleFor(ps, PromptMode.Auto));
                Assert.AreEqual(GlyphStyle.Keyboard, GlyphRules.StyleFor(keys, PromptMode.Auto));
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                InputSystem.RemoveDevice(ps);
                InputSystem.RemoveDevice(keys);
            }
        }

        [Test]
        public void StyleFor_XboxAndPlayStation_ForceEveryPadsArt_KeyboardKeepsKeys()
        {
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            DualShock4GamepadHID ps = InputSystem.AddDevice<DualShock4GamepadHID>();
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            try
            {
                Assert.AreEqual(GlyphStyle.Xbox, GlyphRules.StyleFor(ps, PromptMode.Xbox));
                Assert.AreEqual(GlyphStyle.Xbox, GlyphRules.StyleFor(pad, PromptMode.Xbox));
                Assert.AreEqual(GlyphStyle.PlayStation, GlyphRules.StyleFor(pad, PromptMode.PlayStation));
                Assert.AreEqual(GlyphStyle.PlayStation, GlyphRules.StyleFor(null, PromptMode.PlayStation), "no device yet is a pad");
                Assert.AreEqual(GlyphStyle.Keyboard, GlyphRules.StyleFor(keys, PromptMode.Xbox));
                Assert.AreEqual(GlyphStyle.Keyboard, GlyphRules.StyleFor(keys, PromptMode.PlayStation));
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                InputSystem.RemoveDevice(ps);
                InputSystem.RemoveDevice(keys);
            }
        }

        [Test]
        public void StyleFor_Keyboard_ShowsKeysForEveryDevice()
        {
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                Assert.AreEqual(GlyphStyle.Keyboard, GlyphRules.StyleFor(pad, PromptMode.Keyboard));
                Assert.AreEqual(GlyphStyle.Keyboard, GlyphRules.StyleFor(null, PromptMode.Keyboard));
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
            }
        }

        [Test]
        public void Mode_PicksThePadArtOnAPromptOnScreen_AtOnce()
        {
            Sprite xbox = Sprite.Create(new Texture2D(2, 2), new Rect(0, 0, 2, 2), Vector2.zero);
            Sprite playStation = Sprite.Create(new Texture2D(2, 2), new Rect(0, 0, 2, 2), Vector2.zero);
            Sprite keyboard = Sprite.Create(new Texture2D(2, 2), new Rect(0, 0, 2, 2), Vector2.zero);
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                GameObject go = objects.NewGameObject("Glyph");
                go.AddComponent<Image>();
                ButtonGlyph glyph = go.AddComponent<ButtonGlyph>();
                glyph.xbox = xbox;
                glyph.playStation = playStation;
                glyph.keyboard = keyboard;
                LastDevice.Use(pad);
                // Edit mode runs no OnEnable: subscribe as an enabled prompt on screen does
                typeof(ButtonGlyph).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(glyph, null);
                glyph.Refresh();
                Assert.AreSame(xbox, go.GetComponent<Image>().sprite);

                GlyphRules.Mode = PromptMode.PlayStation;
                Assert.AreSame(playStation, go.GetComponent<Image>().sprite, "refreshed without a device change");
                GlyphRules.Mode = PromptMode.Keyboard;
                Assert.AreSame(keyboard, go.GetComponent<Image>().sprite);
                GlyphRules.Mode = PromptMode.Auto;
                Assert.AreSame(xbox, go.GetComponent<Image>().sprite);
                typeof(ButtonGlyph).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(glyph, null);
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                foreach (Sprite s in new[] { xbox, playStation, keyboard })
                {
                    Object.DestroyImmediate(s.texture);
                    Object.DestroyImmediate(s);
                }
            }
        }

        [Test]
        public void SteamPicture_HidesWhenNamesAreOff()
        {
            Assert.IsTrue(SteamIcon.ShowsFor(true, true, false, false, true));
            Assert.IsFalse(SteamIcon.ShowsFor(true, true, false, false, false));
        }

        [Test]
        public void ShouldPause_OnlyWhenOnOfflineInAMatchAndNotPausedAlready()
        {
            Assert.IsTrue(PauseOnFocusLoss.ShouldPause(true, false, GameState.MainLoop, true, false));
            Assert.IsTrue(PauseOnFocusLoss.ShouldPause(true, false, GameState.Begin, true, false));
            Assert.IsTrue(PauseOnFocusLoss.ShouldPause(true, false, GameState.FinalPackage, true, false));

            Assert.IsFalse(PauseOnFocusLoss.ShouldPause(false, false, GameState.MainLoop, true, false), "off");
            Assert.IsFalse(PauseOnFocusLoss.ShouldPause(true, true, GameState.MainLoop, true, false), "online");
            Assert.IsFalse(PauseOnFocusLoss.ShouldPause(true, false, GameState.MainLoop, true, true), "already paused");
            Assert.IsFalse(PauseOnFocusLoss.ShouldPause(true, false, GameState.MainLoop, false, false), "pause menu not up for input (countdown, reel)");
            foreach (GameState state in new[] { GameState.Menu, GameState.Options, GameState.PlayerSelect, GameState.Loading,
                GameState.StartingCutscene, GameState.GoldenCutscene, GameState.Results, GameState.Paused })
                Assert.IsFalse(PauseOnFocusLoss.ShouldPause(true, false, state, true, false), state.ToString());
        }
    }
}
