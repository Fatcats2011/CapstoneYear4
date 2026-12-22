using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DoA.Tests
{
    /// <summary>
    /// The loading screen's player strip (PlayerStrip): a card per player in seat order, CPU and keyboard labels, the
    /// local ready buttons turning into ticks, none online, a seat that leaves, the seat portrait's pictures given back,
    /// and how LoadingScreenManager hands the ready press to it
    /// </summary>
    public class PlayerStripTests
    {
        readonly TestObjects objects = new TestObjects();
        StringsCsv savedCsv;
        bool savedColourblind;
        System.Func<PlayerSlot, Transform, GhostPortrait> savedTake;
        System.Func<PlayerSlot, bool> savedKeyboard;

        [SetUp]
        public void SetUp()
        {
            savedCsv = Loc.Csv;
            Loc.Csv = StringsCsv.Load();
            Loc.SetLanguage("en");
            savedColourblind = Colourblind.On;
            Colourblind.On = false;
            savedTake = SeatPortrait.Take;
            SeatPortrait.Take = (slot, holder) => null; // no scooter model to photograph in EditMode
            savedKeyboard = PlayerStrip.OnKeyboard;
        }

        [TearDown]
        public void TearDown()
        {
            SeatPortrait.Take = savedTake;
            PlayerStrip.OnKeyboard = savedKeyboard;
            Colourblind.On = savedColourblind;
            Loc.SetLanguage("en");
            Loc.Csv = savedCsv;
            objects.DestroyAll();
        }

        PlayerStrip NewStrip()
        {
            GameObject holder = new GameObject("Strip", typeof(RectTransform));
            objects.Keep(holder);
            ((RectTransform)holder.transform).sizeDelta = new Vector2(1800f, 120f);
            return holder.AddComponent<PlayerStrip>();
        }

        PlayerInput NewPad()
        {
            return objects.Add<PlayerInput>();
        }

        // Seats 0 and 1 are people on this machine
        PlayerRoster TwoPeople(out PlayerInput first, out PlayerInput second)
        {
            PlayerRoster roster = new PlayerRoster();
            roster.JoinLocal(first = NewPad());
            roster.JoinLocal(second = NewPad());
            return roster;
        }

        [Test]
        public void Show_OneCardPerPlayer_InSeatOrder()
        {
            PlayerRoster roster = new PlayerRoster();
            roster.JoinLocal(NewPad());
            PlayerInput leaver = NewPad();
            roster.JoinLocal(leaver);
            roster.JoinLocal(NewPad());
            roster.Leave(leaver);
            roster.JoinBotAt(objects.NewGameObject("Bot"), 0, 3);
            PlayerStrip strip = NewStrip();

            strip.Show(roster, false);

            Assert.AreEqual(3, strip.Cards);
            CollectionAssert.AreEqual(new[] { 0, 2, 3 }, strip.Seats);
            foreach (int seat in strip.Seats)
            {
                Assert.AreEqual(Scoreboard.ShownName(seat), strip.NameOf(seat).text, "the name the scoreboard shows");
                Assert.AreEqual(PlayerNames.Fallback(seat), strip.SeatLabelOf(seat).text, "seat " + seat);
            }
            Assert.IsFalse(strip.PortraitOf(0).Colour == strip.PortraitOf(2).Colour, "each seat has its own colour");
        }

        [Test]
        public void ANameIsShownLiterally_NeverReadAsMarkup()
        {
            PlayerRoster roster = new PlayerRoster();
            roster.JoinLocal(NewPad());
            PlayerStrip strip = NewStrip();

            strip.Show(roster, false);

            TMPro.TMP_Text name = strip.NameOf(0);
            Assert.IsFalse(name.richText, "a Steam name is the player's own, never markup");
            name.text = "<size=300>X";
            Assert.AreEqual("<size=300>X", name.text, "the tag is kept as typed");
            Assert.IsFalse(name.richText, "so it draws as typed, not as a size change");
        }

        [Test]
        public void ABot_SaysCpu_AndIsReadyAtOnce()
        {
            PlayerRoster roster = new PlayerRoster();
            roster.JoinLocal(NewPad());
            roster.JoinBotAt(objects.NewGameObject("Bot"), 0, 1);
            PlayerStrip strip = NewStrip();

            strip.Show(roster, false);

            Assert.IsTrue(strip.DeviceOf(1).gameObject.activeSelf);
            Assert.AreEqual(Loc.Get("loading.cpu"), strip.DeviceOf(1).text);
            Assert.IsTrue(strip.IsReady(1), "a CPU driver has no button to press");
            Assert.IsFalse(strip.IsReady(0), "a person has");
            Assert.IsFalse(strip.DeviceOf(0).gameObject.activeSelf, "a pad player's card says no device");

            strip.PromptReady();
            Assert.IsFalse(strip.ButtonShown(1), "no button for a CPU driver");
            Assert.IsTrue(strip.TickShown(1));
        }

        [Test]
        public void AKeyboardPlayer_SaysKeyboard()
        {
            PlayerRoster roster = TwoPeople(out _, out PlayerInput second);
            PlayerStrip.OnKeyboard = slot => slot.Input == second;
            PlayerStrip strip = NewStrip();

            strip.Show(roster, false);

            Assert.AreEqual(Loc.Get("loading.keyboard"), strip.DeviceOf(1).text);
            Assert.IsTrue(strip.DeviceOf(1).gameObject.activeSelf);
            Assert.IsFalse(strip.DeviceOf(0).gameObject.activeSelf);
        }

        [Test]
        public void PromptReady_ThenMarkReady_TurnsThatSeatsButtonIntoATick_AndNoOtherSeats()
        {
            PlayerRoster roster = TwoPeople(out _, out _);
            PlayerStrip strip = NewStrip();
            strip.Show(roster, false);
            Assert.IsFalse(strip.ButtonShown(0), "no button before the prompt");
            Assert.IsFalse(strip.CountText.gameObject.activeSelf, "no count before the prompt");

            strip.PromptReady();
            Assert.IsTrue(strip.ButtonShown(0));
            Assert.IsTrue(strip.ButtonShown(1));
            Assert.AreEqual(Loc.Get("loading.ready.count", 0, 2), strip.CountText.text);

            strip.MarkReady(1);

            Assert.IsFalse(strip.ButtonShown(1));
            Assert.IsTrue(strip.TickShown(1));
            Assert.IsTrue(strip.IsReady(1));
            Assert.IsTrue(strip.ButtonShown(0), "the other seat still has its button");
            Assert.IsFalse(strip.TickShown(0));
            Assert.IsFalse(strip.IsReady(0));
            Assert.AreEqual(Loc.Get("loading.ready.count", 1, 2), strip.CountText.text);
        }

        [Test]
        public void Online_ShowsNoReadyButtons()
        {
            PlayerRoster roster = TwoPeople(out _, out _);
            PlayerStrip strip = NewStrip();
            strip.Show(roster, true);

            strip.PromptReady();
            strip.MarkReady(0);

            for (int seat = 0; seat < 2; seat++)
            {
                Assert.IsFalse(strip.ButtonShown(seat), "no button, seat " + seat);
                Assert.IsFalse(strip.TickShown(seat), "no tick, seat " + seat);
            }
            Assert.IsFalse(strip.CountText.gameObject.activeSelf, "no ready count");
            Assert.AreEqual(2, strip.Cards, "the cards still show");
        }

        [Test]
        public void ASeatThatLeaves_LosesItsCard_WithoutAnError()
        {
            PlayerRoster roster = TwoPeople(out _, out PlayerInput second);
            roster.JoinLocal(NewPad());
            PlayerStrip strip = NewStrip();
            strip.Show(roster, false);
            strip.PromptReady();
            strip.MarkReady(0);

            roster.Leave(second);
            Assert.DoesNotThrow(() => strip.Tick());

            Assert.AreEqual(2, strip.Cards);
            CollectionAssert.AreEqual(new[] { 0, 2 }, strip.Seats);
            Assert.IsTrue(strip.IsReady(0), "the others keep their mark");
            Assert.IsFalse(strip.IsReady(1), "nothing left for the gone seat");
            Assert.AreEqual(Loc.Get("loading.ready.count", 1, 2), strip.CountText.text, "the count follows the people left");

            strip.MarkReady(2);
            Assert.AreEqual(Loc.Get("loading.ready.count", 2, 2), strip.CountText.text, "everyone left can still be ready");
        }

        [Test]
        public void APadUnplugged_KeepsTheCard_WithoutAnError()
        {
            PlayerRoster roster = TwoPeople(out PlayerInput first, out _);
            PlayerStrip strip = NewStrip();
            strip.Show(roster, false);
            strip.PromptReady();

            Object.DestroyImmediate(first.gameObject); // its device goes; the seat is still in the roster

            Assert.DoesNotThrow(() => strip.Tick());
            Assert.DoesNotThrow(() => strip.MarkReady(0));
            Assert.AreEqual(2, strip.Cards);
            Assert.IsTrue(strip.IsReady(0));
        }

        [Test]
        public void MarkReady_ForASeatWithNoCard_IsIgnored()
        {
            PlayerRoster roster = TwoPeople(out _, out _);
            PlayerStrip strip = NewStrip();
            strip.Show(roster, false);
            strip.PromptReady();

            Assert.DoesNotThrow(() => strip.MarkReady(3));
            Assert.DoesNotThrow(() => strip.MarkReady(-1));

            Assert.AreEqual(2, strip.Cards);
            Assert.IsFalse(strip.IsReady(3));
            Assert.AreEqual(Loc.Get("loading.ready.count", 0, 2), strip.CountText.text);
        }

        [Test]
        public void Clear_FreesEveryPortrait()
        {
            SeatPortrait.Take = (slot, holder) => new GhostPortrait();
            int before = SeatPortrait.Live;
            PlayerRoster roster = TwoPeople(out _, out _);
            roster.JoinLocal(NewPad());
            PlayerStrip strip = NewStrip();

            strip.Show(roster, false);
            Assert.AreEqual(before + 3, SeatPortrait.Live, "one picture per card");

            strip.Clear();

            Assert.AreEqual(before, SeatPortrait.Live, "every picture given back");
            Assert.AreEqual(0, strip.Cards);
            Assert.IsFalse(strip.Showing);
        }

        [Test]
        public void ASeatThatLeaves_GivesItsPortraitBack_AndShowingAgainDoesNotLeakOne()
        {
            SeatPortrait.Take = (slot, holder) => new GhostPortrait();
            int before = SeatPortrait.Live;
            PlayerRoster roster = TwoPeople(out _, out PlayerInput second);
            PlayerStrip strip = NewStrip();
            strip.Show(roster, false);

            roster.Leave(second);
            strip.Tick();
            Assert.AreEqual(before + 1, SeatPortrait.Live, "the leaver's picture is back");

            strip.Show(roster, false);
            strip.Show(roster, false);
            Assert.AreEqual(before + 1, SeatPortrait.Live, "a new page does not stack pictures");
        }

        [Test]
        public void ColourblindMode_AddsEachSeatsBadge()
        {
            PlayerRoster roster = TwoPeople(out _, out _);
            PlayerStrip strip = NewStrip();
            strip.Show(roster, false);
            Assert.IsFalse(strip.BadgeShown(0));

            Colourblind.On = true;
            strip.Tick();

            Assert.IsTrue(strip.BadgeShown(0));
            Assert.IsTrue(strip.BadgeShown(1));
        }

        [Test]
        public void ALongName_ShrinksThenEndsInAnEllipsis_NeverWrapping()
        {
            PlayerRoster roster = TwoPeople(out _, out _);
            PlayerStrip strip = NewStrip();
            strip.Show(roster, false);

            TMPro.TMP_Text name = strip.NameOf(0);
            Assert.IsTrue(name.enableAutoSizing, "shrinks first");
            Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, name.overflowMode, "then ends in an ellipsis");
            Assert.IsFalse(name.enableWordWrapping, "one line");
            Assert.Less(name.fontSizeMin, name.fontSizeMax);
        }

        // ---- The view hosts the strip, and the manager hands the ready press to it ----

        Canvas NewLoadingCanvas(out GameObject oldPicture)
        {
            GameObject holder = objects.NewGameObject("Loading Screen World Canvas");
            Canvas canvas = holder.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)holder.transform).sizeDelta = new Vector2(3840f, 2160f);
            oldPicture = new GameObject("Image", typeof(RectTransform));
            oldPicture.transform.SetParent(holder.transform, false);
            return canvas;
        }

        [Test]
        public void TheView_ShowsTheStrip_OnAPreMatchPage_AndClearsItWithThePage()
        {
            Canvas canvas = NewLoadingCanvas(out _);
            PlayerRoster roster = TwoPeople(out _, out _);
            LoadingScreenView view = LoadingScreenView.On(canvas);

            view.ShowPreMatch(LoadingContent.PreMatch(HouseRules.Normal), roster, false, false);
            Assert.AreEqual(2, view.Players.Cards);
            Assert.IsTrue(view.Texts.Contains(view.Players.NameOf(0)), "the strip's words are on the page");

            view.ShowPlain();
            Assert.AreEqual(0, view.Players.Cards, "a plain screen has no players");

            view.ShowPreMatch(LoadingContent.PreMatch(HouseRules.Normal), roster, false, false);
            view.Clear();
            Assert.AreEqual(0, view.Players.Cards);
            Assert.IsFalse(view.Players.Showing);
        }

        [Test]
        public void TheManager_HandsTheReadyPressToTheStrip_AndLeavesTheOldPromptHidden()
        {
            Canvas canvas = NewLoadingCanvas(out _);
            GameObject confirm = new GameObject("Text Confirm", typeof(RectTransform));
            confirm.transform.SetParent(canvas.transform, false);
            GameObject buttons = new GameObject("Player Confirms", typeof(RectTransform));
            buttons.transform.SetParent(canvas.transform, false);
            GameObject[] fills = { new GameObject("Fill 1", typeof(RectTransform)), new GameObject("Fill 2", typeof(RectTransform)) };
            foreach (GameObject fill in fills)
                fill.transform.SetParent(buttons.transform, false);
            GameObject positions = new GameObject("Button Positions", typeof(RectTransform));
            positions.transform.SetParent(canvas.transform, false);
            LoadingScreenManager manager = canvas.gameObject.AddComponent<LoadingScreenManager>();
            manager.textConfirm = confirm;
            manager.ButtonGameobjects = fills;
            manager.buttonPositions = new[] { positions.transform };
            PlayerRoster roster = TwoPeople(out _, out _);
            LoadingScreenView view = LoadingScreenView.On(canvas);
            view.ShowPreMatch(LoadingContent.PreMatch(HouseRules.Normal), roster, false, false);
            Assert.IsFalse(confirm.activeSelf, "the old PRESS A is hidden");

            manager.InitalizeButtonGameobjects(roster);

            Assert.IsTrue(view.Players.ButtonShown(0), "the strip asks for the press");
            Assert.IsTrue(view.Players.ButtonShown(1));
            Assert.IsFalse(confirm.activeSelf, "the old prompt stays hidden");
            Assert.IsFalse(buttons.activeSelf);

            manager.ConfirmButton(1);

            Assert.IsTrue(view.Players.IsReady(1));
            Assert.IsTrue(view.Players.TickShown(1));
            Assert.IsFalse(view.Players.IsReady(0));
        }

        [Test]
        public void TheManager_WithNoPageUp_KeepsItsOldPrompt()
        {
            Canvas canvas = NewLoadingCanvas(out _);
            GameObject confirm = new GameObject("Text Confirm", typeof(RectTransform));
            confirm.transform.SetParent(canvas.transform, false);
            confirm.SetActive(false);
            GameObject fill = new GameObject("Fill 1", typeof(RectTransform));
            fill.transform.SetParent(canvas.transform, false);
            fill.SetActive(false);
            GameObject position = new GameObject("Position", typeof(RectTransform));
            position.transform.SetParent(canvas.transform, false);
            LoadingScreenManager manager = canvas.gameObject.AddComponent<LoadingScreenManager>();
            manager.textConfirm = confirm;
            manager.ButtonGameobjects = new[] { fill };
            manager.buttonPositions = new[] { position.transform };
            PlayerRoster roster = new PlayerRoster();
            roster.JoinLocal(NewPad());

            manager.InitalizeButtonGameobjects(roster); // the golden round's load has no live page yet

            Assert.IsTrue(confirm.activeSelf);
            Assert.IsTrue(fill.activeSelf);
        }
    }
}
