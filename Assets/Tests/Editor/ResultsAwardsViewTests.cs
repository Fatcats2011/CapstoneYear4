using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DoA.Tests
{
    /// <summary>
    /// The players' cards on the results screen (ResultsAwardsView): one per score, for the seat that score shows (the
    /// scores are in finishing order), along the bottom of the screen under its score, with the player's picture framed in their place's colour, name
    /// and score, their award and their rematch vote. The scene's own scores and title are
    /// restyled, and awards that arrive once the cards are up still show
    /// </summary>
    public class ResultsAwardsViewTests
    {
        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            AwardSync.Reset();
        }

        static AwardBoard Board()
        {
            MatchStats stats = new MatchStats();
            stats.Stole(0, GameState.Begin);
            stats.Stole(0, GameState.Begin);
            stats.Stole(0, GameState.Begin);
            stats.Delivered(0, Constants.OrderValue.Easy, GameState.Begin);
            stats.Sank(1, GameState.Begin);
            return AwardBoard.From(stats, new[] { 0, 1 });
        }

        // Scores side by side in a small box in the middle of a 1920 x 1080 canvas, as the results screen has them
        TMP_Text[] Scores(int count, out RectTransform box) { return Scores(count, 1920f, out box); }

        TMP_Text[] Scores(int count, float width, out RectTransform box)
        {
            RectTransform canvas = objects.NewGameObject("Canvas").AddComponent<RectTransform>();
            canvas.sizeDelta = new Vector2(width, 1080);
            box = new GameObject("Placement Text", typeof(RectTransform)).GetComponent<RectTransform>();
            box.SetParent(canvas, false);
            box.sizeDelta = new Vector2(100, 100);
            TMP_Text[] scores = new TMP_Text[count];
            for (int i = 0; i < count; i++)
            {
                scores[i] = new GameObject("Score " + i, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
                scores[i].transform.SetParent(box, false);
                scores[i].alignment = TextAlignmentOptions.Center;
                scores[i].rectTransform.anchoredPosition = new Vector2(-300 + 340 * i, -400);
            }
            return scores;
        }

        [Test]
        public void Show_EachCardIsItsScoresSeats()
        {
            // Player 2 won, so the first score is seat 1's
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Show(Board(), new[] { 1, 0 });

            Assert.AreEqual("KLEPTOGHOST", view.AwardName(1), "Player 1's steals: on Player 1's card");
            Assert.AreEqual("3 steals", view.AwardLine(1));
            Assert.AreEqual("FISH FOOD", view.AwardName(0));
            Assert.IsTrue(view.CardOf(0).activeSelf);
        }

        [Test]
        public void Show_AScoreWithNoSeat_HasNoCard()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Show(Board(), new[] { 0, -1 });

            Assert.IsTrue(view.CardOf(0).activeSelf);
            Assert.IsFalse(view.CardOf(1).activeSelf);
        }

        [Test]
        public void ShowPlayer_ThePlaceNameAndScore_BeforeAnyAward()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            Texture2D steam = new Texture2D(4, 4);
            Texture shown = null;
            view.ShowPlayer(0, 2, 1, "Faty2k", "$975", () => shown);
            view.ShowPlayer(1, -1, 2, "", "");

            Assert.IsTrue(view.CardOf(0).activeSelf, "a client's card is up before the host's awards reach it");
            Assert.IsNull(view.Picture(0), "Steam hasn't sent the picture yet: the frame alone");
            Assert.AreEqual(1f, view.FrameColour(0).b < 0.5f ? 1f : 0f, "first place's frame is gold");
            shown = steam;
            view.Settle();
            Assert.AreSame(steam, view.Picture(0), "the picture shows once it arrives");
            Object.DestroyImmediate(steam);
            Assert.AreEqual("Faty2k", view.PlayerName(0));
            Assert.AreEqual("$975", view.Money(0));
            Assert.IsFalse(view.AwardShown(0));
            Assert.IsFalse(view.CardOf(1).activeSelf, "nobody there");

            view.Show(Board(), new[] { 0, -1 });
            Assert.AreEqual("Faty2k", view.PlayerName(0), "the awards keep the header");
            Assert.IsTrue(view.AwardShown(0));
        }

        // Seat 0's money from the given sources
        static AwardBoard MoneyBoard(int deliveries, int steals, int golden, int mode)
        {
            AwardBoard board = Board();
            board.SetMoney(0, MoneySource.Deliveries, deliveries);
            board.SetMoney(0, MoneySource.Steals, steals);
            board.SetMoney(0, MoneySource.Golden, golden);
            board.SetMoney(0, MoneySource.Mode, mode);
            return board;
        }

        [Test]
        public void Breakdown_NoMoney_LeavesTheCardAsItWas()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Show(Board(), new[] { 0 });

            Assert.AreEqual(ResultsAwardsView.HEIGHT, view.CardHeight(0));
            Assert.AreEqual("", view.BreakdownText(0));
        }

        [Test]
        public void Breakdown_TwoSources_IsOneRow()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });

            Assert.AreEqual(ResultsAwardsView.HEIGHT + 22f, view.CardHeight(0));
            Assert.AreEqual("Deliveries $520 | Steals $21", view.BreakdownText(0));
        }

        [Test]
        public void Breakdown_InAModeNotWonOnMoney_IsHidden()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.SetMode(GameMode.KingsCrown);

            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });

            Assert.AreEqual("", view.BreakdownText(0));
            Assert.AreEqual(ResultsAwardsView.HEIGHT, view.CardHeight(0));
        }

        [Test]
        public void Breakdown_InGoldRush_StaysBecauseItIsWonOnMoney()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.SetMode(GameMode.GoldRush);

            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });

            Assert.AreEqual("Deliveries $520 | Steals $21", view.BreakdownText(0));
        }

        [Test]
        public void SetMode_ShowsTheModesNameAsTheHeadline_AndHideClearsIt()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            Assert.AreEqual("", view.Headline);

            view.SetMode(GameMode.Infection);
            Assert.AreEqual(Loc.Get("rules.mode.infection"), view.Headline);

            view.Hide();
            Assert.AreEqual("", view.Headline);
        }

        [Test]
        public void Breakdown_FourSources_AreTwoRows()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Show(MoneyBoard(520, 21, 80, 30), new[] { 0 });

            Assert.AreEqual(ResultsAwardsView.HEIGHT + 44f, view.CardHeight(0));
            Assert.AreEqual("Deliveries $520 | Steals $21\nGolden $80 | Mode $30", view.BreakdownText(0));
        }

        [Test]
        public void Breakdown_ThreeSources_ThePairIsLeftAlone()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Show(MoneyBoard(520, 0, 80, 30), new[] { 0 });

            Assert.AreEqual("Deliveries $520 | Golden $80\nMode $30", view.BreakdownText(0));
        }

        [Test]
        public void Breakdown_ShownAgain_DoesNotStackGrowth_AndShrinksBack()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            RectTransform award = (RectTransform)view.CardOf(0).transform.Find("Award");
            float restingAward = award.anchoredPosition.y;

            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });
            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });

            Assert.AreEqual(ResultsAwardsView.HEIGHT + 22f, view.CardHeight(0));
            Assert.AreEqual(restingAward - 22f, award.anchoredPosition.y, 1e-3f, "the award moves down by the rows, once");

            view.Show(Board(), new[] { 0 });

            Assert.AreEqual(ResultsAwardsView.HEIGHT, view.CardHeight(0));
            Assert.AreEqual(restingAward, award.anchoredPosition.y, 1e-3f);
            Assert.AreEqual("", view.BreakdownText(0));
        }

        [Test]
        public void Breakdown_TheCardsBottomStaysOnTheScreensBottom()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Show(MoneyBoard(520, 21, 80, 30), new[] { 0 });

            view.Settle();

            RectTransform card = (RectTransform)view.CardOf(0).transform;
            Assert.AreEqual(-540f + 20f + ResultsAwardsView.PROMPT_STRIP, ResultsAwardsView.CanvasPoint(card, Vector2.zero, (RectTransform)box.parent).y, 1f);
        }

        [Test]
        public void Breakdown_OnACardWithoutItsScore_WaitsForTheScore()
        {
            // The reveal's cards: filled and held down, then up without the score (the stand-off), then the score
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 1, "P1", "$541");
            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });

            Assert.AreEqual(0, view.RowsShown(0), "held down: no rows");
            Assert.AreEqual(ResultsAwardsView.HEIGHT, view.CardHeight(0), "nor their height");
            view.Reveal(0, false);
            Assert.AreEqual(0, view.RowsShown(0), "up without its score: its amounts would add up to it");
            Assert.AreEqual(ResultsAwardsView.HEIGHT, view.CardHeight(0), "and its height would tell it apart");
            Assert.AreEqual("", view.BreakdownText(0));

            view.ShowScore(0);
            Assert.AreEqual(2, view.RowsShown(0), "the score shows: so do the rows");
            Assert.AreEqual(ResultsAwardsView.HEIGHT + 22f, view.CardHeight(0));
            Assert.AreEqual("Deliveries $520 | Steals $21", view.BreakdownText(0));
        }

        [Test]
        public void Breakdown_ACardUpWithItsScore_ShowsItAsBefore()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 3, "P1", "$541");
            view.Reveal(0, true);

            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });

            Assert.AreEqual(2, view.RowsShown(0));
            Assert.AreEqual(ResultsAwardsView.HEIGHT + 22f, view.CardHeight(0));
        }

        [Test]
        public void Breakdown_AwardsArrivingAfterTheScoreShows_FillItInAtOnce()
        {
            // A client whose host's awards come after the winner's beat
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 1, "P1", "$541");
            view.Follow(new[] { 0 });
            view.Reveal(0, false);
            view.ShowScore(0);
            Assert.AreEqual(0, view.RowsShown(0), "no awards yet");

            AwardSync.Arrive(MoneyBoard(520, 21, 0, 0));

            Assert.AreEqual(2, view.RowsShown(0));
            Assert.AreEqual(ResultsAwardsView.HEIGHT + 22f, view.CardHeight(0));
            Assert.AreEqual("Deliveries $520 | Steals $21", view.BreakdownText(0));
        }

        [Test]
        public void Breakdown_ASecondResults_WaitsForItsOwnAwards()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 1, "P1", "$541");
            view.Show(MoneyBoard(520, 21, 0, 0), new[] { 0 });
            view.ShowScore(0);

            view.Hide();
            view.Prepare(0, 0, 1, "P1", "$90");
            view.Reveal(0, true);

            Assert.AreEqual(0, view.RowsShown(0), "the last match's money is not this one's");
            Assert.AreEqual(ResultsAwardsView.HEIGHT, view.CardHeight(0));
        }

        [Test]
        public void Breakdown_AwardsArrivingLater_FillItToo()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Follow(new[] { 0 });

            AwardSync.Arrive(MoneyBoard(520, 21, 0, 0));

            Assert.AreEqual(ResultsAwardsView.HEIGHT + 22f, view.CardHeight(0));
            Assert.AreEqual("Deliveries $520 | Steals $21", view.BreakdownText(0));
        }

        [Test]
        public void Hide_HidesEveryCard()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Show(Board(), new[] { 0 });

            view.Hide();

            Assert.IsFalse(view.CardOf(0).activeSelf);
        }

        [Test]
        public void ACard_SitsUnderItsScore_AlongTheBottomOfTheScreen()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Show(Board(), new[] { 0, 1 });

            view.Settle();

            float[] xs = new float[2];
            for (int i = 0; i < 2; i++)
            {
                RectTransform card = (RectTransform)view.CardOf(i).transform;
                Vector2 at = ResultsAwardsView.CanvasPoint(card, Vector2.zero, (RectTransform)box.parent);
                xs[i] = at.x;
                if (i == 0)
                    Assert.AreEqual(scores[0].rectTransform.anchoredPosition.x, at.x, 1f, "the winner's under its own score");
                else // the others close up beside it, on their score's side (audit 2026-12-12)
                    Assert.AreEqual(ResultsAwardsView.WIDTH * (view.CardOf(0).transform.localScale.x + card.localScale.x) / 2f + ResultsAwardsView.CARD_GAP,
                        Mathf.Abs(at.x - xs[0]), 1f, "beside the winner's");
                Assert.AreEqual(-540f + 20f + ResultsAwardsView.PROMPT_STRIP, at.y, 1f, "its bottom edge just off the prompt strip along the bottom of the screen");
                Assert.AreEqual(1f, view.CardOf(i).GetComponent<CanvasGroup>().alpha, 1e-3f, "arrived");
            }
        }

        [Test]
        public void ACard_NearTheScreensSide_StaysOnIt()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            scores[0].rectTransform.anchoredPosition = new Vector2(940, -400);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Show(Board(), new[] { 0 });

            view.Settle();

            RectTransform card = (RectTransform)view.CardOf(0).transform;
            float right = ResultsAwardsView.CanvasPoint(card, Vector2.zero, (RectTransform)box.parent).x + ResultsAwardsView.WIDTH * card.localScale.x / 2f;
            Assert.LessOrEqual(right, 960f);
        }

        [Test]
        public void TheScenesScore_AndItsBox_NoLongerDraw()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            GameObject purple = new GameObject("Box", typeof(RectTransform), typeof(Image));
            purple.transform.SetParent(scores[0].transform, false);
            purple.transform.localPosition = new Vector3(-291, 0);

            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Show(Board(), new[] { 0 });
            view.Settle();

            Assert.IsFalse(scores[0].enabled);
            Assert.IsFalse(purple.activeSelf);
            RectTransform card = (RectTransform)view.CardOf(0).transform;
            float x = ResultsAwardsView.CanvasPoint(card, Vector2.zero, (RectTransform)box.parent).x;
            Assert.AreEqual(scores[0].rectTransform.anchoredPosition.x - 291f, x, 1f, "where the box was: under the ghost");
        }

        [Test]
        public void TheTitle_GoesToTheTopOfTheScreen_OnOneLine()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            TMP_Text title = new GameObject("Title", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            title.transform.SetParent(box, false);
            title.rectTransform.anchoredPosition = new Vector2(0, 200);
            title.text = "Employee of The Month";

            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Settle();

            Assert.AreSame(title, view.Title);
            Assert.IsFalse(title.enableWordWrapping);
            float y = ResultsAwardsView.CanvasPoint(title.rectTransform, Vector2.zero, (RectTransform)box.parent).y;
            Assert.Greater(y, 400f, "clear of the podium");
            Assert.Less(y, 540f);
        }

        [Test]
        public void ShowVote_TagsTheCard_AndFadesAPlayerWhoLeft()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Show(Board(), new[] { 0, 1 });

            view.ShowVote(0, VoteMark.Ready);
            view.ShowVote(1, VoteMark.Out);
            view.Settle();

            Assert.AreEqual("READY", view.VoteText(0));
            Assert.AreEqual("OUT", view.VoteText(1));
            Assert.Less(view.CardOf(1).GetComponent<CanvasGroup>().alpha, 1f);

            view.ShowVote(0, VoteMark.None);
            Assert.AreEqual("", view.VoteText(0));
        }

        [Test]
        public void Follow_AwardsArrivingLater_StillShow()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Follow(new[] { 0 });
            Assert.IsFalse(view.CardOf(0).activeSelf, "no awards yet");
            AwardSync.Arrive(Board());

            Assert.IsTrue(view.CardOf(0).activeSelf);
            Assert.AreEqual("KLEPTOGHOST", view.AwardName(0));
        }

        [Test]
        public void Follow_AwardsAlreadyIn_ShowAtOnce()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            AwardSync.Decide(Board());

            view.Follow(new[] { 0 });

            Assert.IsTrue(view.CardOf(0).activeSelf);
        }

        [Test]
        public void Hide_StopsFollowing()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Follow(new[] { 0 });

            view.Hide();
            AwardSync.Arrive(Board());

            Assert.IsFalse(view.CardOf(0).activeSelf, "the results are done with");
        }

        static int Shown(string money) { return int.Parse(money.TrimStart('$')); }

        [Test]
        public void Prepare_ShowsNoCard()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Prepare(0, 2, 1, "Faty2k", "$975");

            Assert.IsFalse(view.CardOf(0).activeSelf, "filled, but nothing shows until it is revealed");
            Assert.AreEqual("Faty2k", view.PlayerName(0));
            view.Reveal(0, true);
            Assert.IsTrue(view.CardOf(0).activeSelf);
            Assert.AreEqual("$975", view.Money(0));
        }

        [Test]
        public void Spread_CardsUnderStepsTooClose_MoveApartJustEnough()
        {
            float half = ResultsAwardsView.WIDTH / 2f, gap = ResultsAwardsView.CARD_GAP;
            float[] xs = { 0f, -400f, 500f, 650f }; // the third and fourth steps 150 apart, closer than a card
            float[] halves = { half, half, half, half };
            ResultsAwardsView.Spread(xs, halves, i => true, -960f, 960f);

            Assert.AreEqual(0f, xs[0], 0.01f, "first place, clear of the rest, stays on its step");
            Assert.AreEqual(-400f, xs[1], 0.01f, "second place too");
            Assert.AreEqual(2f * half + gap, xs[3] - xs[2], 0.05f, "third and fourth sit a gap apart, no closer");
            Assert.AreEqual(575f, (xs[2] + xs[3]) / 2f, 0.05f, "each giving way half");
            Assert.GreaterOrEqual(xs[2] - half - (xs[0] + half), gap - 0.05f, "and clear of first place's card");
        }

        [Test]
        public void Show_APreparedCard_WaitsForItsReveal()
        {
            // The awards can be in before the reveal has brought every card up (the host picks them as Results begins):
            // they must not bring a card up early, or its score with it
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.AwardsHeld = true;
            view.Prepare(0, 0, 1, "Faty2k", "$975");
            view.Prepare(1, 1, 2, "Ghost", "$40");
            view.Reveal(1, true);

            view.Show(Board(), new[] { 0, 1 });

            Assert.IsFalse(view.CardOf(0).activeSelf, "the winner's card waits for its beat");
            Assert.IsTrue(view.CardOf(1).activeSelf, "a revealed card stays up");
            view.Reveal(0, true);
            Assert.IsTrue(view.CardOf(0).activeSelf);
            Assert.AreEqual("$975", view.Money(0));
            view.AwardsHeld = false;
            view.Settle();
            Assert.IsTrue(view.AwardShown(0), "its award fills in once released");
        }

        [Test]
        public void Prepare_ASeatOfNobody_HasNoCard()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.Prepare(1, -1, 2, "", "");
            view.Reveal(1, true);

            Assert.IsFalse(view.CardOf(1).activeSelf);
        }

        [Test]
        public void Reveal_WithoutScore_HidesTheMoney()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 2, 1, "Faty2k", "$975");

            view.Reveal(0, false);

            Assert.IsTrue(view.CardOf(0).activeSelf);
            Assert.AreEqual("Faty2k", view.PlayerName(0));
            Assert.AreEqual("", view.Money(0), "the money slot is empty");
        }

        [Test]
        public void ShowScore_ShowsIt()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 2, 1, "Faty2k", "$975");
            view.Reveal(0, false);

            view.ShowScore(0);

            Assert.AreEqual("$975", view.Money(0));
        }

        [Test]
        public void CountUp_StallsBelowBoth_ThenFinishCountShowsTheRealText()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 1, "A", "$975");
            view.Prepare(1, 1, 2, "B", "$950");
            view.Reveal(0, false);
            view.Reveal(1, false);

            view.CountUp(new[] { 0, 1 }, 2f, 0.9f);
            view.Tick(1f);
            int halfA = Shown(view.Money(0)), halfB = Shown(view.Money(1));
            Assert.Greater(halfA, 0, "counting");
            Assert.Greater(halfB, 0);
            Assert.LessOrEqual(halfB, halfA, "the lower score never reads above the higher one");

            view.Tick(10f);
            Assert.Less(Shown(view.Money(0)), 950, "stalled short of both scores");
            Assert.Less(Shown(view.Money(1)), 950);
            Assert.AreEqual(Shown(view.Money(0)), Shown(view.Money(1)), "neck and neck");

            view.FinishCount();
            Assert.AreEqual("$975", view.Money(0));
            Assert.AreEqual("$950", view.Money(1));
            view.Tick(5f);
            Assert.AreEqual("$975", view.Money(0), "the count is over");
        }

        [Test]
        public void CountUp_NeckAndNeck_TheLeaderNeverReadsAhead()
        {
            // Film 2026-12-21: $176 against $170 a second in gave the winner away before the Winner beat
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 1, "A", "$520");
            view.Prepare(1, 1, 2, "B", "$500");
            view.Reveal(0, false);
            view.Reveal(1, false);

            view.CountUp(new[] { 0, 1 }, 5.5f, 0.9f);
            for (int frame = 0; frame < 60; frame++)
            {
                view.Tick(0.1f);
                Assert.AreEqual(view.Money(1), view.Money(0), "the same number on both at " + ((frame + 1) * 0.1f).ToString("F1") + " s");
            }
        }

        [Test]
        public void Reveal_WithoutItsScore_TheWinnersCardLooksLikeTheRest_UntilItsScoreShows()
        {
            // Film 2026-12-21: in the stand-off the winner's card had a gold frame and a darker panel, the runner-up's silver
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 1, "A", "$520");
            view.Prepare(1, 1, 2, "B", "$500");
            view.Reveal(0, false);
            view.Reveal(1, false);
            view.Settle();

            Assert.AreEqual(view.FrameColour(1), view.FrameColour(0), "the same frame");
            Assert.AreEqual(view.PanelColour(1), view.PanelColour(0), "the same panel");
            Assert.AreEqual(view.CardOf(1).transform.localScale, view.CardOf(0).transform.localScale, "the same size");
            Assert.IsFalse(view.Crowned(0), "no gold edge");

            view.ShowScore(0);
            view.ShowScore(1);
            Assert.Less(view.FrameColour(0).b, 0.5f, "then first place's frame is gold");
            Assert.AreNotEqual(view.FrameColour(1), view.FrameColour(0), "and second's silver");
            Assert.AreNotEqual(view.PanelColour(1), view.PanelColour(0), "the winner's panel");
            Assert.IsTrue(view.Crowned(0));
        }

        [Test]
        public void CountUp_EveryCardCounted_ShowsTheOneNumber_ThenItsOwn()
        {
            // A three-way stand-off: every finalist's card counts, not just the first two
            TMP_Text[] scores = Scores(4, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            string[] money = { "$520", "$510", "$500", "$60" };
            for (int i = 0; i < 4; i++)
            {
                view.Prepare(i, i, i == 0 ? 1 : i == 3 ? 4 : 2, "P" + i, money[i]);
                view.Reveal(i, i == 3);
            }

            view.CountUp(new[] { 0, 1, 2 }, 5.5f, 0.9f);
            for (int frame = 0; frame < 60; frame++)
            {
                view.Tick(0.1f);
                string at = " at " + ((frame + 1) * 0.1f).ToString("F1") + " s";
                Assert.AreNotEqual("", view.Money(2), "the third finalist counts too" + at);
                Assert.AreEqual(view.Money(0), view.Money(1), at);
                Assert.AreEqual(view.Money(0), view.Money(2), at);
                Assert.LessOrEqual(Shown(view.Money(2)), 450, "stalls at 0.9 of the lowest" + at);
            }
            Assert.AreEqual("$60", view.Money(3), "a card not counted keeps its score");

            view.FinishCount();
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(money[i], view.Money(i));
            Assert.IsFalse(view.Counting);
        }

        [Test]
        public void AwardsHeld_KeepsAwardBlocksHidden_UntilReleased()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.AwardsHeld = true;

            view.Show(Board(), new[] { 0, 1 });

            Assert.IsTrue(view.AwardsHeld);
            Assert.IsTrue(view.CardOf(0).activeSelf, "the cards themselves show");
            Assert.IsFalse(view.AwardShown(0));
            Assert.IsFalse(view.AwardShown(1));

            view.AwardsHeld = false;
            view.Settle();

            Assert.IsTrue(view.AwardShown(0));
            Assert.IsTrue(view.AwardShown(1));
            Assert.AreEqual("KLEPTOGHOST", view.AwardName(0));

            TMP_Text[] later = Scores(1, out RectTransform laterBox);
            ResultsAwardsView after = ResultsAwardsView.Build(laterBox, later);
            after.AwardsHeld = true;
            after.AwardsHeld = false;
            after.Show(Board(), new[] { 0 });
            Assert.IsTrue(after.AwardShown(0), "an award that arrives after the release shows at once");
        }

        [Test]
        public void AwardsHeld_ReleasedCardsFillInOneAfterAnother()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.AwardsHeld = true;
            view.Show(Board(), new[] { 0, 1 });

            view.AwardsHeld = false;
            view.Tick(0f);
            Assert.AreNotEqual(view.AwardShown(0), view.AwardShown(1), "one first, the other a beat later");
            view.Tick(1f);
            Assert.IsTrue(view.AwardShown(0));
            Assert.IsTrue(view.AwardShown(1));
        }

        [TestCase(1920f)]
        [TestCase(2520f)]
        [TestCase(1440f)]
        public void PlaceUnder_PutsEachCardAtItsX_AndKeepsThemOnScreen(float width)
        {
            TMP_Text[] scores = Scores(4, width, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            float[] at = { 0.5f, 0.3f, 0.7f, -0.05f }; // the last is off the screen's side
            for (int i = 0; i < 4; i++)
            {
                view.Prepare(i, i, i + 1, "P" + i, "$" + i);
                view.Reveal(i, true);
            }

            view.PlaceUnder(step => at[step]);
            view.Settle();

            float[] lefts = new float[4], rights = new float[4];
            for (int i = 0; i < 4; i++)
            {
                RectTransform card = (RectTransform)view.CardOf(i).transform;
                float x = ResultsAwardsView.CanvasPoint(card, Vector2.zero, (RectTransform)box.parent).x;
                float half = ResultsAwardsView.WIDTH * card.localScale.x / 2f;
                lefts[i] = x - half;
                rights[i] = x + half;
                Assert.GreaterOrEqual(x - half, -width / 2f, "card " + i + " inside the left side");
                Assert.LessOrEqual(x + half, width / 2f, "card " + i + " inside the right side");
                if (i < 3 && width >= 1920f) // narrower, the steps stand closer than a card's width: they give way (Spread)
                    Assert.AreEqual((at[i] - 0.5f) * width, x, 1f, "card " + i + " at its step");
            }
            for (int a = 0; a < 4; a++)
                for (int b = 0; b < 4; b++)
                    if (a != b && lefts[a] <= lefts[b])
                        Assert.LessOrEqual(rights[a], lefts[b] + 0.5f, "cards " + a + " and " + b + " side by side, not over each other");
        }

        [Test]
        public void PlaceUnder_ANull_KeepsThatCardOnItsScoreMarker()
        {
            TMP_Text[] scores = Scores(2, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            view.Prepare(0, 0, 1, "A", "$2");
            view.Prepare(1, 1, 2, "B", "$1");
            view.Reveal(0, true);
            view.Reveal(1, true);

            view.PlaceUnder(step => step == 0 ? 0.25f : (float?)null);
            view.Settle();

            float x1 = ResultsAwardsView.CanvasPoint((RectTransform)view.CardOf(1).transform, Vector2.zero, (RectTransform)box.parent).x;
            float x0 = ResultsAwardsView.CanvasPoint((RectTransform)view.CardOf(0).transform, Vector2.zero, (RectTransform)box.parent).x;
            Assert.AreEqual(-480f, x0, 1f);
            Assert.AreEqual(scores[1].rectTransform.anchoredPosition.x, x1, 1f);
        }

        [Test]
        public void TooClose_FitsEveryLanguage()
        {
            TMP_Text[] scores = Scores(2, 1440f, out RectTransform box); // 4:3, the narrowest screen
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            RectTransform whole = (RectTransform)box.parent;
            whole.gameObject.AddComponent<Canvas>(); // a UI text lays out only under a canvas
            // A play test run before this leaves the accent overlay listening: it would swap pl's and cs's letters for
            // their bases, so the text no longer reads as the string (AccentOverlayTests covers the overlay)
            AccentOverlay.StopListening();
            List<string> misfits = new List<string>();
            try
            {
                foreach (string language in LocaleCodes.All)
                {
                    Loc.SetLanguage(language);
                    view.TooClose(true);
                    view.Settle();
                    TMP_Text text = view.TooCloseText;
                    text.ForceMeshUpdate();
                    Vector2 low = ResultsAwardsView.CanvasPoint(text.rectTransform, text.rectTransform.rect.min, whole);
                    Vector2 high = ResultsAwardsView.CanvasPoint(text.rectTransform, text.rectTransform.rect.max, whole);
                    if (text.text != Loc.Get("results.tooclose") || text.text.Length == 0)
                        misfits.Add(language + " has no text");
                    if (text.textInfo.lineCount != 1)
                        misfits.Add(language + " '" + text.text + "' is on " + text.textInfo.lineCount + " lines");
                    if (text.textBounds.size.x > text.rectTransform.rect.width + 0.01f)
                        misfits.Add(language + " '" + text.text + "' spills its box");
                    if (low.x < -720f || high.x > 720f || high.y > 540f)
                        misfits.Add(language + " box leaves the canvas");
                }
            }
            finally
            {
                Loc.SetLanguage("en");
            }

            Assert.IsEmpty(misfits);
        }

        [Test]
        public void TooClose_Off_Hides()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            Assert.IsFalse(view.TooCloseText.gameObject.activeSelf);

            view.TooClose(true);
            Assert.IsTrue(view.TooCloseText.gameObject.activeSelf);
            Assert.AreEqual("TOO CLOSE TO CALL", view.TooCloseText.text);

            view.TooClose(false);
            Assert.IsFalse(view.TooCloseText.gameObject.activeSelf);
        }

        [Test]
        public void TooClose_Pulses_ButIsSteadyUnderReduceMotion()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);
            bool before = Comfort.ReduceMotion;
            try
            {
                Comfort.ReduceMotion = false;
                view.TooClose(true);
                float low = 2f, high = -1f;
                for (int i = 0; i < 20; i++)
                {
                    view.Tick(0.1f);
                    low = Mathf.Min(low, view.TooCloseText.color.a);
                    high = Mathf.Max(high, view.TooCloseText.color.a);
                }
                Assert.Greater(high - low, 0.1f, "it pulses");

                Comfort.ReduceMotion = true;
                view.TooClose(true);
                for (int i = 0; i < 20; i++)
                {
                    view.Tick(0.1f);
                    Assert.AreEqual(1f, view.TooCloseText.color.a, 1e-3f, "steady");
                }
            }
            finally
            {
                Comfort.ReduceMotion = before;
            }
        }

        [Test]
        public void HideScreenTitle_DrawsNeitherTheTitleNorTheHeadline()
        {
            TMP_Text[] scores = Scores(1, out RectTransform box);
            TMP_Text title = new GameObject("Title", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            title.transform.SetParent(box, false);
            title.text = "Employee of The Month";
            ResultsAwardsView view = ResultsAwardsView.Build(box, scores);

            view.HideScreenTitle();
            view.SetMode(GameMode.Infection);
            view.Settle();

            Assert.IsFalse(title.enabled);
            Assert.AreEqual("", view.Headline, "the banner has the mode's name");
        }
    }
}
