using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>Which controls picture the loading screen draws</summary>
    public class ControlsPictureRulesTests
    {
        const string PAD = "Gamepad";
        const string KEYS = KeyboardControls.SCHEME;
        const ControlsDevice XBOX = ControlsDevice.Controller, PS = ControlsDevice.PlayStation, KEYBOARD = ControlsDevice.Keyboard;

        [Test]
        public void DeviceOf_APadShowingPlayStationArt_IsThePlayStationPad()
        {
            Assert.AreEqual(PS, ControlsPictureRules.DeviceOf(PAD, GlyphStyle.PlayStation));
        }

        [TestCase(GlyphStyle.Xbox), TestCase(GlyphStyle.Nintendo)]
        public void DeviceOf_AnyOtherPad_IsTheXboxStylePad(GlyphStyle style)
        {
            Assert.AreEqual(XBOX, ControlsPictureRules.DeviceOf(PAD, style));
            Assert.AreEqual(XBOX, ControlsPictureRules.DeviceOf(null, style));
        }

        [TestCase(GlyphStyle.Keyboard), TestCase(GlyphStyle.PlayStation), TestCase(GlyphStyle.Xbox)]
        public void DeviceOf_TheKeyboardScheme_IsTheKeyboard(GlyphStyle style)
        {
            Assert.AreEqual(KEYBOARD, ControlsPictureRules.DeviceOf(KEYS, style));
        }

        [Test]
        public void Devices_AllXboxStylePads_IsThatPadOnly()
        {
            CollectionAssert.AreEqual(new[] { XBOX }, ControlsPictureRules.Devices(new[] { XBOX, XBOX }));
        }

        [Test]
        public void Devices_AllKeyboard_IsTheKeyboardOnly()
        {
            CollectionAssert.AreEqual(new[] { KEYBOARD }, ControlsPictureRules.Devices(new[] { KEYBOARD }));
        }

        [Test]
        public void Devices_EveryFamily_IsPadThenPlayStationThenKeyboard_WhateverTheSeats()
        {
            CollectionAssert.AreEqual(new[] { XBOX, PS, KEYBOARD }, ControlsPictureRules.Devices(new[] { KEYBOARD, PS, XBOX, PS }));
            CollectionAssert.AreEqual(new[] { PS, KEYBOARD }, ControlsPictureRules.Devices(new[] { KEYBOARD, PS }));
            CollectionAssert.AreEqual(new[] { XBOX, PS }, ControlsPictureRules.Devices(new[] { PS, XBOX }));
        }

        [Test]
        public void Devices_NoPlayers_IsTheXboxStylePad()
        {
            CollectionAssert.AreEqual(new[] { XBOX }, ControlsPictureRules.Devices(new ControlsDevice[0]));
            CollectionAssert.AreEqual(new[] { XBOX }, ControlsPictureRules.Devices(null));
        }

        [Test]
        public void Showing_OneDevice_NeverSwitches()
        {
            List<ControlsDevice> one = new List<ControlsDevice> { PS };
            Assert.AreEqual(PS, ControlsPictureRules.Showing(one, 0f, false));
            Assert.AreEqual(PS, ControlsPictureRules.Showing(one, 100f, true));
        }

        [Test]
        public void Showing_ThreeLocal_TakeTurnsEveryEightSeconds()
        {
            List<ControlsDevice> all = ControlsPictureRules.Devices(new[] { KEYBOARD, PS, XBOX });
            Assert.AreEqual(8f, ControlsPictureRules.SWITCH_SECONDS);
            Assert.AreEqual(XBOX, ControlsPictureRules.Showing(all, 7.9f, false));
            Assert.AreEqual(PS, ControlsPictureRules.Showing(all, 8.1f, false));
            Assert.AreEqual(KEYBOARD, ControlsPictureRules.Showing(all, 16.1f, false));
            Assert.AreEqual(XBOX, ControlsPictureRules.Showing(all, 24.1f, false));
        }

        [Test]
        public void Showing_BothOnline_SwitchesEveryFourSeconds()
        {
            List<ControlsDevice> both = ControlsPictureRules.Devices(new[] { XBOX, KEYBOARD });
            Assert.AreEqual(XBOX, ControlsPictureRules.Showing(both, 3.9f, true));
            Assert.AreEqual(KEYBOARD, ControlsPictureRules.Showing(both, 4.1f, true));
            Assert.AreEqual(XBOX, ControlsPictureRules.Showing(both, 8.1f, true));
        }

        [Test]
        public void OwnBindings_TheKeyboardPicture_IsAlwaysItsOnePlayers()
        {
            var players = new List<(int seat, ControlsDevice device)> { (0, XBOX), (1, KEYBOARD), (2, PS) };
            Assert.AreEqual(1, ControlsPictureRules.OwnBindingsSeat(KEYBOARD, players));
        }

        [Test]
        public void OwnBindings_OnePadPlayerOfAFamily_IsTheirs()
        {
            var players = new List<(int seat, ControlsDevice device)> { (0, KEYBOARD), (2, PS), (3, XBOX), (1, XBOX) };
            Assert.AreEqual(2, ControlsPictureRules.OwnBindingsSeat(PS, players));
            Assert.AreEqual(-1, ControlsPictureRules.OwnBindingsSeat(XBOX, players));
        }

        [Test]
        public void OwnBindings_TwoPlayersOfAFamily_IsTheDefault()
        {
            var players = new List<(int seat, ControlsDevice device)> { (0, PS), (1, PS) };
            Assert.AreEqual(-1, ControlsPictureRules.OwnBindingsSeat(PS, players));
        }
    }
}
