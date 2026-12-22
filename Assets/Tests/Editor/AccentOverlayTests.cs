using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DoA.Tests
{
    /// <summary>
    /// The drawn accents on screen (AccentOverlay), in a text in the Bangers font: a letter the font lacks (Č) shows as
    /// its base with a mark placed on it, the mark follows the letter when the line re-lays out, text without such
    /// letters has no marks, and every character of every translation can be shown in each of the game's fonts
    /// </summary>
    public class AccentOverlayTests
    {
        readonly TestObjects objects = new TestObjects();
        TextMeshProUGUI text;
        ResultsStage opened; // a results stage a test opened (closed again after it)

        [SetUp]
        public void SetUp()
        {
            AccentOverlay.Listen();
            RectTransform canvas = objects.NewGameObject("Canvas").AddComponent<RectTransform>();
            canvas.gameObject.AddComponent<Canvas>(); // a UI text lays out only under a canvas
            text = objects.NewGameObject("Text").AddComponent<TextMeshProUGUI>();
            text.rectTransform.SetParent(canvas, false);
            text.rectTransform.sizeDelta = new Vector2(800, 200);
            text.font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Bangers SDF");
            text.fontSize = 60;
            text.enableWordWrapping = true;
        }

        [TearDown]
        public void TearDown()
        {
            if (opened != null)
                opened.Close();
            opened = null;
            objects.DestroyAll();
            AccentOverlay.StopListening();
        }

        static List<Image> Marks(TMP_Text text)
        {
            List<Image> shown = new List<Image>();
            foreach (Image image in text.GetComponentsInChildren<Image>(false))
                shown.Add(image);
            return shown;
        }

        // The laid-out C's left and right edges
        static Vector2 SpanOf(TMP_Text text, char letter, int which = 0)
        {
            foreach (TMP_CharacterInfo info in text.textInfo.characterInfo)
            {
                if (info.character == letter && which-- == 0)
                    return new Vector2(info.bottomLeft.x, info.bottomRight.x);
            }
            Assert.Fail("no " + letter);
            return default;
        }

        [Test]
        public void Overlay_PlacesAMarkOverTheBase()
        {
            text.text = "ČAS";
            text.ForceMeshUpdate();

            Assert.AreEqual("CAS", text.text, "the font lacks Č: its base letter");
            List<Image> marks = Marks(text);
            Assert.AreEqual(1, marks.Count);
            Vector2 c = SpanOf(text, 'C');
            float x = marks[0].rectTransform.localPosition.x;
            Assert.That(x, Is.InRange(c.x - 10f, c.y + 10f), "over the C");
            Assert.AreSame(AccentMarkSet.Game.Of(AccentMark.Caron), marks[0].sprite);
            Assert.IsEmpty(Misplaced(text, "ČAS"), "sitting on the C's top, as the font's own accents do");
        }

        [Test]
        public void Overlay_FollowsTheCharacterAfterRelayout()
        {
            text.text = "AAAA AAAA ŐAAA";
            text.ForceMeshUpdate();

            text.rectTransform.sizeDelta = new Vector2(260, 400); // wraps: the Ő moves to another line
            text.ForceMeshUpdate();

            TMP_CharacterInfo o = default;
            foreach (TMP_CharacterInfo info in text.textInfo.characterInfo)
                if (info.character == 'O')
                    o = info;
            Assert.Greater(o.lineNumber, 0, "it wrapped");
            Image mark = Marks(text)[0];
            Assert.That(mark.rectTransform.localPosition.x, Is.InRange(o.bottomLeft.x - 10f, o.bottomRight.x + 10f));
            float cap = o.ascender - o.baseLine;
            Assert.That(mark.rectTransform.localPosition.y, Is.InRange(o.ascender, o.ascender + cap), "just above the letter, on its new line");
        }

        [Test]
        public void Overlay_TextWithoutThemHasNoMarks()
        {
            text.text = "ČAS";
            text.ForceMeshUpdate();

            text.text = "PLAIN";
            text.ForceMeshUpdate();

            Assert.IsEmpty(Marks(text));
            Assert.AreEqual("PLAIN", text.text);
        }

        [Test]
        public void Overlay_SharpS_IsSS()
        {
            text.text = "STRAẞE";
            text.ForceMeshUpdate();

            Assert.AreEqual("STRASSE", text.text);
        }

        // A mark sprite's ink, bottom to top, as shares of its square (read from its picture)
        static Vector2 InkBand(Sprite sprite)
        {
            Texture2D picture = new Texture2D(2, 2);
            picture.LoadImage(System.IO.File.ReadAllBytes(UnityEditor.AssetDatabase.GetAssetPath(sprite.texture)));
            int low = picture.height, high = -1;
            for (int y = 0; y < picture.height; y++)
                for (int x = 0; x < picture.width; x++)
                    if (picture.GetPixel(x, y).a > 0.5f)
                    {
                        low = Mathf.Min(low, y);
                        high = Mathf.Max(high, y);
                    }
            Vector2 band = new Vector2(low / (float)picture.height, (high + 1) / (float)picture.height);
            Object.DestroyImmediate(picture);
            return band;
        }

        // Each shown mark against the letter it belongs on (the source's letters the font lacks, in order), by ink: the
        // mark's ink over the letter's top, its bottom a little above the letter's own top (as the font's own accents sit,
        // never floating half a letter over it)
        static List<string> Misplaced(TMP_Text text, string source)
        {
            List<int> letters = new List<int>();
            for (int i = 0; i < source.Length; i++)
                if (AccentRules.TryGet(source[i], out _) && !AccentOverlay.FontHas(text.font, source[i]))
                    letters.Add(i);
            List<Image> marks = Marks(text);
            List<string> wrong = new List<string>();
            if (marks.Count != letters.Count)
                wrong.Add(marks.Count + " marks for " + letters.Count + " letters");
            for (int k = 0; k < marks.Count && k < letters.Count; k++)
            {
                RectTransform mark = marks[k].rectTransform;
                Vector2 at = mark.localPosition;
                TMP_CharacterInfo letter = default;
                for (int i = text.textInfo.characterCount - 1; i >= 0; i--)
                    if (text.textInfo.characterInfo[i].index == letters[k])
                        letter = text.textInfo.characterInfo[i];
                // The letter's ink top: its glyph's top over the baseline (its quad has the font's padding round it)
                float top = letter.baseLine + letter.textElement.glyph.metrics.horizontalBearingY * letter.scale;
                float cap = top - letter.baseLine;
                Vector2 ink = InkBand(marks[k].sprite);
                float inkBottom = at.y + (ink.x - 0.5f) * mark.sizeDelta.y;
                bool over = at.x >= Mathf.Min(letter.bottomLeft.x, letter.topLeft.x) && at.x <= Mathf.Max(letter.bottomRight.x, letter.topRight.x);
                bool above = inkBottom >= top && inkBottom <= top + cap * 0.15f;
                if (!over || !above)
                    wrong.Add($"'{letter.character}' mark at {at} size {mark.sizeDelta.x:F1}, its ink from {inkBottom:F1}: letter x {letter.bottomLeft.x:F1}..{letter.topRight.x:F1}, ink top {top:F1} over base {letter.baseLine:F1} (quad top {letter.topLeft.y:F1}, ascender {letter.ascender:F1})");
            }
            return wrong;
        }

        // As the game's frames go: the canvases laid out and drawn (where TextMesh Pro lays its texts out), then each
        // overlay's LateUpdate (edit mode has no frames)
        static void Frames(int count)
        {
            System.Reflection.MethodInfo late = typeof(AccentOverlay).GetMethod("LateUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            for (int frame = 0; frame < count; frame++)
            {
                foreach (AccentOverlay overlay in Object.FindObjectsOfType<AccentOverlay>())
                    late.Invoke(overlay, null);
                Canvas.ForceUpdateCanvases();
            }
        }

        [Test]
        public void Overlay_OnTheResultsBanner_MarksSitOnTheirLetters_AndAsBright()
        {
            // Film 2026-12-21: the Czech banner's carons showed grey and high over ZAMESTNANEC MESICE
            ResultsStageSetup.EnsureBuilt();
            GameObject made = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ResultsStageSetup.PREFAB));
            objects.Keep(made);
            ResultsStage stage = made.GetComponent<ResultsStage>();
            stage.Open();
            opened = stage;
            string was = Loc.Language, source;
            try
            {
                Loc.SetLanguage("cs");
                source = Loc.Get("results.employee");
                stage.SetTitle(source, Loc.Get(ResultsScoreRules.HeadlineKey(GameMode.Standard)));
            }
            finally
            {
                Loc.SetLanguage(was);
            }
            TMP_Text title = stage.TitleText;
            Assert.IsTrue(title.isActiveAndEnabled, "the banner shows");
            Frames(3);

            List<Image> marks = Marks(title);
            Assert.Greater(marks.Count, 0, "the font lacks the Czech letters: drawn marks (" + title.text + ")");
            Assert.IsEmpty(Misplaced(title, source), "each mark on its letter (" + title.text + ", font size " + title.fontSize + ")");
            Color face = title.fontSharedMaterial.GetColor("_FaceColor") * title.color;
            foreach (Image mark in marks)
            {
                Color drawn = mark.color * (mark.material != null && mark.material.HasProperty("_Color") ? mark.material.GetColor("_Color") : Color.white);
                Assert.AreEqual(face.r, drawn.r, 0.01f, "as bright as the letters' face (" + face + "), not plain white (" + drawn + ")");
                Assert.GreaterOrEqual(mark.material.renderQueue, title.fontSharedMaterial.renderQueue, "drawn with the letters, after the beams");
            }
        }

        [Test]
        public void Overlay_OnACardsAward_MarksSitOnTheirLetters()
        {
            // Film 2026-12-21: VAJKEZŰ's double acute floated above and right of its U, on the card's auto-sized award
            TMP_Text[] scores = { objects.NewGameObject("Score").AddComponent<TextMeshProUGUI>() };
            scores[0].font = text.font;
            scores[0].rectTransform.SetParent(text.rectTransform.parent, false);
            ResultsAwardsView view = ResultsAwardsView.Build(text.rectTransform.parent, scores);
            view.Prepare(0, 0, 1, "A", "$1");
            view.Reveal(0, true);
            TMP_Text award = view.CardOf(0).transform.Find("Award/Name").GetComponent<TMP_Text>();
            award.transform.parent.gameObject.SetActive(true);
            award.text = "VAJKEZŰ";
            Frames(3);

            Assert.AreEqual(1, Marks(award).Count, "the font lacks Ű: a drawn mark (" + award.text + ")");
            Assert.IsEmpty(Misplaced(award, "VAJKEZŰ"), "the mark on its letter (font size " + award.fontSize + ")");
        }

        [Test]
        public void EveryTranslation_IsShowableInEachFont()
        {
            StringsCsv csv = StringsCsv.Load();
            List<TMP_FontAsset> fonts = new List<TMP_FontAsset>
            {
                Resources.Load<TMP_FontAsset>("Fonts & Materials/Bangers SDF"),
                UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Fonts/jcandlestick norm.asset"),
            };
            HashSet<string> missing = new HashSet<string>();
            foreach (TMP_FontAsset font in fonts)
            {
                Assert.IsNotNull(font);
                foreach (string key in csv.Keys)
                {
                    // Jack's Candlestick shows only the drawn words (DrawnWords), all capitals
                    if (font.name.StartsWith("jcandlestick") && !key.StartsWith("word."))
                        continue;
                    foreach (string locale in LocaleCodes.All)
                        foreach (char c in csv.Get(key, locale))
                            // Letters only: punctuation the fonts lack (…) shows in TextMesh Pro's fallback, as it always has
                            if (char.IsLetter(c) && c != 'ẞ' && !AccentRules.TryGet(c, out _) && !AccentOverlay.FontHas(font, c))
                                missing.Add(font.name + " " + c + " (" + key + " " + locale + ")");
                }
            }

            Assert.IsEmpty(missing);
        }
    }
}
