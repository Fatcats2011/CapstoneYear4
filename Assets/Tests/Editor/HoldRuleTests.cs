using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace DoA.Tests
{
    public class HoldRuleTests
    {
        [Test]
        public void Held_LongEnough_ActsOnce()
        {
            HoldRule hold = new HoldRule(1f);
            hold.Press();
            Assert.IsFalse(hold.Tick(0.5f));
            Assert.AreEqual(0.5f, hold.Progress, 1e-4f);
            Assert.IsTrue(hold.Tick(0.5f), "acts when held the whole time");
            Assert.IsFalse(hold.Holding);
            Assert.IsFalse(hold.Tick(1f), "only once a press");
            Assert.AreEqual(0f, hold.Progress);
        }

        [Test]
        public void LetGo_Early_NeverActs_AndStartsAgainFromNothing()
        {
            HoldRule hold = new HoldRule(1f);
            hold.Press();
            hold.Tick(0.9f);
            hold.Release();
            Assert.IsFalse(hold.Tick(1f));
            Assert.AreEqual(0f, hold.Progress);

            hold.Press();
            Assert.IsFalse(hold.Tick(0.5f), "a new press starts from nothing");
        }

        [Test]
        public void NotPressed_DoesNothing()
        {
            HoldRule hold = new HoldRule(HoldRule.FIND_HOLD);
            Assert.IsFalse(hold.Tick(10f));
            Assert.AreEqual(0f, hold.Progress);
        }

        [Test]
        public void Ring_FillsAtOnce_DrainsSlowly_AndHidesWhenEmpty()
        {
            GameObject button = new GameObject("Button", typeof(RectTransform), typeof(Image));
            try
            {
                ((RectTransform)button.transform).sizeDelta = new Vector2(56, 56);
                HoldRing ring = HoldRing.Attach((RectTransform)button.transform);
                Image fill = button.transform.Find("Hold Ring").GetComponent<Image>();
                Assert.IsFalse(fill.enabled, "hidden until held");

                ring.Show(0.6f, 0.016f);
                Assert.AreEqual(0.6f, fill.fillAmount, 1e-4f, "a rise shows at once");
                Assert.IsTrue(fill.enabled);
                Assert.Greater(button.transform.localScale.x, 1f, "the button swells");

                ring.Show(0f, 0.1f);
                Assert.AreEqual(0.6f - HoldRing.DRAIN * 0.1f, ring.Shown, 1e-4f, "let go, it drains");

                ring.Show(0f, 1f);
                Assert.IsFalse(fill.enabled, "drained, it hides");
                Assert.AreEqual(1f, button.transform.localScale.x, 1e-4f);
                Assert.AreSame(ring, HoldRing.Attach((RectTransform)button.transform), "one ring a button");
            }
            finally
            {
                Object.DestroyImmediate(button);
            }
        }

        [Test]
        public void Ring_AtItsBiggest_StaysInsideThePromptsGap()
        {
            // Full and swollen, the ring reaches past the button by less than the 12 units before the word beside it
            const float BUTTON = 100f, GAP = 12f;
            Assert.LessOrEqual(BUTTON * (HoldRing.RING_SIZE * (1f + HoldRing.SWELL) - 1f) * 0.5f, GAP);
        }

        [Test]
        public void EveryHold_IsAsLongAsACutsceneSkip()
        {
            Assert.AreEqual(SkipHold.HOLD, HoldRule.FIND_HOLD);
            Assert.AreEqual(SkipHold.HOLD, HoldRule.READY_HOLD);
        }

        [Test]
        public void SkipHold_Progress_RisesFromAFreshPress_AndEndsAtZeroOnceCounted()
        {
            SkipHold hold = new SkipHold();
            hold.Tick(true, 0.2f, true);
            Assert.AreEqual(0f, hold.Progress, "an A still held from before isn't a hold");
            hold.Tick(false, 0.1f, true);
            hold.Tick(true, SkipHold.HOLD * 0.5f, true);
            Assert.AreEqual(0.5f, hold.Progress, 1e-4f);
            Assert.IsTrue(hold.Tick(true, SkipHold.HOLD, true));
            Assert.AreEqual(0f, hold.Progress, "counted: the ring empties");
        }

        [Test]
        public void HoldWord_GoesBeforeTheButton_AndTheWordStaysThePromptsOwn()
        {
            GameObject row = new GameObject("Prompts", typeof(RectTransform));
            try
            {
                GameObject prompt = ButtonPrompt.Build(row.transform, "CLOCK IN", default, null, 56, 36);
                Transform label = prompt.transform.Find("Label");
                DispatchBoard.ShowHoldWord(prompt.transform, false);
                Assert.IsNull(prompt.transform.Find(DispatchBoard.HOLD_WORD), "not made until it shows");

                DispatchBoard.ShowHoldWord(prompt.transform, true);
                Transform hold = prompt.transform.Find(DispatchBoard.HOLD_WORD);
                Assert.IsNotNull(hold);
                Assert.AreEqual(0, hold.GetSiblingIndex(), "HOLD [A] CLOCK IN, as HOLD [A] TO SKIP");
                Assert.AreEqual(label.GetComponent<TMPro.TMP_Text>().fontSize, hold.GetComponent<TMPro.TMP_Text>().fontSize);

                DispatchBoard.ShowHoldWord(prompt.transform, false);
                Assert.IsFalse(hold.gameObject.activeSelf, "a tap (UNVOTE, STOP LOOKING) says no HOLD");
                DispatchBoard.ShowHoldWord(prompt.transform, true);
                Assert.AreEqual(1, prompt.GetComponentsInChildren<TMPro.TMP_Text>(true).Length - 1, "one HOLD a prompt");
            }
            finally
            {
                Object.DestroyImmediate(row);
            }
        }
    }
}
