using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The "Keep these settings?" prompt after a Fullscreen or Resolution change (DisplayKeepPrompt): the countdown,
    /// KEEP and REVERT, REVERT being where it starts, an A right after it opens being ignored, and the old settings
    /// coming back when the time runs out. OptionsMenu does the applying and reverting
    /// </summary>
    public class DisplayKeepPromptTests
    {
        readonly TestObjects objects = new TestObjects();
        DisplayKeepPrompt prompt;
        int kept;
        int reverted;

        [SetUp]
        public void SetUp()
        {
            Loc.SetLanguage("en");
            RectTransform screen = objects.NewGameObject("Screen").AddComponent<RectTransform>();
            prompt = DisplayKeepPrompt.Create(screen, null);
            kept = reverted = 0;
            prompt.Kept += () => kept++;
            prompt.Reverted += () => reverted++;
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        // A press that counts: the prompt has been up past the settling time
        void Settle()
        {
            prompt.Open(DisplayKeepRules.SECONDS);
            typeof(DisplayKeepPrompt).GetField("openedAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(prompt, Time.unscaledTime - 1f);
        }

        [Test]
        public void Opens_OnRevert_CountingFromTen_AndShutBefore()
        {
            Assert.IsFalse(prompt.IsOpen);
            Assert.IsFalse(prompt.gameObject.activeSelf);

            prompt.Open();

            Assert.IsTrue(prompt.IsOpen);
            Assert.AreEqual(DisplayKeepPrompt.REVERT, prompt.Choice, "a press at a broken screen doesn't keep it");
            Assert.AreEqual("Keep these settings? 10", prompt.TitleText);
            Assert.AreEqual("> REVERT <", prompt.RevertRect.GetComponent<TMP_Text>().text);
            Assert.AreEqual("KEEP", prompt.KeepRect.GetComponent<TMP_Text>().text);
        }

        [Test]
        public void Countdown_ShowsWholeSeconds_AndRevertsAtZero()
        {
            prompt.Open();

            prompt.Tick(0.4f);
            Assert.AreEqual("Keep these settings? 10", prompt.TitleText);
            prompt.Tick(0.7f);
            Assert.AreEqual("Keep these settings? 9", prompt.TitleText);
            prompt.Tick(8.8f);
            Assert.AreEqual("Keep these settings? 1", prompt.TitleText);
            Assert.AreEqual(0, reverted);

            prompt.Tick(0.2f);

            Assert.IsFalse(prompt.IsOpen);
            Assert.AreEqual(1, reverted, "time ran out: back to the old settings");
            Assert.AreEqual(0, kept);
        }

        [Test]
        public void Move_PicksTheOtherButton_AndAKeeps()
        {
            Settle();

            prompt.Move();
            Assert.AreEqual(DisplayKeepPrompt.KEEP, prompt.Choice);
            Assert.AreEqual("> KEEP <", prompt.KeepRect.GetComponent<TMP_Text>().text);
            prompt.Confirm();

            Assert.IsFalse(prompt.IsOpen);
            Assert.AreEqual(1, kept);
            Assert.AreEqual(0, reverted);
        }

        [Test]
        public void A_OnRevert_Reverts_AndBAlwaysDoes()
        {
            Settle();
            prompt.Confirm();
            Assert.AreEqual(1, reverted);
            Assert.AreEqual(0, kept);

            prompt.Open();
            prompt.Move();
            prompt.Cancel(); // B, even right away and with KEEP picked
            Assert.AreEqual(2, reverted);
            Assert.AreEqual(0, kept);
        }

        [Test]
        public void A_RightAfterItOpens_IsIgnored()
        {
            prompt.Open();
            prompt.Move();

            prompt.Confirm();

            Assert.IsTrue(prompt.IsOpen, "an A pressed twice must not answer it");
            Assert.AreEqual(0, kept);
        }

        [Test]
        public void Rules_AChangeSettlesForHalfASecond_AndTheCountdownShowsWholeSeconds()
        {
            Assert.IsFalse(DisplayKeepRules.Settled(10.2f, 10f));
            Assert.IsTrue(DisplayKeepRules.Settled(10.5f, 10f));
            Assert.IsTrue(DisplayKeepRules.Settled(0f, float.NegativeInfinity), "the first change is never held back");
            Assert.AreEqual(10, DisplayKeepRules.SecondsShown(10f));
            Assert.AreEqual(1, DisplayKeepRules.SecondsShown(0.01f));
            Assert.AreEqual(0, DisplayKeepRules.SecondsShown(-1f));
        }

        [Test]
        public void SetValue_PutsARowOnAChoiceQuietly()
        {
            int changes = 0;
            OptionSetting row = OptionSetting.Toggle("X", "OFF", "ON", 0);
            row.Changed += value => changes++;

            Assert.IsTrue(row.SetValue(1));
            Assert.AreEqual(1, row.Value);
            Assert.IsTrue(row.SetValue(0));
            Assert.IsFalse(row.SetValue(7), "not a choice");
            Assert.AreEqual(0, row.Value);
            Assert.AreEqual(0, changes);
        }
    }
}
