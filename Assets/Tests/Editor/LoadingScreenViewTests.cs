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
    /// The pre-match loading screen drawn on the loading canvas (LoadingScreenView) and its controls picture
    /// (ControlsPicture): what it shows for a page, that it hides the old picture and leaderboard but keeps the ready
    /// press's objects, the tip and picture timing, the language, reduce motion and the online countdown bar
    /// </summary>
    public class LoadingScreenViewTests
    {
        readonly TestObjects objects = new TestObjects();
        StringsCsv savedCsv;
        bool savedMotion;
        Canvas canvas;
        GameObject oldPicture, oldLeaderboard;
        readonly List<InputActionAsset> assets = new List<InputActionAsset>();

        [SetUp]
        public void SetUp()
        {
            savedCsv = Loc.Csv;
            Loc.Csv = StringsCsv.Load();
            Loc.SetLanguage("en");
            savedMotion = Comfort.ReduceMotion;
            Comfort.ReduceMotion = false;

            GameObject holder = objects.NewGameObject("Loading Screen World Canvas");
            canvas = holder.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)holder.transform).sizeDelta = new Vector2(3840f, 2160f);
            oldPicture = new GameObject("Image", typeof(RectTransform), typeof(Image));
            oldPicture.transform.SetParent(holder.transform, false);
            oldLeaderboard = new GameObject("LeaderboardText", typeof(RectTransform));
            oldLeaderboard.transform.SetParent(holder.transform, false);
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage("en");
            Loc.Csv = savedCsv;
            Comfort.ReduceMotion = savedMotion;
            objects.DestroyAll();
            foreach (InputActionAsset asset in assets)
                Object.DestroyImmediate(asset);
            assets.Clear();
        }

        static HouseRules RulesOf(GameMode mode)
        {
            return new HouseRules(MatchLength.Normal, true, true, mode: mode);
        }

        LoadingScreenView ShowPreMatch(HouseRules rules, bool online = false, bool rematch = false)
        {
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.ShowPreMatch(LoadingContent.PreMatch(rules), new PlayerRoster(), online, rematch);
            return view;
        }

        InputActionMap PlayerMap()
        {
            InputActionAsset asset = Object.Instantiate(Resources.Load<InputActionAsset>(KeyboardControls.ASSET));
            KeyboardControls.Install(asset);
            assets.Add(asset);
            return asset.FindActionMap(BindingStore.PLAYER_MAP);
        }

        static List<string> Shown(IEnumerable<TMP_Text> texts)
        {
            return texts.Where(t => t.gameObject.activeInHierarchy).Select(t => t.text).ToList();
        }

        [Test]
        public void ShowPreMatch_KingsCrown_ShowsItsNameWinLineAndThreeTiles()
        {
            LoadingScreenView view = ShowPreMatch(RulesOf(GameMode.KingsCrown));

            List<string> texts = Shown(view.Texts);
            Assert.Contains(Loc.Get("rules.mode.kingscrown"), texts);
            Assert.Contains(Loc.Get("loading.win.kingscrown"), texts);
            for (int i = 1; i <= 3; i++)
                Assert.Contains(Loc.Get("loading.tile.kingscrown." + i), texts);
            Assert.AreEqual(3, Shown(view.TileTexts).Count);
        }

        [Test]
        public void ShowPreMatch_Normal_ShowsNoBadges_AndChangedRules_ShowOnePerModifier()
        {
            LoadingScreenView view = ShowPreMatch(HouseRules.Normal);
            Assert.IsEmpty(Shown(view.BadgeTexts));

            HouseRules changed = new HouseRules(MatchLength.Short, false, false, bots: false);
            List<string> modifiers = changed.Modifiers;
            Assert.GreaterOrEqual(modifiers.Count, 3, "the test's rules change several things");
            view = ShowPreMatch(changed);

            CollectionAssert.AreEqual(modifiers, Shown(view.BadgeTexts));
        }

        [Test]
        public void ShowPreMatch_HidesTheOldPictureLeaderboardAndReadyPrompt_AndClearBringsThemBack()
        {
            // The ready press's objects (LoadingScreenManager's) are hidden too: the player strip draws the press now
            GameObject confirm = new GameObject("Text Confirm", typeof(RectTransform));
            confirm.transform.SetParent(canvas.transform, false);
            GameObject buttons = new GameObject("Player Confirms", typeof(RectTransform));
            buttons.transform.SetParent(canvas.transform, false);
            GameObject button = new GameObject("Button Fill Player 1", typeof(RectTransform));
            button.transform.SetParent(buttons.transform, false);
            GameObject positions = new GameObject("Button Positions", typeof(RectTransform));
            positions.transform.SetParent(canvas.transform, false);
            GameObject position = new GameObject("Pos 1", typeof(RectTransform));
            position.transform.SetParent(positions.transform, false);
            LoadingScreenManager manager = canvas.gameObject.AddComponent<LoadingScreenManager>();
            manager.textConfirm = confirm;
            manager.ButtonGameobjects = new[] { button };
            manager.buttonPositions = new[] { position.transform };

            LoadingScreenView.On(canvas);

            Assert.IsFalse(oldPicture.activeSelf, "the old picture");
            Assert.IsFalse(oldLeaderboard.activeSelf, "the old leaderboard");
            Assert.IsFalse(confirm.activeSelf, "the old ready prompt");
            Assert.IsFalse(buttons.activeSelf, "the old ready buttons");
            Assert.IsFalse(positions.activeSelf, "the old ready buttons' places");

            LoadingScreenView.On(canvas).Clear();
            Assert.IsTrue(confirm.activeSelf, "the old ready prompt is back");
            Assert.IsTrue(buttons.activeSelf, "the old ready buttons are back");
        }

        [Test]
        public void TheTipLine_ChangesAfterFourSeconds()
        {
            LoadingScreenView view = ShowPreMatch(RulesOf(GameMode.Standard));
            string first = view.TipText.text;

            view.Step(3.9f);
            Assert.AreEqual(first, view.TipText.text);

            view.Step(0.2f);
            Assert.AreNotEqual(first, view.TipText.text);
        }

        [Test]
        public void ALanguageChange_RewritesThePage()
        {
            LoadingScreenView view = ShowPreMatch(RulesOf(GameMode.KingsCrown));
            TMP_Text brake = view.Picture.LabelOf(ControlsDevice.Controller, "controls.brake");
            string english = brake.text;

            Loc.SetLanguage("de");

            Assert.AreEqual(Loc.Get("rules.mode.kingscrown"), view.Title.text);
            Assert.AreEqual(Loc.Get("loading.win.kingscrown"), view.WinLine.text);
            // Mode names stay English in every language: a control's name shows the page really changed
            Assert.AreEqual(Loc.Get("controls.brake"), brake.text);
            Assert.AreNotEqual(english, brake.text, "the German word differs");
        }

        [Test]
        public void ShowPreMatch_Twice_DoesNotStackPages()
        {
            LoadingScreenView view = ShowPreMatch(RulesOf(GameMode.KingsCrown));
            int children = view.transform.GetComponentsInChildren<Transform>(true).Length;

            view = ShowPreMatch(RulesOf(GameMode.HotPotato));

            Assert.AreSame(view, LoadingScreenView.On(canvas));
            Assert.AreEqual(1, canvas.GetComponentsInChildren<LoadingScreenView>(true).Length);
            Assert.AreEqual(children, view.transform.GetComponentsInChildren<Transform>(true).Length);
            Assert.AreEqual(3, Shown(view.TileTexts).Count);
            Assert.Contains(Loc.Get("loading.tile.hotpotato.1"), Shown(view.TileTexts));
        }

        [Test]
        public void ControlsPicture_PadPlayStationAndKeyboard_TakeTurnsEveryEightSeconds()
        {
            LoadingScreenView view = LoadingScreenView.On(canvas);
            ControlsPicture picture = view.Picture;
            picture.Show(new List<(int, ControlsDevice, InputActionMap)>
            {
                (0, ControlsDevice.Keyboard, PlayerMap()),
                (1, ControlsDevice.PlayStation, PlayerMap()),
                (2, ControlsDevice.Controller, PlayerMap()),
            }, false);
            Assert.AreEqual(ControlsDevice.Controller, picture.Showing);

            picture.Step(7.9f);
            Assert.AreEqual(ControlsDevice.Controller, picture.Showing);
            picture.Step(0.2f);
            Assert.AreEqual(ControlsDevice.PlayStation, picture.Showing);
            picture.Step(8f);
            Assert.AreEqual(ControlsDevice.Keyboard, picture.Showing);
            picture.Step(8f);
            Assert.AreEqual(ControlsDevice.Controller, picture.Showing);
        }

        [Test]
        public void ControlsPicture_OnlinePlayStationPlayer_SeesOnlyThePlayStationPad()
        {
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.Picture.Show(new List<(int, ControlsDevice, InputActionMap)> { (0, ControlsDevice.PlayStation, PlayerMap()) }, true);
            CollectionAssert.AreEqual(new[] { ControlsDevice.PlayStation }, view.Picture.Devices);
            view.Picture.Step(30f);
            Assert.AreEqual(ControlsDevice.PlayStation, view.Picture.Showing);
            Assert.AreEqual(ControlsAnchors.PLAYSTATION.Split('/').Last(),
                view.Picture.GetComponentsInChildren<Image>(true).First(i => i.name == "Picture" && i.transform.parent.gameObject.activeSelf).sprite.name);
        }

        [Test]
        public void ControlsPicture_TheSchemeShow_PicksThePadByTheButtonPromptsPick()
        {
            // The pick set straight, without its ModeChanged event (other tests' prompts may still listen)
            System.Reflection.FieldInfo pick = typeof(GlyphRules).GetField("mode", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            PromptMode saved = GlyphRules.Mode;
            try
            {
                pick.SetValue(null, PromptMode.PlayStation);
                LoadingScreenView view = LoadingScreenView.On(canvas);
                view.Picture.Show(new List<(int, string, InputActionMap)> { (0, "Gamepad", PlayerMap()), (1, KeyboardControls.SCHEME, PlayerMap()) }, false);
                CollectionAssert.AreEqual(new[] { ControlsDevice.PlayStation, ControlsDevice.Keyboard }, view.Picture.Devices);

                pick.SetValue(null, PromptMode.Auto);
                view.Picture.Show(new List<(int, string, InputActionMap)> { (0, "Gamepad", PlayerMap()) }, false);
                CollectionAssert.AreEqual(new[] { ControlsDevice.Controller }, view.Picture.Devices, "no device: the Xbox-style pad");
            }
            finally
            {
                pick.SetValue(null, saved);
            }
        }

        [Test]
        public void ControlsPicture_OnePadPlayerWithDriftRebound_PointsDriftAtTheirButton([ValueSource(nameof(PADS))] ControlsDevice pad)
        {
            InputActionMap map = PlayerMap();
            Assert.IsTrue(RebindRules.Bind(map, BindingSet.Controller, "DRIFT", "<Gamepad>/buttonNorth"));
            LoadingScreenView view = LoadingScreenView.On(canvas);

            view.Picture.Show(new List<(int, ControlsDevice, InputActionMap)> { (0, pad, map) }, false);

            Assert.IsTrue(ControlsAnchors.TryPoint(pad, "<Gamepad>/buttonNorth", out Vector2 rebound));
            Assert.IsTrue(ControlsAnchors.TryPoint(pad, "<Gamepad>/buttonWest", out Vector2 usual));
            CollectionAssert.AreEqual(new[] { rebound }, view.Picture.PointsOf(pad, "controls.drift"));
            List<Vector2> ends = view.Picture.LineEnds(pad, "controls.drift");
            Assert.AreEqual(1, ends.Count);
            Assert.AreEqual(Vector2.Distance(ends[0], view.Picture.OnPicture(pad, rebound)), ButtonRadius(view.Picture, pad) + 6f, 1f,
                "the leader stops just outside the rebound button");
            GlyphStyle style = pad == ControlsDevice.PlayStation ? GlyphStyle.PlayStation : GlyphStyle.Xbox;
            Assert.AreEqual(ControlsPanel.GlyphFor("<Gamepad>/buttonNorth", style), view.Picture.ChipOf(pad, "controls.drift"), "its chip is the new button");
            CollectionAssert.IsEmpty(Faults(view.Picture, pad));

            // Two players of that pad share the picture: the game's own buttons
            view.Picture.Show(new List<(int, ControlsDevice, InputActionMap)> { (0, pad, map), (1, pad, PlayerMap()) }, false);
            CollectionAssert.AreEqual(new[] { usual }, view.Picture.PointsOf(pad, "controls.drift"));
        }

        static float ButtonRadius(ControlsPicture picture, ControlsDevice pad)
        {
            return ControlsAnchors.PadShapes(pad).First(s => s.name == "buttonNorth").half.x * picture.PictureRect(pad).width;
        }

        [Test]
        public void ControlsPicture_AButtonOffThePicture_ShowsItsNameWithNoLine()
        {
            InputActionMap map = PlayerMap();
            Assert.IsTrue(RebindRules.Bind(map, BindingSet.Controller, "DRIFT", "<Gamepad>/select"));
            Assert.IsFalse(ControlsAnchors.TryPoint(ControlsDevice.Controller, "<Gamepad>/select", out _), "Select is not on the picture");
            LoadingScreenView view = LoadingScreenView.On(canvas);

            view.Picture.Show(new List<(int, ControlsDevice, InputActionMap)> { (0, ControlsDevice.Controller, map) }, false);

            Assert.IsEmpty(view.Picture.PointsOf(ControlsDevice.Controller, "controls.drift"));
            Assert.IsEmpty(view.Picture.LineEnds(ControlsDevice.Controller, "controls.drift"));
            TMP_Text key = view.Picture.KeyNameOf(ControlsDevice.Controller, "controls.drift");
            Assert.IsTrue(key.gameObject.activeSelf);
            Assert.AreEqual(RebindRules.Display("<Gamepad>/select", GlyphStyle.Xbox), key.text);
            Assert.IsFalse(view.Picture.KeyNameOf(ControlsDevice.Controller, "controls.boost").gameObject.activeSelf, "a drawn button needs no name");
            CollectionAssert.IsEmpty(Faults(view.Picture, ControlsDevice.Controller));
        }

        static readonly ControlsDevice[] PADS = { ControlsDevice.Controller, ControlsDevice.PlayStation };

        // A pad picture's drawing rule: no leader passes over a control it isn't drawn to, no two leaders cross or touch, no
        // leader runs through another word (or its chip), no two words overlap, no word sits on the pad, and everything stays
        // in the picture's area
        static List<string> Faults(ControlsPicture picture, ControlsDevice device)
        {
            List<string> faults = new List<string>();
            List<(Vector2 from, Vector2 to, string owner)> lines = picture.DrawnLines(device);
            List<(Rect box, string owner)> boxes = picture.DrawnBoxes(device);
            Rect pad = picture.PictureRect(device);
            Vector2 size = ((RectTransform)picture.transform).rect.size;
            Rect area = new Rect(-size * 0.5f, size);
            foreach ((Vector2 from, Vector2 to, string owner) line in lines)
            {
                List<Vector2> own = picture.PointsOf(device, line.owner);
                foreach ((string name, Vector2 middle, Vector2 half, bool round) shape in ControlsAnchors.PadShapes(device))
                {
                    if (own.Any(p => Inside(p, shape)))
                        continue;
                    Vector2 middle = picture.OnPicture(device, shape.middle);
                    Vector2 half = new Vector2(shape.half.x * pad.width, shape.half.y * pad.height);
                    bool crosses = shape.round ? ControlsPicture.Distance(middle, line.from, line.to) < half.x
                        : ControlsPicture.Cuts(line.from, line.to, new Rect(middle - half, half * 2f), -1f);
                    if (crosses)
                        faults.Add(line.owner + "'s leader crosses " + shape.name);
                }
                foreach ((Vector2 from, Vector2 to, string owner) other in lines)
                    if (other.owner != line.owner && ControlsPicture.Cross(line.from, line.to, other.from, other.to))
                        faults.Add(line.owner + "'s leader crosses " + other.owner + "'s");
                foreach ((Rect box, string owner) box in boxes)
                    if (box.owner != line.owner && ControlsPicture.Cuts(line.from, line.to, box.box, -1f))
                        faults.Add(line.owner + "'s leader runs through " + box.owner + "'s word");
                if (!area.Contains(line.from) || !area.Contains(line.to))
                    faults.Add(line.owner + "'s leader leaves the area");
            }
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                    if (boxes[i].box.Overlaps(boxes[j].box))
                        faults.Add(boxes[i].owner + " and " + boxes[j].owner + " overlap");
                if (boxes[i].box.Overlaps(pad))
                    faults.Add(boxes[i].owner + "'s word sits on the pad");
                if (boxes[i].box.xMin < area.xMin - 0.5f || boxes[i].box.xMax > area.xMax + 0.5f || boxes[i].box.yMin < area.yMin - 0.5f || boxes[i].box.yMax > area.yMax + 0.5f)
                    faults.Add(boxes[i].owner + "'s word leaves the area");
            }
            foreach (IGrouping<string, (Rect box, string owner)> word in boxes.GroupBy(box => box.owner))
                if (word.Count() > 1)
                    faults.Add(word.Key + "'s word appears " + word.Count() + " times");
            return faults;
        }

        static bool Inside(Vector2 p, (string name, Vector2 middle, Vector2 half, bool round) shape)
        {
            Vector2 d = p - shape.middle;
            return shape.round ? (d.x * d.x) / (shape.half.x * shape.half.x) + (d.y * d.y) / (shape.half.y * shape.half.y) <= 1.0001f
                : Mathf.Abs(d.x) <= shape.half.x + 0.0001f && Mathf.Abs(d.y) <= shape.half.y + 0.0001f;
        }

        ControlsPicture ShowControls(ControlsDevice device, InputActionMap map)
        {
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.Picture.Show(new List<(int, ControlsDevice, InputActionMap)> { (0, device, map) }, false);
            return view.Picture;
        }

        static readonly string[] CONTROL_WORDS = { "controls.brake", "loading.controls.steer", "controls.accelerate", "controls.drift", "controls.boost", "loading.controls.camera" };

        [Test]
        public void ThePadPictures_DrawEveryWord_AndNoLeaderAcrossAnotherButtonWordOrLeader(
            [ValueSource(nameof(PADS))] ControlsDevice pad, [Values("en", "de", "hu", "pl", "pt-BR")] string language, [Values(0, 2)] int textSize)
        {
            try
            {
                Loc.SetLanguage(language);
                TextSize.Set(textSize);
                ControlsPicture picture = ShowControls(pad, PlayerMap());
                CollectionAssert.IsEmpty(Faults(picture, pad));
                CollectionAssert.AreEquivalent(CONTROL_WORDS, picture.DrawnBoxes(pad).Select(b => b.owner).ToList(), "each control's word once");
                foreach (string key in CONTROL_WORDS)
                    Assert.IsNotEmpty(picture.LineEnds(pad, key), key + " has a leader");
                // a leader is straight or has one elbow
                foreach (IGrouping<string, (Vector2 from, Vector2 to, string owner)> leader in picture.DrawnLines(pad).GroupBy(l => l.owner))
                    Assert.LessOrEqual(leader.Count(), 2 * picture.PointsOf(pad, leader.Key).Count, leader.Key);
                // the game's glyphs: Boost and Drift's face buttons
                GlyphStyle style = pad == ControlsDevice.PlayStation ? GlyphStyle.PlayStation : GlyphStyle.Xbox;
                Assert.AreEqual(ControlsPanel.GlyphFor("<Gamepad>/buttonSouth", style), picture.ChipOf(pad, "controls.boost"));
                Assert.AreEqual(ControlsPanel.GlyphFor("<Gamepad>/buttonWest", style), picture.ChipOf(pad, "controls.drift"));
                Assert.IsNull(picture.ChipOf(pad, "loading.controls.steer"), "a stick has no glyph");
            }
            finally
            {
                TextSize.Set(0);
            }
        }

        [Test]
        public void ThePadPictures_StayTheSameSize_AtEveryTextSize([ValueSource(nameof(PADS))] ControlsDevice pad)
        {
            try
            {
                Rect usual = ShowControls(pad, PlayerMap()).PictureRect(pad);
                TextSize.Set(2);
                Rect big = ShowControls(pad, PlayerMap()).PictureRect(pad);
                Assert.AreEqual(usual.size.x, big.size.x, 0.01f);
                Assert.Greater(usual.width, 600f, "the pad is the biggest thing on the page");
            }
            finally
            {
                TextSize.Set(0);
            }
        }

        [Test]
        public void ThePadPictures_FollowEveryRebind_AndStillCrossNothing([ValueSource(nameof(PADS))] ControlsDevice pad,
            [Values("buttonSouth", "buttonEast", "buttonNorth", "leftShoulder", "rightShoulder", "leftStickPress", "dpad/up", "dpad/left", "dpad/right", "dpad/down")] string button)
        {
            foreach (string slot in new[] { "BOOST", "DRIFT", "BRAKE", "SWAP CAMERA" })
            {
                InputActionMap map = PlayerMap();
                if (!RebindRules.Bind(map, BindingSet.Controller, slot, "<Gamepad>/" + button))
                    continue;
                ControlsPicture picture = ShowControls(pad, map);
                CollectionAssert.IsEmpty(Faults(picture, pad), slot + " on " + button);
                CollectionAssert.AreEquivalent(CONTROL_WORDS, picture.DrawnBoxes(pad).Select(b => b.owner).ToList(), slot + " on " + button);
            }
        }

        [Test]
        public void ThePadPicture_TwoWordsBoxedInOnTheFaceButtons_DropsOneLeader_AndShowsItsButtonByTheWord()
        {
            // Boost on Y and Drift on X: both leaders want the gap above B, so one word shows its glyph chip instead
            InputActionMap map = PlayerMap();
            Assert.IsTrue(RebindRules.Bind(map, BindingSet.Controller, "BOOST", "<Gamepad>/buttonNorth"));
            ControlsPicture picture = ShowControls(ControlsDevice.Controller, map);

            CollectionAssert.IsEmpty(Faults(picture, ControlsDevice.Controller));
            CollectionAssert.AreEquivalent(CONTROL_WORDS, picture.DrawnBoxes(ControlsDevice.Controller).Select(b => b.owner).ToList());
            foreach (string key in new[] { "controls.boost", "controls.drift" })
                Assert.IsNotNull(picture.ChipOf(ControlsDevice.Controller, key), key + " shows its button");
            Assert.LessOrEqual(new[] { "controls.boost", "controls.drift" }.Count(k => picture.LineEnds(ControlsDevice.Controller, k).Count == 0), 1,
                "at most one leader is dropped");
        }

        // The pad word placement searches on the main thread at every Show: how long that takes, for the plain pad, the
        // PlayStation pad in German at the biggest text, and the crowded rebind (Boost on Y, Drift on X)
        [Test]
        public void ThePadWordPlacement_TakesWellUnderHalfASecond_AtEveryShow()
        {
            InputActionMap crowded = PlayerMap();
            Assert.IsTrue(RebindRules.Bind(crowded, BindingSet.Controller, "BOOST", "<Gamepad>/buttonNorth"));
            var cases = new (string name, string language, int sizeIndex, ControlsDevice pad, InputActionMap map)[]
            {
                ("Xbox-style pad, EN, 100%", "en", 0, ControlsDevice.Controller, PlayerMap()),
                ("PlayStation pad, DE, 150%", "de", 2, ControlsDevice.PlayStation, PlayerMap()),
                ("crowded rebind (Boost on Y, Drift on X)", "en", 0, ControlsDevice.Controller, crowded),
            };
            int savedSize = System.Array.IndexOf(TextSize.SCALES, TextSize.Scale);
            try
            {
                foreach (var test in cases)
                {
                    ControlsPicture.ForgetLayouts();
                    Loc.SetLanguage(test.language);
                    TextSize.Set(test.sizeIndex);
                    LoadingScreenView view = LoadingScreenView.On(canvas);
                    var players = new List<(int, ControlsDevice, InputActionMap)> { (0, test.pad, test.map) };

                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    view.Picture.Show(players, false);
                    long first = watch.ElapsedMilliseconds;
                    watch.Restart();
                    view.Picture.Show(players, false);
                    long again = watch.ElapsedMilliseconds;

                    Debug.Log("Pad word placement, " + test.name + ": first Show " + first + " ms, repeat Show " + again + " ms");
                    Assert.Less(first, 500, test.name + ": first Show");
                    Assert.Less(again, 500, test.name + ": repeat Show");
                    Assert.LessOrEqual(again, System.Math.Max(first / 2, 20), test.name + ": the repeat Show reuses the layout");
                }
            }
            finally
            {
                TextSize.Set(Mathf.Max(0, savedSize));
            }
        }

        [Test]
        public void APageThatThrows_IsLogged_AndTheLoadGoesOn_WithTheOldPiecesBack()
        {
            bool reached = false;
            LoadingScreenView.TestFault = () => throw new System.InvalidOperationException("page broke");
            try
            {
                UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("page broke"));
                Assert.DoesNotThrow(() => LoadingScreenView.Guarded(canvas, view => view.ShowPlain()));
                reached = true; // what SceneManager does next: StartCoroutine(LoadSceneAsync)
            }
            finally
            {
                LoadingScreenView.TestFault = null;
            }

            Assert.IsTrue(reached, "the code after the page call runs");
            Assert.IsTrue(oldPicture.activeSelf && oldLeaderboard.activeSelf, "the old pieces are back");
            Assert.IsFalse(LoadingScreenView.Existing(canvas).PageShowing, "the live page is not left half drawn");
        }

        [Test]
        public void APageThatThrowsInItsOwnCode_IsLogged_AndTheLoadGoesOn()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("boom"));

            Assert.DoesNotThrow(() => LoadingScreenView.Guarded(canvas, view => throw new System.InvalidOperationException("boom")));

            Assert.IsTrue(oldPicture.activeSelf, "the old picture is back");
        }

        [Test]
        public void ALineMeetingAnother_CountsAsACross()
        {
            Assert.IsTrue(ControlsPicture.Cross(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(5f, -5f), new Vector2(5f, 5f)), "an X");
            Assert.IsTrue(ControlsPicture.Cross(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(5f, 0f), new Vector2(5f, 5f)), "a T");
            Assert.IsTrue(ControlsPicture.Cross(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(4f, 0f), new Vector2(20f, 0f)), "overlapping along one line");
            Assert.IsTrue(ControlsPicture.Cross(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(10f, 0f), new Vector2(10f, 8f)), "an L at the ends");
            Assert.IsFalse(ControlsPicture.Cross(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(0f, 3f), new Vector2(10f, 3f)), "side by side");
            Assert.IsFalse(ControlsPicture.Cross(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(12f, 0f), new Vector2(20f, 0f)), "one after the other on a line");
        }

        // ---- the keyboard grid

        // The grid's rule: every control once, in two columns of three (Accelerate, Brake, Steer | Boost, Drift, Camera),
        // rows evenly spaced, the whole centred; no cap or word overlapping another, all inside the area; each word fits at its floor
        static List<string> GridFaults(ControlsPicture picture)
        {
            List<string> faults = new List<string>();
            var cells = picture.KeyboardCells();
            Vector2 size = ((RectTransform)picture.transform).rect.size;
            Rect area = new Rect(-size * 0.5f, size);
            CollectionAssert.AreEquivalent(CONTROL_WORDS, cells.Select(c => c.key).ToList(), "every control once");

            string[][] columns = { new[] { "controls.accelerate", "controls.brake", "loading.controls.steer" }, new[] { "controls.boost", "controls.drift", "loading.controls.camera" } };
            float[] lefts = new float[2];
            for (int c = 0; c < 2; c++)
            {
                var column = columns[c].Select(k => cells.First(cell => cell.key == k)).ToList();
                for (int r = 1; r < 3; r++)
                    if (column[r].word.center.y >= column[r - 1].word.center.y)
                        faults.Add(column[r].key + " is not under " + column[r - 1].key);
                if (Mathf.Abs((column[0].word.center.y - column[1].word.center.y) - (column[1].word.center.y - column[2].word.center.y)) > 0.5f)
                    faults.Add("column " + c + "'s rows are not evenly spaced");
                if (column.Select(cell => cell.word.xMin).Distinct().Count() != 1)
                    faults.Add("column " + c + "'s words don't start level");
                lefts[c] = column.Min(cell => cell.caps.Count > 0 ? cell.caps[0].rect.xMin : cell.word.xMin);
            }
            if (lefts[1] <= cells.Where(cell => columns[0].Contains(cell.key)).Max(cell => cell.word.xMax) - 0.5f)
                faults.Add("the right column starts inside the left one");

            List<(Rect rect, string what)> pieces = new List<(Rect, string)>();
            foreach (var cell in cells)
            {
                pieces.Add((cell.word, cell.key + "'s word"));
                foreach (var cap in cell.caps)
                {
                    pieces.Add((cap.rect, cell.key + "'s cap " + cap.text));
                    if (cap.rect.xMax > cell.word.xMin + 0.5f)
                        faults.Add(cell.key + "'s cap " + cap.text + " is not before its word");
                    if (Mathf.Abs(cap.rect.center.y - cell.word.center.y) > 6f)
                        faults.Add(cell.key + "'s cap " + cap.text + " is not level with its word");
                }
                TMP_Text word = picture.LabelOf(ControlsDevice.Keyboard, cell.key);
                if (LoadingTextFit.Problem(word, LoadingTextFit.LABEL_FLOOR) is string problem)
                    faults.Add(cell.key + ": " + problem);
                if (LoadingTextFit.FloorOf(word) != LoadingTextFit.LABEL_FLOOR)
                    faults.Add(cell.key + " is not set up by LoadingTextFit");
            }
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].rect.xMin < area.xMin || pieces[i].rect.xMax > area.xMax || pieces[i].rect.yMin < area.yMin || pieces[i].rect.yMax > area.yMax)
                    faults.Add(pieces[i].what + " leaves the area");
                for (int j = i + 1; j < pieces.Count; j++)
                    if (pieces[i].rect.Overlaps(pieces[j].rect))
                        faults.Add(pieces[i].what + " and " + pieces[j].what + " overlap");
            }
            Rect all = pieces[0].rect;
            foreach (var piece in pieces)
                all = Rect.MinMaxRect(Mathf.Min(all.xMin, piece.rect.xMin), Mathf.Min(all.yMin, piece.rect.yMin), Mathf.Max(all.xMax, piece.rect.xMax), Mathf.Max(all.yMax, piece.rect.yMax));
            if (Mathf.Abs(all.center.y) > 12f)
                faults.Add("the grid is not centred up and down (" + all.center.y + ")");
            return faults;
        }

        static List<string> CapsOf(ControlsPicture picture, string key)
        {
            return picture.KeyboardCells().First(c => c.key == key).caps.Select(c => c.text).ToList();
        }

        static string Cap(string key) => RebindRules.Display("<Keyboard>/" + key, GlyphStyle.Keyboard);

        [Test]
        public void TheKeyboardGrid_ShowsEachControlOnce_WithItsKeys([Values("en", "de", "hu", "ru", "pt-BR", "fr", "pl")] string language, [Values(0, 2)] int textSize)
        {
            try
            {
                Loc.SetLanguage(language);
                TextSize.Set(textSize);
                ControlsPicture picture = ShowControls(ControlsDevice.Keyboard, PlayerMap());
                CollectionAssert.IsEmpty(GridFaults(picture));
                CollectionAssert.AreEqual(new[] { Cap("w") }, CapsOf(picture, "controls.accelerate"));
                CollectionAssert.AreEqual(new[] { Cap("s") }, CapsOf(picture, "controls.brake"));
                CollectionAssert.AreEqual(new[] { Cap("a"), Cap("d") }, CapsOf(picture, "loading.controls.steer"));
                CollectionAssert.AreEqual(new[] { Cap("space") }, CapsOf(picture, "controls.boost"));
                CollectionAssert.AreEqual(new[] { Cap("leftShift") }, CapsOf(picture, "controls.drift"));
                CollectionAssert.AreEqual(new[] { Cap("tab"), Cap("q"), Cap("e") }, CapsOf(picture, "loading.controls.camera"));
            }
            finally
            {
                TextSize.Set(0);
            }
        }

        [Test]
        public void TheKeyboardGrid_KeepsItsCapsTheSameSize_AtTheBiggestTextSize()
        {
            try
            {
                Rect usual = ShowControls(ControlsDevice.Keyboard, PlayerMap()).KeyboardCells().First(c => c.key == "controls.accelerate").caps[0].rect;
                TextSize.Set(2);
                Rect big = ShowControls(ControlsDevice.Keyboard, PlayerMap()).KeyboardCells().First(c => c.key == "controls.accelerate").caps[0].rect;
                Assert.AreEqual(usual.size, big.size);
            }
            finally
            {
                TextSize.Set(0);
            }
        }

        [Test]
        public void TheKeyboardGrid_FollowsARebind()
        {
            InputActionMap map = PlayerMap();
            Assert.IsTrue(RebindRules.Bind(map, BindingSet.Keyboard, "BOOST", "<Keyboard>/f"));
            Assert.IsTrue(RebindRules.Bind(map, BindingSet.Keyboard, "DRIFT", "<Keyboard>/v"));
            ControlsPicture picture = ShowControls(ControlsDevice.Keyboard, map);

            CollectionAssert.IsEmpty(GridFaults(picture));
            CollectionAssert.AreEqual(new[] { Cap("f") }, CapsOf(picture, "controls.boost"));
            CollectionAssert.AreEqual(new[] { Cap("v") }, CapsOf(picture, "controls.drift"));
        }

        [Test]
        public void TheKeyboardGrid_AKeyWithALongName_GetsAWiderCap_ThatStillFits([Values("en", "de", "hu")] string language)
        {
            try
            {
                Loc.SetLanguage(language);
                TextSize.Set(2);
                InputActionMap map = PlayerMap();
                Assert.IsTrue(RebindRules.Bind(map, BindingSet.Keyboard, "SWAP CAMERA", "<Keyboard>/rightCtrl"));
                Assert.IsTrue(RebindRules.Bind(map, BindingSet.Keyboard, "CAMERA LEFT", "<Keyboard>/numpadEnter"));
                Assert.IsTrue(RebindRules.Bind(map, BindingSet.Keyboard, "STEER LEFT", "<Keyboard>/leftArrow"));
                Assert.IsTrue(RebindRules.Bind(map, BindingSet.Keyboard, "STEER RIGHT", "<Keyboard>/rightArrow"));
                ControlsPicture picture = ShowControls(ControlsDevice.Keyboard, map);

                CollectionAssert.IsEmpty(GridFaults(picture));
                CollectionAssert.AreEqual(new[] { Cap("rightCtrl"), Cap("numpadEnter"), Cap("e") }, CapsOf(picture, "loading.controls.camera"));
                var camera = picture.KeyboardCells().First(c => c.key == "loading.controls.camera");
                Assert.Greater(camera.caps[0].rect.width, camera.caps[2].rect.width, "a long name gets a wider cap");
            }
            finally
            {
                TextSize.Set(0);
            }
        }

        [Test]
        public void TheKeyboardGrid_TwoControlsOnOneKey_ShowTheKeyInBoth()
        {
            InputActionMap map = PlayerMap();
            RebindSlot drift = RebindRules.SlotsFor(map, BindingSet.Keyboard).First(s => s.Name == "DRIFT");
            map.FindAction(drift.Action).ApplyBindingOverride(drift.BindingIndex, "<Keyboard>/space"); // as bindings.cfg could hold it: Boost's key too
            ControlsPicture picture = ShowControls(ControlsDevice.Keyboard, map);

            CollectionAssert.IsEmpty(GridFaults(picture));
            CollectionAssert.AreEqual(new[] { Cap("space") }, CapsOf(picture, "controls.drift"));
            CollectionAssert.AreEqual(new[] { Cap("space") }, CapsOf(picture, "controls.boost"));
        }

        [Test]
        public void TheKeyboardGrid_AControlWithNoKey_ShowsItsWordAlone()
        {
            InputActionMap map = PlayerMap();
            RebindSlot drift = RebindRules.SlotsFor(map, BindingSet.Keyboard).First(s => s.Name == "DRIFT");
            map.FindAction(drift.Action).ApplyBindingOverride(drift.BindingIndex, "");
            ControlsPicture picture = ShowControls(ControlsDevice.Keyboard, map);

            CollectionAssert.IsEmpty(GridFaults(picture));
            CollectionAssert.IsEmpty(CapsOf(picture, "controls.drift"));
        }

        [Test]
        public void TheKeyboardGrid_DrawsNoLeaders()
        {
            ControlsPicture picture = ShowControls(ControlsDevice.Keyboard, PlayerMap());
            CollectionAssert.IsEmpty(picture.DrawnLines(ControlsDevice.Keyboard));
        }

        [Test]
        public void ReduceMotion_PutsEverythingInPlaceAtOnce()
        {
            Comfort.ReduceMotion = true;
            LoadingScreenView view = ShowPreMatch(RulesOf(GameMode.Infection));

            view.Step(0.05f);

            float alpha = view.TileAlpha(0);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(view.TileRest(i), view.TileAt(i), "tile " + i + " in place");
                Assert.AreEqual(alpha, view.TileAlpha(i), 0.0001f, "tile " + i + " fades with the others");
            }

            // With motion, the third tile is still on its way
            Comfort.ReduceMotion = false;
            view = ShowPreMatch(RulesOf(GameMode.Infection));
            view.Step(0.05f);
            Assert.AreNotEqual(view.TileRest(2), view.TileAt(2));
        }

        [Test]
        public void ShowPlain_ShowsNoTilesTipsOrControls()
        {
            LoadingScreenView view = ShowPreMatch(RulesOf(GameMode.Standard));

            view.ShowPlain();

            Assert.IsEmpty(Shown(view.Texts));
            Assert.IsFalse(view.Picture.gameObject.activeInHierarchy);
            Assert.IsFalse(view.TipText.gameObject.activeInHierarchy);
            Assert.IsFalse(view.BarShowing);
            Assert.IsFalse(oldPicture.activeSelf, "the old picture stays hidden");
            Assert.IsTrue(view.Logo.gameObject.activeInHierarchy, "the logo");
            Assert.IsNotNull(view.Logo.sprite, "the logo's picture (Resources/Loading/Logo)");
            Image backdrop = view.transform.Find("Background").GetComponent<Image>();
            Assert.IsNotNull(backdrop.sprite, "the backdrop's picture (Resources/Loading/Background)");
            Assert.IsNull(view.transform.Find("Border"), "the flat frame is only the fallback");
            view.Step(10f); // no tips to cycle: nothing to index
        }

        [Test]
        public void Clear_PutsTheOldPiecesBackAsTheyWere()
        {
            oldLeaderboard.SetActive(false); // SceneManager hides it before every load but the golden one
            LoadingScreenView view = ShowPreMatch(RulesOf(GameMode.Standard));
            Assert.IsFalse(oldPicture.activeSelf);

            view.Clear();

            Assert.IsTrue(oldPicture.activeSelf, "the old picture is back");
            Assert.IsFalse(oldLeaderboard.activeSelf, "the leaderboard stays as it was");
            Assert.IsFalse(view.gameObject.activeSelf, "the page is gone");
            Assert.AreSame(view, LoadingScreenView.Existing(canvas));
        }

        [Test]
        public void Existing_OnABareCanvas_BuildsNothing()
        {
            Assert.IsNull(LoadingScreenView.Existing(canvas));
            Assert.IsTrue(oldPicture.activeSelf);
        }

        [Test]
        public void ThePage_WaitsForTheCover_BeforeAnythingArrivesOrChanges()
        {
            float covered = 0f;
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.SecondsCovered = () => covered;
            view.ShowPreMatch(LoadingContent.PreMatch(RulesOf(GameMode.Standard)), new PlayerRoster(), false, false);
            string first = view.TipText.text;

            view.Step(5f); // still wiping in
            Assert.AreEqual(0f, view.TileAlpha(0), "no tile has arrived unseen");
            Assert.AreEqual(first, view.TipText.text, "the first tip waits");

            covered = 0.1f;
            view.Step(0.1f);
            Assert.Greater(view.TileAlpha(0), 0f, "arriving once covered");
            view.Step(3.8f);
            Assert.AreEqual(first, view.TipText.text, "the first tip gets its full 4 s");
            view.Step(0.2f);
            Assert.AreNotEqual(first, view.TipText.text);
        }

        [Test]
        public void Online_ShowsACountdownBar_ThatIsEmptyByEightSeconds()
        {
            float covered = 0f;
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.SecondsCovered = () => covered;
            view.ShowPreMatch(LoadingContent.PreMatch(HouseRules.Normal), new PlayerRoster(), true, false);

            view.Step(0f);
            Assert.IsTrue(view.BarShowing);
            Assert.AreEqual(1f, view.BarFill, 0.0001f);

            covered = 4f;
            view.Step(0f);
            Assert.AreEqual(LoadingTiming.BarLeft(4f, false), view.BarFill, 0.0001f);

            covered = 8f;
            view.Step(0f);
            Assert.AreEqual(0f, view.BarFill, 0.0001f);
        }

        [Test]
        public void Local_AndARematch_ShowNoCountdownBar()
        {
            LoadingScreenView view = ShowPreMatch(HouseRules.Normal, online: false);
            view.Step(0f);
            Assert.IsFalse(view.BarShowing, "local");

            view = ShowPreMatch(HouseRules.Normal, online: true, rematch: true);
            view.Step(0f);
            Assert.IsFalse(view.BarShowing, "an online rematch");
        }
    }
}
