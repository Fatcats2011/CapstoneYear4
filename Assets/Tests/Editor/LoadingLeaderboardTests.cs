using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DoA.Tests
{
    /// <summary>
    /// The golden round's loading page: its leaderboard rules (placement order, the scoreboard's own figure, names cut to
    /// fit) and what the view draws for it (three tiles and every player, or the leaderboard alone, never overlapping text)
    /// </summary>
    public class LoadingLeaderboardTests
    {
        readonly TestObjects objects = new TestObjects();
        StringsCsv savedCsv;
        System.Func<PlayerSlot, Transform, GhostPortrait> savedTake;
        Canvas canvas;

        [SetUp]
        public void SetUp()
        {
            savedCsv = Loc.Csv;
            Loc.Csv = StringsCsv.Load();
            Loc.SetLanguage("en");
            savedTake = SeatPortrait.Take;
            SeatPortrait.Take = (slot, holder) => null; // no scooter model to photograph in EditMode

            GameObject holder = objects.NewGameObject("Loading Screen World Canvas");
            canvas = holder.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)holder.transform).sizeDelta = new Vector2(3840f, 2160f);
        }

        [TearDown]
        public void TearDown()
        {
            SeatPortrait.Take = savedTake;
            Loc.SetLanguage("en");
            Loc.Csv = savedCsv;
            objects.DestroyAll();
        }

        static (int seat, int place, int score, string name) P(int seat, int place, int score, string name) => (seat, place, score, name);

        PlayerRoster Roster(int people)
        {
            PlayerRoster roster = new PlayerRoster();
            for (int i = 0; i < people; i++)
                roster.JoinLocal(objects.Add<PlayerInput>());
            return roster;
        }

        // ---- The rules ----

        [Test]
        public void Rows_AreInPlacementOrder_WithTies_KeepingSeatOrder()
        {
            List<LeaderRow> rows = LoadingLeaderboardRules.Rows(new[]
            {
                P(0, 3, 10, "A"), P(1, 1, 90, "B"), P(2, 2, 40, "C"), P(3, 2, 40, "D"),
            }, GameMode.Standard);

            CollectionAssert.AreEqual(new[] { 1, 2, 3, 0 }, rows.Select(r => r.Seat).ToList());
            CollectionAssert.AreEqual(new[] { 1, 2, 2, 3 }, rows.Select(r => r.Place).ToList());
        }

        [Test]
        public void Rows_TheFigure_IsTheScoreboardsOwnText()
        {
            foreach (GameMode mode in new[] { GameMode.Standard, GameMode.GoldRush, GameMode.KingsCrown })
            {
                List<LeaderRow> rows = LoadingLeaderboardRules.Rows(new[] { P(0, 1, 360, "A") }, mode);
                Assert.AreEqual(Scoreboard.ScoreText(mode, 360), rows[0].Figure, mode.ToString());
            }
            Assert.AreEqual("$360", LoadingLeaderboardRules.Rows(new[] { P(0, 1, 360, "A") }, GameMode.Standard)[0].Figure);
        }

        [Test]
        public void Rows_Infection_ShowsItsPoints_AndHotPotatoNoFigure()
        {
            Assert.AreEqual("", Scoreboard.ScoreText(GameMode.Infection, 42), "the board's own row has no number there");
            Assert.AreEqual("42", LoadingLeaderboardRules.Rows(new[] { P(0, 1, 42, "A") }, GameMode.Infection)[0].Figure, "won on points");
            Assert.AreEqual("", LoadingLeaderboardRules.Rows(new[] { P(0, 1, 42, "A") }, GameMode.HotPotato)[0].Figure, "won by being last in");
        }

        [Test]
        public void HotPotatoRows_HaveNoFigure_AndTheNameTakesItsRoom()
        {
            LoadingScreenView plain = ShowGolden(HouseRules.Normal, LoadingLeaderboardRules.Rows(new[] { P(0, 1, 42, "Ada") }, GameMode.Standard), Roster(1));
            float withFigure = plain.Leaderboard.NameOf(0).rectTransform.sizeDelta.x;
            Assert.IsTrue(plain.Leaderboard.FigureOf(0).gameObject.activeSelf);

            LoadingScreenView view = ShowGolden(new HouseRules(MatchLength.Normal, true, true, mode: GameMode.HotPotato), LoadingLeaderboardRules.Rows(new[] { P(0, 1, 42, "Ada") }, GameMode.HotPotato), Roster(1));

            Assert.AreEqual("", view.Leaderboard.FigureOf(0).text);
            Assert.IsFalse(view.Leaderboard.FigureOf(0).gameObject.activeSelf, "no empty figure box");
            Assert.Greater(view.Leaderboard.NameOf(0).rectTransform.sizeDelta.x, withFigure, "the name has the figure's room");
        }

        [Test]
        public void Players_AreTheSeatsWithAStanding_AndNothingIsThrownWhenThereAreNone()
        {
            var players = LoadingLeaderboardRules.Players(new[] { 0, 1, 2 },
                seat => seat == 1 ? null : ((int, int)?)(seat + 1, seat * 10), seat => "N" + seat);
            CollectionAssert.AreEqual(new[] { 0, 2 }, players.Select(p => p.seat).ToList());
            Assert.AreEqual((3, 20), (players[1].place, players[1].score));
            Assert.AreEqual("N2", players[1].name);

            Assert.IsEmpty(LoadingLeaderboardRules.Players(null, seat => null, seat => ""), "no roster");
            Assert.IsEmpty(LoadingLeaderboardRules.Players(new[] { 0 }, null, seat => ""), "no score manager");
            Assert.AreEqual(0, LoadingLeaderboardRules.Rows(players.Take(0).ToList(), GameMode.Standard).Count);
        }

        [Test]
        public void ShowGolden_WithNoRows_IsStillAValidPage()
        {
            LoadingScreenView view = null;
            Assert.DoesNotThrow(() => view = ShowGolden(HouseRules.Normal, new List<LeaderRow>(), Roster(2)));
            Assert.AreEqual(0, view.Leaderboard.Rows);
            Assert.AreEqual(3, Shown(view.TileTexts).Count);
        }

        [Test]
        public void Rows_NeverCarryACompanyName_AGap_OrAMaximum()
        {
            LeaderRow row = LoadingLeaderboardRules.Rows(new[] { P(2, 1, 50, "Ada") }, GameMode.Standard)[0];

            Assert.AreEqual("Ada", row.Name, "the player's own name");
            // The row holds nothing else: no company, no gap to first, no top value
            string[] fields = typeof(LeaderRow).GetFields().Select(f => f.Name).OrderBy(n => n).ToArray();
            CollectionAssert.AreEqual(new[] { "Figure", "Name", "Place", "Seat" }, fields);
            Assert.AreEqual("$50", row.Figure, "only the seat's own score");
        }

        [Test]
        public void Fit_AShortName_IsUnchanged()
        {
            Assert.AreEqual("Ada", LoadingLeaderboardRules.Fit("Ada", s => s.Length, 10f));
        }

        [Test]
        public void Fit_ATooLongName_EndsInAnEllipsis_AndFitsTheRoom()
        {
            string fitted = LoadingLeaderboardRules.Fit("XxDeliveryGhostKing2011xX", s => s.Length, 10f);

            Assert.IsTrue(fitted.EndsWith("\u2026"));
            Assert.LessOrEqual(fitted.Length, 10);
            Assert.IsTrue(fitted.StartsWith("XxDeliver"), "as much of the name as fits");
        }

        [Test]
        public void Fit_AnAllSymbolName_StillFits()
        {
            string fitted = LoadingLeaderboardRules.Fit("\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591\u2591", s => s.Length * 2f, 10f);

            Assert.LessOrEqual(fitted.Length * 2f, 10f);
            Assert.IsTrue(fitted.EndsWith("\u2026"));
        }

        [Test]
        public void Fit_NeverSeparatesALetterFromItsAccent()
        {
            string fitted = LoadingLeaderboardRules.Fit("abe\u0301e\u0301e\u0301", s => s.Length, 5f);

            Assert.AreEqual("abe\u0301\u2026", fitted);
        }

        [Test]
        public void Fit_NeverSplitsAnEmojiJoinedWithAZeroWidthJoiner_OrAFlag()
        {
            string family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
            Assert.AreEqual("ab\u2026", LoadingLeaderboardRules.Fit("ab" + family + "cd", s => s.Length, 6f));

            string flags = "\U0001F1EB\U0001F1F7\U0001F1E9\U0001F1EA";
            Assert.AreEqual("ab\u2026", LoadingLeaderboardRules.Fit("ab" + flags, s => s.Length, 6f));
            Assert.AreEqual("ab\U0001F1EB\U0001F1F7\u2026", LoadingLeaderboardRules.Fit("ab" + flags + "cd", s => s.Length, 7f));
        }

        [Test]
        public void Fit_NeverCutsASurrogatePairInHalf()
        {
            string fitted = LoadingLeaderboardRules.Fit("ab\U0001F47B\U0001F47Bcd", s => s.Length, 4f);

            Assert.AreEqual("ab\u2026", fitted, "the pair is dropped whole");
        }

        // ---- What the view draws ----

        LoadingScreenView ShowGolden(HouseRules rules, List<LeaderRow> rows, PlayerRoster roster, bool online = false)
        {
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.ShowGolden(LoadingContent.Golden(rules), rows, roster, online);
            return view;
        }

        static List<string> Shown(IEnumerable<TMP_Text> texts)
        {
            return texts.Where(t => t.gameObject.activeInHierarchy).Select(t => t.text).ToList();
        }

        static List<LeaderRow> ThreeRows()
        {
            return LoadingLeaderboardRules.Rows(new[] { P(0, 2, 40, "Ada"), P(1, 1, 90, "Bo"), P(2, 3, 5, "Cy") }, GameMode.Standard);
        }

        [Test]
        public void ShowGolden_GoldenOn_ShowsThreeTilesAndEveryPlayer()
        {
            PlayerRoster roster = Roster(3);
            LoadingScreenView view = ShowGolden(HouseRules.Normal, ThreeRows(), roster);

            List<string> texts = Shown(view.Texts);
            Assert.AreEqual(3, Shown(view.TileTexts).Count);
            Assert.Contains(Loc.Get("loading.golden.tile.1"), texts);
            Assert.Contains(Loc.Get("rules.golden"), texts);
            Assert.IsFalse(view.PictureShowing, "the leaderboard takes the controls picture's place");

            LoadingLeaderboard board = view.Leaderboard;
            Assert.AreEqual(3, board.Rows);
            CollectionAssert.AreEqual(new[] { 1, 0, 2 }, board.Seats, "placement order");
            Assert.AreEqual("Bo", board.NameOf(0).text);
            Assert.AreEqual("$90", board.FigureOf(0).text);
            Assert.AreEqual("1", board.PlaceOf(0).text);
            Assert.AreEqual(PlayerNames.Fallback(1), board.SeatLabelOf(0).text, "the seat label");
            Assert.AreEqual(SeatPortrait.ColourOf(roster[1]), board.PortraitOf(0).Colour, "the player's colour");
            Assert.AreEqual(3, view.Players.Cards, "the ready prompt's cards");
        }

        [Test]
        public void ShowGolden_LeaderboardOnly_ShowsNoTilesAndNoReadyPrompt()
        {
            HouseRules noGolden = new HouseRules(MatchLength.Normal, true, false);
            Assert.IsTrue(LoadingContent.Golden(noGolden).LeaderboardOnly, "the test's rules have no golden round");
            LoadingScreenView view = ShowGolden(noGolden, ThreeRows(), Roster(3));

            Assert.IsEmpty(Shown(view.TileTexts));
            Assert.AreEqual(3, view.Leaderboard.Rows);
            Assert.IsNull(view.LiveStrip, "no strip: the ready prompt has nowhere to show");
            Assert.AreEqual(0, view.Players.Cards);
        }

        [Test]
        public void ShowGolden_OnlineShowsTheCountdownBar_LocalDoesNot()
        {
            Assert.IsFalse(ShowGolden(HouseRules.Normal, ThreeRows(), Roster(3), false).BarShowing);
            Assert.IsTrue(ShowGolden(HouseRules.Normal, ThreeRows(), Roster(3), true).BarShowing);
        }

        [Test]
        public void ShowGolden_ReplacesAPreMatchPageStillUp_AndAPreMatchPageReplacesIt()
        {
            PlayerRoster roster = Roster(2);
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.ShowPreMatch(LoadingContent.PreMatch(HouseRules.Normal), roster, false, false);
            Assert.IsTrue(view.PictureShowing);

            view.ShowGolden(LoadingContent.Golden(HouseRules.Normal), ThreeRows(), roster, false);
            Assert.IsFalse(view.PictureShowing, "the pre-match page is gone");
            Assert.Contains(Loc.Get("rules.golden"), Shown(view.Texts));
            Assert.IsFalse(Shown(view.Texts).Contains(Loc.Get("loading.win.standard")));

            view.ShowPreMatch(LoadingContent.PreMatch(HouseRules.Normal), roster, false, false);
            Assert.IsTrue(view.PictureShowing);
            Assert.AreEqual(0, view.Leaderboard.Rows, "the leaderboard is gone");
        }

        [Test]
        public void TheGoldenPage_FreesItsPortraits_OnClear()
        {
            SeatPortrait.Take = (slot, holder) => new GhostPortrait();
            int before = SeatPortrait.Live;
            LoadingScreenView view = ShowGolden(HouseRules.Normal, ThreeRows(), Roster(3));
            Assert.AreEqual(before + 6, SeatPortrait.Live, "a picture per leaderboard row and per strip card");

            view.Clear();

            Assert.AreEqual(before, SeatPortrait.Live);
        }

        [Test]
        public void ARowForASeatThatHasLeft_IsLeftOut_WithoutAnError()
        {
            PlayerRoster roster = Roster(2); // seat 2 is not in the roster
            LoadingScreenView view = null;
            Assert.DoesNotThrow(() => view = ShowGolden(HouseRules.Normal, ThreeRows(), roster));

            CollectionAssert.AreEqual(new[] { 1, 0 }, view.Leaderboard.Seats);
        }

        [Test]
        public void ALongName_NeverOverlapsTheFigure()
        {
            string[] names = { string.Concat(System.Linq.Enumerable.Repeat("XxDeliveryGhostKing2011xX", 8)), new string((char)0x2591, 80), "Ada" };
            List<LeaderRow> rows = LoadingLeaderboardRules.Rows(new[]
            {
                P(0, 1, 123456, names[0]), P(1, 2, 40, names[1]), P(2, 3, 5, names[2]),
            }, GameMode.Standard);
            LoadingScreenView view = ShowGolden(HouseRules.Normal, rows, Roster(3));

            LoadingLeaderboard board = view.Leaderboard;
            for (int i = 0; i < board.Rows; i++)
            {
                RectTransform name = board.NameOf(i).rectTransform;

                TMP_Text text = board.NameOf(i);
                float needed = text.GetPreferredValues(text.text, float.PositiveInfinity, float.PositiveInfinity).x;
                Assert.LessOrEqual(needed * text.fontSizeMin / text.fontSize, name.sizeDelta.x + 0.5f, "row " + i + ": the name fits its box at the smallest size");
            }
            Assert.IsTrue(board.NameOf(0).text.EndsWith("\u2026"), "a too long name ends in an ellipsis");
            Assert.AreEqual("Ada", board.NameOf(2).text, "a short one is left alone");
            Assert.IsFalse(board.NameOf(0).richText, "a name is never read as markup");
        }

        [Test]
        public void EveryTextOnTheGoldenPage_IsOnTheViewsTexts()
        {
            LoadingScreenView view = ShowGolden(HouseRules.Normal, ThreeRows(), Roster(3));

            foreach (TMP_Text text in view.Leaderboard.Texts)
                Assert.IsTrue(view.Texts.Contains(text));
        }

        [Test]
        public void ReduceMotion_TheGoldenPageOnlyFades()
        {
            bool saved = Comfort.ReduceMotion;
            Comfort.ReduceMotion = true;
            try
            {
                LoadingScreenView view = ShowGolden(HouseRules.Normal, ThreeRows(), Roster(2));
                view.Step(0.1f);
                for (int i = 0; i < 3; i++)
                    Assert.AreEqual(view.TileRest(i), view.TileAt(i), "tile " + i + " in place");
            }
            finally
            {
                Comfort.ReduceMotion = saved;
            }
        }
    }
}
