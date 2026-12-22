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
    /// The loading screens' one text rule (LoadingTextFit): wrap to two lines, then shrink no lower than the floor, with
    /// line spacing that clears accents above capitals. The big test puts every localized line of both screens (and the
    /// modifier badges) into its real box in all 16 languages at 100% and 150% text size, in the game's own font with the
    /// drawn accents, and names every line that does not fit; a line that does not is reworded in that language, never cut
    /// </summary>
    public class LoadingTextFitTests
    {
        readonly TestObjects objects = new TestObjects();
        StringsCsv savedCsv;
        bool savedMotion, savedColourblind;
        string savedLanguage;
        System.Func<PlayerSlot, Transform, GhostPortrait> savedTake;
        System.Func<PlayerSlot, bool> savedKeyboard;
        Canvas canvas;
        PlayerInput keyboardPlayer;

        [SetUp]
        public void SetUp()
        {
            AccentOverlay.Listen();
            savedCsv = Loc.Csv;
            Loc.Csv = StringsCsv.Load();
            savedLanguage = Loc.Language;
            Loc.SetLanguage("en");
            savedMotion = Comfort.ReduceMotion;
            Comfort.ReduceMotion = false;
            savedColourblind = Colourblind.On;
            Colourblind.On = false;
            savedTake = SeatPortrait.Take;
            SeatPortrait.Take = (slot, holder) => null; // no scooter model to photograph in EditMode
            savedKeyboard = PlayerStrip.OnKeyboard;
            TextSize.Set(0);

            GameObject holder = objects.NewGameObject("Loading Screen World Canvas");
            canvas = holder.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)holder.transform).sizeDelta = new Vector2(3840f, 2160f);
        }

        [TearDown]
        public void TearDown()
        {
            TextSize.Set(0);
            SeatPortrait.Take = savedTake;
            PlayerStrip.OnKeyboard = savedKeyboard;
            Colourblind.On = savedColourblind;
            Comfort.ReduceMotion = savedMotion;
            Loc.SetLanguage(savedLanguage ?? "en");
            Loc.Csv = savedCsv;
            objects.DestroyAll();
            AccentOverlay.StopListening();
        }

        // ---- The checker and the rule ----

        TMP_Text NewText(float width, float height, string words, float size, float floor)
        {
            RectTransform parent = objects.NewGameObject("Text Canvas").AddComponent<RectTransform>();
            parent.gameObject.AddComponent<Canvas>(); // a UI text lays out only under a canvas
            TMP_Text text = GameCard.Words(parent, "Text", size, Color.white);
            text.rectTransform.sizeDelta = new Vector2(width, height);
            text.alignment = TextAlignmentOptions.TopLeft;
            LoadingTextFit.Apply(text, size, floor);
            text.text = words;
            text.ForceMeshUpdate();
            return text;
        }

        [Test]
        public void Apply_WrapsToTwoLinesBeforeItShrinks()
        {
            // Two lines of this fit the box at the full size: the size must not drop to squeeze one line
            TMP_Text text = NewText(420f, 130f, "CARRY THE MOTHER LODE HOME NOW", 40f, 22f);

            Assert.AreEqual(2, text.textInfo.lineCount);
            Assert.AreEqual(40f, text.fontSize, 0.01f, "wrapped, not shrunk");
            Assert.IsTrue(LoadingTextFit.Fits(text, 22f));
        }

        [Test]
        public void Apply_ShrinksOnlyDownToTheFloor()
        {
            TMP_Text text = NewText(200f, 60f, "A LINE FAR TOO LONG FOR A SMALL BOX TO HOLD AT ANY SIZE", 40f, 22f);

            Assert.GreaterOrEqual(text.fontSize, 22f - 0.01f);
            Assert.AreEqual(22f, text.fontSize, 0.01f, "it shrank as far as the floor and no further");
            Assert.IsFalse(LoadingTextFit.Fits(text, 22f), "and still does not fit: the line must be reworded, not cut");
        }

        [Test]
        public void Fits_IsFalse_ForALineThatNeedsThreeLines()
        {
            TMP_Text text = NewText(260f, 400f, "THIS LINE NEEDS THREE LINES OF A BOX THIS NARROW AT THIS SIZE", 40f, 40f);

            Assert.GreaterOrEqual(text.textInfo.lineCount, 3);
            Assert.IsFalse(LoadingTextFit.Fits(text, 40f));
            Assert.IsNotNull(LoadingTextFit.Problem(text, 40f));

            text.text = "SHORT";
            Assert.IsTrue(LoadingTextFit.Fits(text, 40f), "the checker passes a line that fits");
        }

        [Test]
        public void Fits_IsFalse_ForAWordBrokenAcrossLines()
        {
            TMP_Text text = NewText(120f, 200f, "ACCELERATEACCELERATEACCELERATE", 40f, 40f);

            Assert.IsFalse(LoadingTextFit.Fits(text, 40f));
        }

        [Test]
        public void Fits_IsFalse_ForALineTallerThanItsBox()
        {
            TMP_Text text = NewText(300f, 30f, "TWO LINES NEED MORE THAN THIS ONE LINE BOX HOLDS", 40f, 40f);

            Assert.IsFalse(LoadingTextFit.Fits(text, 40f));
        }

        [Test]
        public void AccentedCapitals_ClearTheLineAbove()
        {
            foreach (float size in new[] { 22f, 40f, 72f })
            {
                TMP_Text text = NewText(600f, 400f, "ŐŐŐ\nŐŐŐ", size, size);
                text.ForceMeshUpdate();

                List<Image> marks = text.GetComponentsInChildren<Image>(false).ToList();
                Assert.AreEqual(6, marks.Count, "a mark on each Ő (the game font has none): size " + size);
                Assert.AreEqual(2, text.textInfo.lineCount);

                float firstBaseline = text.textInfo.lineInfo[0].baseline;
                float secondLineMarkTop = float.MaxValue;
                for (int i = 3; i < 6; i++)
                    secondLineMarkTop = Mathf.Min(secondLineMarkTop, VisibleTop(marks[i]));

                // The second line's marks, as drawn (not their transparent squares), stay below the first line's baseline
                Assert.Less(secondLineMarkTop, firstBaseline,
                    "size " + size + ": the second line's marks reach " + secondLineMarkTop + ", the first line's letters stand on " + firstBaseline);
            }
        }

        // The top of what a mark image draws: its sprite's mesh is tight round the drawing inside the 128-unit square
        static float VisibleTop(Image mark)
        {
            Sprite sprite = mark.sprite;
            Assert.IsNotNull(sprite, "the mark's sprite");
            float top = 0f;
            foreach (Vector2 vertex in sprite.vertices)
                top = Mathf.Max(top, (vertex.y * sprite.pixelsPerUnit + sprite.pivot.y) / sprite.rect.height);
            RectTransform square = mark.rectTransform;
            return square.localPosition.y + (top - 0.5f) * square.sizeDelta.y;
        }

        // ---- Every line, every language, both sizes ----

        // A strip of players: two pads, a keyboard player and a CPU driver, so the strip shows every label it can
        PlayerRoster NewRoster()
        {
            PlayerRoster roster = new PlayerRoster();
            roster.JoinLocal(objects.Add<PlayerInput>());
            roster.JoinLocal(keyboardPlayer = objects.Add<PlayerInput>());
            roster.JoinLocal(objects.Add<PlayerInput>());
            roster.JoinBotAt(objects.NewGameObject("Bot"), 0, 3);
            PlayerStrip.OnKeyboard = slot => slot.Input == keyboardPlayer;
            return roster;
        }

        static HouseRules EverythingChanged(GameMode mode)
        {
            return new HouseRules(MatchLength.Short, true, false, bots: true, mode: mode, waves: 5, speedPercent: 150, lowGravity: true,
                roundMinutes: 5, highGravity: true, bounce: BounceLevel.Low, hardBots: true);
        }

        // Every modifier that can be on at once: the most badges a page can have
        static HouseRules Fullest(GameMode mode)
        {
            return new HouseRules(MatchLength.Short, false, false, bots: true, mode: mode, waves: 5, speedPercent: 150, lowGravity: true,
                roundMinutes: 5, highGravity: true, bounce: BounceLevel.Low, hardBots: true);
        }

        static HouseRules TheOtherWay(GameMode mode)
        {
            return new HouseRules(MatchLength.Long, false, true, bots: false, mode: mode, waves: 1, speedPercent: 70,
                roundMinutes: 1, bounce: BounceLevel.High);
        }

        static HouseRules GoldenRules(bool steals)
        {
            return new HouseRules(MatchLength.Short, steals, true, bots: true, speedPercent: 150, lowGravity: true, highGravity: true,
                bounce: BounceLevel.Low, hardBots: true);
        }

        // The localized lines on the page now: those set through LocalizedText and the modifier badges (raw localized words)
        static List<TMP_Text> Lines(LoadingScreenView view)
        {
            return view.Texts.Where(t => t != null && t.gameObject.activeInHierarchy && !string.IsNullOrEmpty(t.text)
                && (t.GetComponent<LocalizedText>() != null || view.BadgeTexts.Contains(t))).Distinct().ToList();
        }

        static string KeyOf(TMP_Text text)
        {
            LocalizedText localized = text.GetComponent<LocalizedText>();
            return localized != null ? localized.Key : "badge \"" + text.text + "\"";
        }

        // Lays the page out as the canvas would, twice: sizes settle after the first pass
        static void Settle(LoadingScreenView view)
        {
            RectTransform root = (RectTransform)view.transform;
            for (int pass = 0; pass < 2; pass++)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(root);
                foreach (TMP_Text text in view.Texts)
                    if (text != null)
                        text.ForceMeshUpdate();
            }
        }

        readonly HashSet<string> checkedKeys = new HashSet<string>();

        void CheckOne(TMP_Text text, string language, string size, List<string> failures)
        {
            float floor = LoadingTextFit.FloorOf(text);
            Assert.Greater(floor, 0f, KeyOf(text) + " was not set up with LoadingTextFit.Apply");
            checkedKeys.Add(KeyOf(text));
            // The 150% leg must really be drawn larger: the setting reached this text's floor (else the floor check below passes for nothing)
            float scaledFloor = TextSize.Grown(floor, TextSize.Scale);
            if (text.fontSizeMin < scaledFloor - 0.5f)
                failures.Add(language + " " + size + " " + KeyOf(text) + ": the text size setting did not reach it (smallest " + text.fontSizeMin.ToString("0.#") + ", expected " + scaledFloor.ToString("0.#") + ")");
            string problem = LoadingTextFit.Problem(text, floor);
            if (problem != null)
                failures.Add(language + " " + size + " " + KeyOf(text) + " \"" + text.text.Replace("\n", " ") + "\": " + problem);
        }

        // A box as its world edges (the page is on a world canvas)
        static Rect Edges(RectTransform box)
        {
            Vector3[] corners = new Vector3[4];
            box.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        static bool Overlap(Rect a, Rect b)
        {
            return a.xMin < b.xMax - 0.5f && b.xMin < a.xMax - 0.5f && a.yMin < b.yMax - 0.5f && b.yMin < a.yMax - 0.5f;
        }

        float lowestBadgeGap = float.MaxValue;
        int mostBadges, mostBadgeRows;

        // The page's blocks, box against box: nothing may overlap, in any language at any size
        void CheckBoxes(LoadingScreenView view, string language, string size, List<string> failures)
        {
            string where = language + " " + size + " ";
            Rect title = Edges(view.Title.rectTransform), win = Edges(view.WinLine.rectTransform);
            Rect header = Edges(view.HeaderBox), tiles = Edges(view.TilesBox);
            Rect middle = tiles;
            if (view.PictureShowing)
                middle = Rect.MinMaxRect(Mathf.Min(tiles.xMin, Edges(view.PictureBox).xMin), Mathf.Min(tiles.yMin, Edges(view.PictureBox).yMin),
                    Mathf.Max(tiles.xMax, Edges(view.PictureBox).xMax), Mathf.Max(tiles.yMax, Edges(view.PictureBox).yMax));
            Rect bar = Edges(view.BarBox), tip = Edges(view.TipBox);

            int badgeCount = 0;
            foreach (RectTransform badge in view.BadgeBoxes)
            {
                Rect box = Edges(badge);
                badgeCount++;
                lowestBadgeGap = Mathf.Min(lowestBadgeGap, box.yMin - header.yMin);
                if (box.yMin < header.yMin - 0.5f)
                    failures.Add(where + "a badge runs past the header into the tiles and picture (" + (header.yMin - box.yMin).ToString("0.#") + " px)");
                if (Overlap(box, title) || Overlap(box, win))
                    failures.Add(where + "a badge overlaps the mode's name or win line");
                if (box.xMin < header.xMin || box.xMax > header.xMax)
                    failures.Add(where + "a badge runs off the page's side");
            }

            mostBadges = Mathf.Max(mostBadges, badgeCount);
            int badgeRows = view.BadgeBoxes.Select(badge => Mathf.RoundToInt(Edges((RectTransform)badge.parent).yMax)).Distinct().Count();
            mostBadgeRows = Mathf.Max(mostBadgeRows, badgeRows);
            if (badgeRows > 2)
                failures.Add(where + "the badges take " + badgeRows + " rows (two at most)");
            if (view.Players.Showing)
                foreach (RectTransform part in view.Players.Boxes)
                {
                    Rect box = Edges(part);
                    if (box.yMin < bar.yMax - 0.5f && box.yMax > bar.yMin)
                        failures.Add(where + "the player strip's " + part.name + " touches the countdown bar");
                    if (box.yMax > middle.yMin + 0.5f)
                        failures.Add(where + "the player strip's " + part.name + " runs up into the tiles and picture");
                }
            if (bar.yMin < tip.yMax - 0.5f)
                failures.Add(where + "the countdown bar touches the tip row");
        }

        // No word under the backdrop's slime edge: every drawn line stays LoadingScreenView.SAFE in from the page's edges
        static void CheckClearOfTheEdge(LoadingScreenView view, string language, string size, List<string> failures)
        {
            RectTransform page = (RectTransform)view.transform;
            Rect safe = page.rect;
            safe = Rect.MinMaxRect(safe.xMin + LoadingScreenView.SAFE, safe.yMin + LoadingScreenView.SAFE, safe.xMax - LoadingScreenView.SAFE, safe.yMax - LoadingScreenView.SAFE);
            foreach (TMP_Text text in view.Texts)
            {
                if (text == null || !text.gameObject.activeInHierarchy || string.IsNullOrEmpty(text.text) || text.textInfo.characterCount == 0)
                    continue;
                Bounds drawn = text.textBounds;
                Vector3 low = page.InverseTransformPoint(text.transform.TransformPoint(drawn.min));
                Vector3 high = page.InverseTransformPoint(text.transform.TransformPoint(drawn.max));
                if (low.x < safe.xMin - 0.5f || low.y < safe.yMin - 0.5f || high.x > safe.xMax + 0.5f || high.y > safe.yMax + 0.5f)
                    failures.Add(language + " " + size + " \"" + text.text.Replace("\n", " ") + "\" (" + text.name + ") reaches under the slime edge: drawn from ("
                        + low.x.ToString("0") + ", " + low.y.ToString("0") + ") to (" + high.x.ToString("0") + ", " + high.y.ToString("0") + ")");
            }
        }

        void Check(LoadingScreenView view, LoadingPage page, string language, string size, List<string> failures)
        {
            Settle(view);
            CheckBoxes(view, language, size, failures);
            CheckClearOfTheEdge(view, language, size, failures);
            foreach (TMP_Text text in Lines(view))
                CheckOne(text, language, size, failures);

            // The tip line shows one tip at a time: each of the page's tips in turn, and every general tip (they top up a short list)
            foreach (LoadingLine tip in page.Tips.Concat(LoadingContent.GeneralTips.Select(key => new LoadingLine(key))))
            {
                LocalizedText.On(view.TipText, tip.Key, tip.Args);
                Settle(view);
                CheckOne(view.TipText, language, size, failures);
                CheckClearOfTheEdge(view, language, size, failures);
            }
        }

        [Test]
        public void EveryLoadingLine_InEveryLanguage_FitsItsBox_At100And150Percent()
        {
            PlayerRoster roster = NewRoster();
            LoadingScreenView view = LoadingScreenView.On(canvas);
            List<LeaderRow> rows = LoadingLeaderboardRules.Rows(
                new[] { (0, 2, 4000, "Ada"), (1, 1, 9000, "Bo"), (2, 3, 500, "Cy"), (3, 4, 20, "Di") }, GameMode.Standard);
            List<string> failures = new List<string>();
            int checkedPages = 0;
            checkedKeys.Clear();
            mostBadges = 0;
            lowestBadgeGap = float.MaxValue;

            foreach (int sizeIndex in new[] { 0, 2 })
            {
                TextSize.Set(sizeIndex);
                string size = TextSize.Label(sizeIndex);
                Assert.AreEqual(TextSize.SCALES[sizeIndex], TextSize.Scale, 0.001f, "the " + size + " leg is drawn at its scale");
                foreach (string language in LocaleCodes.All)
                {
                    Loc.SetLanguage(language);

                    foreach (GameMode mode in GameModes.Playable)
                        foreach (HouseRules rules in new[] { EverythingChanged(mode), Fullest(mode), TheOtherWay(mode) })
                        {
                            LoadingPage page = LoadingContent.PreMatch(rules);
                            view.ShowPreMatch(page, roster, false, false);
                            view.Players.PromptReady();
                            foreach (ControlsDevice device in new[] { ControlsDevice.Controller, ControlsDevice.PlayStation, ControlsDevice.Keyboard })
                            {
                                // Each picture in turn: the Xbox-style pad's, the PlayStation pad's and the keyboard's
                                view.Picture.Show(new List<(int, ControlsDevice, InputActionMap)> { (0, device, null) }, false);
                                Check(view, page, language, size, failures);
                                checkedPages++;
                            }
                        }

                    foreach (bool steals in new[] { true, false })
                    {
                        LoadingPage page = LoadingContent.Golden(GoldenRules(steals));
                        view.ShowGolden(page, rows, roster, false);
                        view.Players.PromptReady();
                        Check(view, page, language, size, failures);
                        checkedPages++;
                    }
                }
            }

            Assert.Greater(checkedPages, 100, "the test visited the pages");
            foreach (string key in StringsCsv.Load().Keys.Where(k => k.StartsWith("loading.")))
                Assert.IsTrue(checkedKeys.Contains(key), key + " was never shown on a page the test visited");
            Assert.IsTrue(checkedKeys.Any(k => k.StartsWith("badge")), "the badges were checked");
            Assert.GreaterOrEqual(mostBadges, 8, "a page with nearly every modifier on was measured, so the badge block was tested at its fullest");
            Assert.AreEqual(2, mostBadgeRows, "a page with two rows of badges was measured");
            TestContext.WriteLine("most badges " + mostBadges + ", the lowest badge clears the header's bottom by " + lowestBadgeGap.ToString("0.#"));
            List<string> distinct = failures.Distinct().ToList();
            Assert.IsEmpty(distinct, distinct.Count + " lines do not fit:\n" + string.Join("\n", distinct.Take(60)));
        }

        [Test]
        public void EveryText_OnBothScreens_IsInTheViewsTexts()
        {
            PlayerRoster roster = NewRoster();
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.ShowPreMatch(LoadingContent.PreMatch(EverythingChanged(GameMode.Standard)), roster, false, false);
            view.Players.PromptReady();

            foreach (TMP_Text text in view.Players.Texts)
                Assert.IsTrue(view.Texts.Contains(text), "the strip's " + text.name);
            foreach (TMP_Text text in view.BadgeTexts)
                Assert.IsTrue(view.Texts.Contains(text), "a badge");
            foreach (TMP_Text text in view.Picture.Texts)
                Assert.IsTrue(view.Texts.Contains(text), "the picture's label");
            Assert.IsNotNull(view.Players.CountText, "the ready count is on the strip");
        }
    }
}
