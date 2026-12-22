using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DoA.Tests
{
    /// <summary>
    /// The rematch vote on the results screen sits along the bottom of the whole screen
    /// </summary>
    public class ResultsVoteViewTests
    {
        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void TheView_CoversTheWholeCanvas_NotItsSmallParent()
        {
            // The results' elements sit in a 100 x 100 box mid-screen: the view stretched over it put "the bottom of the
            // screen" under the title, and the prompts over EMPLOYEE OF THE MONTH (playtest, 2026-10-24)
            RectTransform canvas = objects.NewGameObject("Canvas").AddComponent<RectTransform>();
            canvas.gameObject.AddComponent<Canvas>();
            canvas.sizeDelta = new Vector2(1920, 1080);
            RectTransform elements = new GameObject("CanvasElements", typeof(RectTransform)).GetComponent<RectTransform>();
            elements.SetParent(canvas, false);
            elements.sizeDelta = new Vector2(100, 100);

            ResultsVoteView view = ResultsVoteView.Build(elements, new TMP_Text[0]);

            RectTransform rect = (RectTransform)view.transform;
            Assert.AreEqual(canvas.rect.size, rect.rect.size);
            Assert.Greater(rect.rect.height, 100f);
            Assert.AreEqual(Vector2.zero, (Vector2)rect.localPosition);
        }

        // The results' canvas of a screen width, its small box in the middle, four scores with their cards up
        ResultsAwardsView Cards(float width, out RectTransform canvas, out RectTransform elements, out TMP_Text[] scores)
        {
            canvas = objects.NewGameObject("Canvas").AddComponent<RectTransform>();
            canvas.gameObject.AddComponent<Canvas>();
            canvas.sizeDelta = new Vector2(width, 1080);
            elements = new GameObject("CanvasElements", typeof(RectTransform)).GetComponent<RectTransform>();
            elements.SetParent(canvas, false);
            elements.sizeDelta = new Vector2(100, 100);
            scores = new TMP_Text[4];
            for (int i = 0; i < 4; i++)
            {
                scores[i] = new GameObject("Score " + i, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
                scores[i].transform.SetParent(elements, false);
                scores[i].rectTransform.anchoredPosition = new Vector2(-500 + 340 * i, -400);
            }
            ResultsAwardsView cards = ResultsAwardsView.Build(elements, scores);
            for (int i = 0; i < 4; i++)
            {
                cards.Prepare(i, i, i + 1, "P" + i, "$" + i);
                cards.Reveal(i, true);
            }
            cards.Settle();
            return cards;
        }

        static Rect InCanvas(RectTransform rect, RectTransform canvas)
        {
            Vector2 low = ResultsAwardsView.CanvasPoint(rect, rect.rect.min, canvas);
            Vector2 high = ResultsAwardsView.CanvasPoint(rect, rect.rect.max, canvas);
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        [TestCase(1920f, true)]
        [TestCase(1920f, false)]
        [TestCase(1440f, true)]
        [TestCase(1440f, false)]
        public void Strip_SitsUnderTheCards_AndCoversNoCard(float width, bool vote)
        {
            ResultsAwardsView cards = Cards(width, out RectTransform canvas, out RectTransform elements, out TMP_Text[] scores);

            ResultsVoteView view = vote ? ResultsVoteView.Build(elements, scores, cards) : ResultsVoteView.BuildReturn(elements, scores);
            RectTransform strip = (RectTransform)view.transform.Find("Strip");
            LayoutRebuilder.ForceRebuildLayoutImmediate(strip);

            Rect line = InCanvas(strip, canvas);
            Assert.AreEqual(ResultsAwardsView.PROMPT_STRIP, line.height, 0.5f, "one line, 44 high at 1080p");
            Assert.AreEqual(-540f, line.yMin, 0.5f, "along the bottom edge");
            Assert.AreEqual(0f, line.center.x, 1f, "centred");
            Assert.GreaterOrEqual(line.xMin, -width / 2f);
            Assert.LessOrEqual(line.xMax, width / 2f);
            for (int i = 0; i < 4; i++)
            {
                RectTransform card = (RectTransform)cards.CardOf(i).transform;
                Rect cardRect = InCanvas(card, canvas);
                Assert.IsFalse(line.Overlaps(cardRect), "the strip covers card " + i);
                Assert.LessOrEqual(line.yMax, cardRect.yMin + 0.01f, "card " + i + " rests above the strip");
            }
        }

        [Test]
        public void Strip_PromptsSitSideBySide_AndTheWaitCountIsAtTheRightEnd()
        {
            ResultsAwardsView cards = Cards(1920f, out RectTransform canvas, out RectTransform elements, out TMP_Text[] scores);
            ResultsVoteView view = ResultsVoteView.Build(elements, scores, cards);
            RectTransform strip = (RectTransform)view.transform.Find("Strip");
            RectTransform rematch = (RectTransform)strip.Find("results.rematch");
            RectTransform back = (RectTransform)strip.Find("results.backtolobby");
            RectTransform count = (RectTransform)strip.Find("Countdown");
            LayoutRebuilder.ForceRebuildLayoutImmediate(strip);

            Rect a = InCanvas(rematch, canvas), b = InCanvas(back, canvas), c = InCanvas(count, canvas);
            Assert.LessOrEqual(a.xMax, b.xMin + 0.01f, "A REMATCH, then B BACK TO LOBBY");
            Assert.LessOrEqual(b.xMax, c.xMin + 0.01f, "the count at the right end");
            Assert.AreEqual(a.center.y, b.center.y, 0.5f, "one line");
            Assert.AreEqual(a.center.y, c.center.y, 0.5f);
        }
    }
}
