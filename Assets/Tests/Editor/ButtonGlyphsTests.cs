using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace DoA.Tests
{
    /// <summary>
    /// The drawn button prompts follow the device without an editor step: the game gives each a ButtonGlyph as it loads
    /// (playtest, 2026-10-24: keyboard players saw Xbox buttons)
    /// </summary>
    public class ButtonGlyphsTests
    {
        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void TheArtSet_MapsA_B_X_Y_LB_RB()
        {
            ButtonArtSet art = ButtonArtSet.Results();
            Assert.AreEqual(6, art.glyphs.Length);
            string[] keys = { "Key_Space", "Key_Backspace", "Key_Q", "Key_Tab", "Key_F", "Key_R" };
            for (int i = 0; i < keys.Length; i++)
            {
                Assert.IsNotNull(art.glyphs[i].xbox, "Xbox " + i);
                Assert.IsNotNull(art.glyphs[i].playStation, "PlayStation " + i);
                Assert.AreEqual(keys[i], art.glyphs[i].keyboard.name);
            }
            Assert.AreEqual("MenUI_Buttons_7", art.glyphs[0].xbox.name, "A");
        }

        [Test]
        public void AttachUnder_GivesEachDrawnPromptAGlyph_Once()
        {
            ButtonArtSet art = ButtonArtSet.Results();
            GameObject root = objects.NewGameObject("Menu");
            Image a = new GameObject("A", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            a.transform.SetParent(root.transform);
            a.sprite = art.glyphs[0].xbox;
            a.gameObject.SetActive(false); // hidden prompts too
            Image other = new GameObject("Picture", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            other.transform.SetParent(root.transform);

            Assert.AreEqual(1, ButtonGlyphs.AttachUnder(root));
            Assert.AreEqual(0, ButtonGlyphs.AttachUnder(root), "once");

            ButtonGlyph glyph = a.GetComponent<ButtonGlyph>();
            Assert.AreSame(art.glyphs[0].keyboard, glyph.keyboard);
            Assert.AreSame(art.glyphs[0].playStation, glyph.playStation);
            Assert.IsNull(other.GetComponent<ButtonGlyph>());
        }

        // The sheet's LB / RB are unlabelled bumper swooshes: an Xbox pad shows drawn LB / RB pills instead (playtest,
        // 2026-12-01); every other button keeps the sheet's art
        [Test]
        public void XboxShoulders_ShowDrawnPills_TheRestTheSheet()
        {
            ButtonArtSet art = ButtonArtSet.Results();
            Assert.AreEqual("Xbox_LB", art.glyphs[4].XboxArt.name, "LB");
            Assert.AreEqual("Xbox_RB", art.glyphs[5].XboxArt.name, "RB");
            for (int i = 0; i < 4; i++)
                Assert.AreSame(art.glyphs[i].xbox, art.glyphs[i].XboxArt, "button " + i);
            Assert.AreEqual("MenUI_Buttons_5", ButtonPrompt.Art(ButtonPrompt.LEFT_SHOULDER).xbox.name, "still found by the sheet's name");
        }

        [Test]
        public void ShoulderPrompts_OnAnXboxPad_ShowTheDrawnPill()
        {
            ButtonArtSet art = ButtonArtSet.Results();
            GameObject root = objects.NewGameObject("Menu");
            Image lb = new GameObject("LB", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            lb.transform.SetParent(root.transform);
            lb.sprite = art.glyphs[4].xbox;

            Assert.AreEqual(1, ButtonGlyphs.AttachUnder(root));
            lb.GetComponent<ButtonGlyph>().Show(null); // no device: Xbox
            Assert.AreEqual("Xbox_LB", lb.sprite.name, "a scene's prompt");

            Image built = ButtonPrompt.Button(root.transform, ButtonPrompt.Art(ButtonPrompt.LEFT_SHOULDER), 64f);
            built.GetComponent<ButtonGlyph>().Show(null);
            Assert.AreEqual("Xbox_LB", built.sprite.name, "a built prompt");
        }
    }
}
