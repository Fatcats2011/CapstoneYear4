using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Dispatch's board and tickets: what a ticket shows for each state of a seat, when a ticket flashes, the ready
    /// counter and the banner over the countdown
    /// </summary>
    public class DispatchBoardTests
    {
        readonly TestObjects objects = new TestObjects();

        class Ticket
        {
            public TicketView View;
            public GameObject Filled, Hiring, Stamp, GettingReady, Mine;
            public TMP_Text ColourName, HatName, StampText;
        }

        DispatchBoard board;
        Ticket[] seats;
        GameObject banner;
        TMP_Text readyLine;

        [SetUp]
        public void SetUp()
        {
            board = objects.Add<DispatchBoard>();
            seats = new Ticket[Constants.MAX_PLAYERS];
            TicketView[] views = new TicketView[seats.Length];
            for (int i = 0; i < seats.Length; i++)
            {
                Ticket t = new Ticket { View = objects.Add<TicketView>() };
                t.Filled = objects.NewGameObject("Filled");
                t.Hiring = objects.NewGameObject("Hiring");
                t.Stamp = objects.NewGameObject("Stamp");
                t.GettingReady = objects.NewGameObject("Getting Ready");
                t.Mine = objects.NewGameObject("Mine");
                t.ColourName = objects.Add<TextMeshProUGUI>();
                t.HatName = objects.Add<TextMeshProUGUI>();
                t.StampText = t.Stamp.AddComponent<TextMeshProUGUI>();
                Set(t.View, "filled", t.Filled);
                Set(t.View, "hiring", t.Hiring);
                Set(t.View, "stamp", t.Stamp);
                Set(t.View, "gettingReady", t.GettingReady);
                Set(t.View, "mineMarker", t.Mine);
                Set(t.View, "colourName", t.ColourName);
                Set(t.View, "hatName", t.HatName);
                seats[i] = t;
                views[i] = t.View;
            }

            banner = objects.NewGameObject("Banner");
            banner.SetActive(false);
            readyLine = objects.Add<TextMeshProUGUI>();
            Set(board, "tickets", views);
            Set(board, "banner", banner);
            Set(board, "readyLine", readyLine);
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        // The scene wires the serialized fields; the tests wire them by name
        static void Set(object target, string field, object value)
        {
            FieldInfo info = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            info.SetValue(target, value);
        }

        static TicketState[] Seated(params (int seat, string name, bool ready, bool mine)[] players)
        {
            List<(int, string, int, int, bool, bool)> list = new List<(int, string, int, int, bool, bool)>();
            foreach (var p in players)
                list.Add((p.seat, p.name, 0, 0, p.ready, p.mine));
            return DispatchRules.Tickets(list);
        }

        [Test]
        public void Apply_FreeSeat_ShowsHiring()
        {
            board.Apply(Seated());

            Assert.IsTrue(seats[0].Hiring.activeSelf);
            Assert.IsFalse(seats[0].Filled.activeSelf);
        }

        [Test]
        public void Apply_ReadySeat_ShowsStamp_NotGettingReady()
        {
            board.Apply(Seated((0, "Ann", true, false), (1, "Bo", false, false)));

            Assert.IsTrue(seats[0].Stamp.activeSelf);
            Assert.IsFalse(seats[0].GettingReady.activeSelf);
            Assert.IsFalse(seats[1].Stamp.activeSelf);
            Assert.IsTrue(seats[1].GettingReady.activeSelf);
            Assert.AreEqual("READY", seats[0].StampText.text, "the stamp says READY (playtest, 2026-11-25)");
        }

        [Test]
        public void Apply_Mine_ShowsMarker_OnlyOnThatTicket()
        {
            board.Apply(Seated((0, "Ann", false, false), (1, "Bo", false, true)));

            Assert.IsFalse(seats[0].Mine.activeSelf);
            Assert.IsTrue(seats[1].Mine.activeSelf);
            Assert.IsFalse(seats[2].Mine.activeSelf);
        }

        [Test]
        public void Apply_SetsReadyLine()
        {
            board.Apply(Seated((0, "Ann", true, false), (1, "Bo", false, false)));

            Assert.AreEqual("1 / 2 READY", readyLine.text);
        }

        [Test]
        public void Apply_SameStatesTwice_FlashesOnce()
        {
            board.Apply(Seated((0, "Ann", false, false)));
            board.Apply(Seated((0, "Ann", false, false)));

            Assert.AreEqual(1, seats[0].View.FlashCount);
        }

        [Test]
        public void Apply_ChangedSeat_FlashesThatTicketOnly()
        {
            board.Apply(Seated((0, "Ann", false, false), (1, "Bo", false, false)));
            board.Apply(Seated((0, "Ann", true, false), (1, "Bo", false, false)));

            Assert.AreEqual(2, seats[0].View.FlashCount);
            Assert.AreEqual(1, seats[1].View.FlashCount);
        }

        [Test]
        public void Apply_SeatEmpties_NoFlash_ShowsHiring()
        {
            board.Apply(Seated((0, "Ann", true, false), (1, "Bo", true, false)));
            board.Apply(Seated((0, "Ann", true, false)));

            Assert.AreEqual(1, seats[1].View.FlashCount);
            Assert.IsTrue(seats[1].Hiring.activeSelf);
            Assert.AreEqual("1 / 1 READY", readyLine.text);
        }

        [Test]
        public void Banner_FollowsCountdownEvents()
        {
            board.OnCountdownBegan();
            Assert.IsTrue(banner.activeSelf);

            board.OnCountdownStopped();
            Assert.IsFalse(banner.activeSelf);

            // A join during the banner raises Stopped, and Began can come twice
            Assert.DoesNotThrow(() =>
            {
                board.OnCountdownBegan();
                board.OnCountdownBegan();
            });
            Assert.IsTrue(banner.activeSelf);

            board.OnCountdownStopped();
            Assert.IsFalse(banner.activeSelf);
        }

        [Test]
        public void TicketView_EmptyDisplayName_UsesAssetName()
        {
            PlayerColorInformationSO colour = ScriptableObject.CreateInstance<PlayerColorInformationSO>();
            colour.name = "Ghost Green";
            PlayerHatInformationSO hat = ScriptableObject.CreateInstance<PlayerHatInformationSO>();
            hat.name = "Top Hat";
            hat.displayName = "Fancy Hat";
            try
            {
                seats[0].View.Show(new TicketState { Seat = 0, Taken = true, Name = "Ann" }, null, colour, hat);

                Assert.AreEqual("Ghost Green", seats[0].ColourName.text);
                Assert.AreEqual("Fancy Hat", seats[0].HatName.text);
            }
            finally
            {
                Object.DestroyImmediate(colour);
                Object.DestroyImmediate(hat);
            }
        }

        [Test]
        public void JoinPrompts_HiddenOnDispatch_ComeBackAsTheyWere()
        {
            PlayerSelectCanvas canvas = objects.Add<PlayerSelectCanvas>();
            GameObject[] prompts = new GameObject[Constants.MAX_PLAYERS];
            for (int i = 0; i < prompts.Length; i++)
                prompts[i] = objects.NewGameObject("Join Prompt " + i);
            prompts[1].SetActive(false);
            canvas.pressButtonTexts = prompts;

            canvas.SetJoinPromptsHidden(true);
            Assert.IsFalse(prompts[0].activeSelf);

            // A seat freed while hidden: its prompt waits for the end of the hiding
            canvas.TogglePressButtonTexts(1, true);
            Assert.IsFalse(prompts[1].activeSelf);

            canvas.SetJoinPromptsHidden(false);
            Assert.IsTrue(prompts[0].activeSelf);
            Assert.IsTrue(prompts[1].activeSelf);
            Assert.IsTrue(prompts[3].activeSelf);
        }

        // I-2: the board stays up through a lobby switch's moment offline, so Local Play's player select doesn't show
        [Test]
        public void ShowsFor_OnlineOrSwitching_InPlayerSelectOnly()
        {
            Assert.IsTrue(DispatchBoard.ShowsFor(true, false, false, GameState.PlayerSelect), "online");
            Assert.IsTrue(DispatchBoard.ShowsFor(false, true, false, GameState.PlayerSelect), "between sessions in a switch");
            Assert.IsFalse(DispatchBoard.ShowsFor(false, false, false, GameState.PlayerSelect), "Local Play");
            Assert.IsFalse(DispatchBoard.ShowsFor(true, true, true, GameState.Menu), "not outside player select");
        }

        // Multiplayer on the title screen: the board is up while the lobby is being made, so Local Play's player select
        // never flashes up before it
        [Test]
        public void ShowsFor_GettingOnline_InPlayerSelect()
        {
            Assert.IsTrue(DispatchBoard.ShowsFor(false, false, true, GameState.PlayerSelect));
        }

        // Until the room's scene is up, a backdrop covers what's behind the board
        [Test]
        public void Backdrop_UntilTheRoomIsUp()
        {
            GameObject backdrop = objects.NewGameObject("Backdrop");
            Set(board, "backdrop", backdrop);

            board.ShowBackdrop(false);
            Assert.IsTrue(backdrop.activeSelf, "no room yet");
            board.ShowBackdrop(true);
            Assert.IsFalse(backdrop.activeSelf, "the room is up");
        }

        // The Find prompt (F / LB): what pressing it does, on the host only (a friends-only host's press starts looking)
        GameObject FindPrompt(out TMP_Text label)
        {
            GameObject prompt = objects.NewGameObject("Find Prompt");
            label = objects.Add<TextMeshProUGUI>();
            label.transform.SetParent(prompt.transform, false);
            Set(board, "findPrompt", prompt);
            return prompt;
        }

        [Test]
        public void FindPrompt_Host_NotLooking_FindPlayers()
        {
            GameObject prompt = FindPrompt(out TMP_Text label);

            board.ShowFindPrompt(true, false);

            Assert.IsTrue(prompt.activeSelf);
            Assert.AreEqual("FIND PLAYERS", label.text);
        }

        [Test]
        public void FindPrompt_Client_Hidden()
        {
            GameObject prompt = FindPrompt(out _);
            board.ShowFindPrompt(true, false);

            board.ShowFindPrompt(false, false);

            Assert.IsFalse(prompt.activeSelf, "a client's press does nothing");
        }

        [Test]
        public void FindPrompt_Looking_StopLooking()
        {
            FindPrompt(out TMP_Text label);

            board.ShowFindPrompt(true, true);

            Assert.AreEqual("STOP LOOKING", label.text);
        }

        // No prompt row to build it in: nothing
        [Test]
        public void FindPrompt_NoneWired_Nothing()
        {
            Assert.DoesNotThrow(() => board.ShowFindPrompt(true, true));
        }

        // The Find prompt goes with the board and comes back with it
        [Test]
        public void FindPrompt_HiddenWithTheBoard()
        {
            GameObject prompt = FindPrompt(out _);
            board.ShowFindPrompt(true, false);

            Reflect.Invoke(board, "SetShowing", false);
            Assert.IsFalse(prompt.activeSelf, "hidden with the board");

            board.ShowFindPrompt(true, false);
            Assert.IsTrue(prompt.activeSelf, "shown again once the board is up");
        }

        // An old scene without one: the board builds it in the prompt row (MATCH RULES is built after it)
        [Test]
        public void FindPrompt_MissingFromTheScene_BuiltInThePromptRow()
        {
            GameObject root = objects.NewGameObject("Dispatch Root");
            GameObject row = objects.NewGameObject("Prompts");
            row.transform.SetParent(root.transform, false);
            Set(board, "root", root);

            board.ShowFindPrompt(true, false);

            Transform built = row.transform.Find(DispatchBoard.FIND_PROMPT);
            Assert.IsNotNull(built, "built in the row");
            Assert.AreEqual("FIND PLAYERS", built.GetComponentInChildren<TMP_Text>(true).text);
            ButtonGlyph glyph = built.GetComponentInChildren<ButtonGlyph>(true);
            Assert.IsNotNull(glyph, "the button follows the device");
            Assert.AreEqual("Key_F", glyph.keyboard.name);
        }

        // The user's sketch: a large F / LB with FIND over each empty podium, only while the host isn't looking yet
        [Test]
        public void SeatFinds_HostNotLooking_OverFreeSeatsOnly()
        {
            TicketState[] states = Seated((0, "Ann", false, true));

            board.ShowFindHints(true, states);

            for (int i = 0; i < Constants.MAX_PLAYERS; i++)
            {
                Transform find = board.transform.Find(DispatchBoard.SEAT_FIND + " " + (i + 1));
                Assert.IsNotNull(find, "seat " + i);
                Assert.AreEqual(i != 0, find.gameObject.activeSelf, i == 0 ? "a taken seat shows none" : "a free seat shows it");
                ButtonGlyph glyph = find.GetComponentInChildren<ButtonGlyph>(true);
                Assert.AreEqual("Key_F", glyph.keyboard.name);
                Assert.AreEqual(new Vector2(DispatchBoard.SEAT_FIND_SIZE, DispatchBoard.SEAT_FIND_SIZE),
                    ((RectTransform)glyph.transform).sizeDelta, "bigger than the prompts' 56");
                Assert.AreEqual("HOLD FIND PLAYERS", find.GetComponentInChildren<TMP_Text>(true).text);
                Assert.AreEqual(DispatchBoard.SEAT_FIND_KEY, glyph.keyboardScale, "the F key a bit smaller than LB");
            }

            board.ShowFindHints(false, states);
            for (int i = 0; i < Constants.MAX_PLAYERS; i++)
                Assert.IsFalse(board.transform.Find(DispatchBoard.SEAT_FIND + " " + (i + 1)).gameObject.activeSelf,
                    "a client, already looking, or no room");
        }

        [Test]
        public void SeatFinds_Hidden_NothingBuilt()
        {
            board.ShowFindHints(false, Seated());

            Assert.IsNull(board.transform.Find(DispatchBoard.SEAT_FIND + " 1"));
        }

        [Test]
        public void SeatFinds_SeatTaken_ItsFindHides()
        {
            board.ShowFindHints(true, Seated());
            board.ShowFindHints(true, Seated((2, "Cy", false, false)));

            Assert.IsFalse(board.transform.Find(DispatchBoard.SEAT_FIND + " 3").gameObject.activeSelf);
            Assert.IsTrue(board.transform.Find(DispatchBoard.SEAT_FIND + " 2").gameObject.activeSelf);
        }

        // Each FIND floats above its seat as the room's camera sees it, not on the seat itself
        [Test]
        public void PlaceSeatFinds_AboveEachSeat()
        {
            Camera cam = objects.Add<Camera>();
            cam.transform.position = Vector3.zero;
            cam.transform.rotation = Quaternion.identity;
            GameObject[] room = new GameObject[2];
            for (int i = 0; i < room.Length; i++)
            {
                room[i] = objects.NewGameObject("Seat");
                room[i].transform.position = new Vector3(i * 2 - 1, -1, 10);
            }
            RectTransform area = objects.NewGameObject("Area").AddComponent<RectTransform>();
            area.sizeDelta = new Vector2(1920, 1080);
            GameObject[] finds = new GameObject[2];
            for (int i = 0; i < finds.Length; i++)
            {
                finds[i] = objects.NewGameObject("Find");
                finds[i].AddComponent<RectTransform>().SetParent(area, false);
            }

            DispatchBoard.PlaceSeatFinds(cam, room, finds);

            for (int i = 0; i < finds.Length; i++)
            {
                Vector2 seat = DispatchRules.ViewportToCanvas(cam.WorldToViewportPoint(room[i].transform.position), area.rect.size);
                Vector2 placed = ((RectTransform)finds[i].transform).anchoredPosition;
                Assert.AreEqual(seat.x, placed.x, 1f, "centred over its seat");
                Assert.Greater(placed.y, seat.y + 10, "above its seat, where a ghost sits");
            }
        }

        [Test]
        public void Ticket_Voted_ShowsWantsToStart()
        {
            TMP_Text words = seats[1].GettingReady.AddComponent<TextMeshProUGUI>();
            TicketState[] states = Seated((0, "Ann", false, false), (1, "Bo", false, false));
            states[1].Voted = true;

            board.Apply(states, true);

            Assert.IsTrue(seats[1].GettingReady.activeSelf);
            Assert.AreEqual("WANTS TO START", words.text);

            states[1].Voted = false;
            board.Apply(states, true);
            Assert.AreEqual(TicketView.GETTING_READY, words.text, "the vote taken back");
        }

        // A vote belongs to the queue: out of one (friends only) a ticket never shows it, even one still marked voted (finding #2)
        [Test]
        public void Ticket_Voted_FriendsOnly_ShowsGettingReady()
        {
            TMP_Text words = seats[1].GettingReady.AddComponent<TextMeshProUGUI>();
            TicketState[] states = Seated((0, "Ann", false, false), (1, "Bo", false, false));
            states[1].Voted = true;

            board.Apply(states, true);
            Assert.AreEqual("WANTS TO START", words.text, "in the queue");

            board.Apply(states, false);
            Assert.AreEqual(TicketView.GETTING_READY, words.text, "the queue closed: the vote no longer shows");
        }

        [Test]
        public void Ticket_Ready_ShowsStampNotVote()
        {
            TicketState[] states = Seated((0, "Ann", true, false));
            states[0].Voted = true;

            board.Apply(states);

            Assert.IsTrue(seats[0].Stamp.activeSelf);
            Assert.IsFalse(seats[0].GettingReady.activeSelf);
        }

        // In a matchmaking queue the counter counts votes to start; out of one, ready players
        [Test]
        public void ReadyLine_InQueue_ShowsVotes()
        {
            TicketState[] states = Seated((0, "Ann", false, false), (1, "Bo", false, false), (2, "Cy", false, false));
            states[2].Voted = true;

            board.Apply(states, true);
            Assert.AreEqual("1 / 3 VOTED", readyLine.text);

            board.Apply(states, false);
            Assert.AreEqual("0 / 3 READY", readyLine.text, "the queue closing changes it, the tickets the same");
        }

        // CLOCK IN says VOTE START (with the count) in a queue, and CLOCK IN again out of one
        [Test]
        public void ClockIn_InQueue_ShowsTheVotePrompt()
        {
            GameObject root = objects.NewGameObject("Dispatch Root");
            GameObject row = objects.NewGameObject("Prompts");
            row.transform.SetParent(root.transform, false);
            GameObject clockIn = objects.NewGameObject(DispatchBoard.CLOCK_IN_PROMPT);
            clockIn.transform.SetParent(row.transform, false);
            TMP_Text label = objects.Add<TextMeshProUGUI>();
            label.name = "Label";
            label.transform.SetParent(clockIn.transform, false);
            label.text = "CLOCK IN";
            Set(board, "root", root);

            board.ShowClockIn(true, false, 1, 3);
            Assert.AreEqual(MatchRules.VotePrompt(false, 1, 3), label.text);

            board.ShowClockIn(true, true, 2, 3);
            Assert.AreEqual(MatchRules.VotePrompt(true, 2, 3), label.text);

            board.ShowClockIn(false, true, 2, 3);
            Assert.AreEqual(Loc.Get("dispatch.clockin"), label.text);
        }

        [Test]
        public void ClockIn_NoPromptRow_Nothing()
        {
            Assert.DoesNotThrow(() => board.ShowClockIn(true, false, 0, 1));
        }

        // The line follows the seats taken and the nudge too, still rebuilt only when an input changes
        [Test]
        public void StatusLine_PassesSeatsAndNudge()
        {
            TMP_Text line = objects.Add<TextMeshProUGUI>();
            Set(board, "matchmakingLine", line);

            board.ShowMatchmaking(true, false, 0, 2, false);
            Assert.AreEqual(MatchRules.StatusLine(true, false, 0, 2, false), line.text);
            Assert.AreEqual(1, board.StatusBuilds);

            board.ShowMatchmaking(true, false, 0, 2, false);
            Assert.AreEqual(1, board.StatusBuilds, "nothing changed: nothing built");

            board.ShowMatchmaking(true, false, 0, 3, false);
            Assert.AreEqual(MatchRules.StatusLine(true, false, 0, 3, false), line.text, "a seat taken");
            Assert.AreEqual(2, board.StatusBuilds);

            board.ShowMatchmaking(true, false, 0, 3, true);
            Assert.AreEqual(MatchRules.StatusLine(true, false, 0, 3, true), line.text, "the nudge");
            Assert.AreEqual(3, board.StatusBuilds);
        }

        // The line is rebuilt only when filling, searching or the whole seconds shown change, so a countdown frame that
        // changes none of them allocates nothing
        [Test]
        public void Matchmaking_LineFollowsSecondFillingAndSearching_BuiltOnlyOnAChange()
        {
            TMP_Text line = objects.Add<TextMeshProUGUI>();
            Set(board, "matchmakingLine", line);

            board.ShowMatchmaking(true, false, 29.2f, 1, false);
            Assert.AreEqual("STARTS IN 30", line.text);
            Assert.AreEqual(1, board.StatusBuilds);

            board.ShowMatchmaking(true, false, 29.5f, 1, false); // 30 is the ceiling of all three
            board.ShowMatchmaking(true, false, 29.01f, 1, false);
            Assert.AreEqual(1, board.StatusBuilds, "the same second builds nothing");

            board.ShowMatchmaking(true, false, 28.9f, 1, false);
            Assert.AreEqual("STARTS IN 29", line.text, "the next second updates it");
            Assert.AreEqual(2, board.StatusBuilds);

            board.ShowMatchmaking(false, false, 28.9f, 1, false);
            Assert.AreEqual(MatchRules.FRIENDS_ONLY, line.text, "filling changes it");

            board.ShowMatchmaking(false, true, 28.9f, 1, false);
            Assert.AreEqual(MatchRules.StatusLine(false, true, 0, 0, false), line.text, "searching changes it");

            Reflect.Invoke(board, "SetShowing", false);
            board.ShowMatchmaking(false, true, 28.9f, 1, false);
            Assert.AreEqual(5, board.StatusBuilds, "a re-shown board sets it again");
        }

        // The room's camera films the podiums while the board is up, and is off otherwise (the menu's own camera again)
        [Test]
        public void RoomCamera_OnWithTheBoard_OffWithout()
        {
            GameObject room = objects.NewGameObject("Room Camera");
            room.SetActive(false);
            Set(board, "roomCamera", room);

            Reflect.Invoke(board, "SetShowing", true);
            Assert.IsTrue(room.activeSelf, "on with the board");

            Reflect.Invoke(board, "SetShowing", false);
            Assert.IsFalse(room.activeSelf, "off with it");
        }

        [Test]
        public void RoomCamera_NoneWired_Nothing()
        {
            Assert.DoesNotThrow(() => Reflect.Invoke(board, "SetShowing", true));
        }

        [Test]
        public void TicketView_FlashWithoutAnAnimator_JustCounts()
        {
            Assert.DoesNotThrow(() => seats[0].View.Flash());
            Assert.AreEqual(1, seats[0].View.FlashCount);
        }
    }
}
