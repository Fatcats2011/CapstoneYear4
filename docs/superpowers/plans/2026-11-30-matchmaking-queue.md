# Matchmaking Queue Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** F / LB puts a player in a matchmaking queue; a lobby of 4, or a passed start vote, runs a 1-minute countdown to the match; players can customize the whole time.

**Architecture:** Builds on today's Find/Fill (spec approach A). An open (Fill) lobby is the queue. `AutoStartClock` stops counting from "2 machines seated" and counts from "4 seats taken, or a majority voted". The vote is a new per-seat flag on `OnlinePlayer`, separate from Ready: Ready stays the last 3-second step the host forces when the countdown ends. Clients learn they're in a matchmaking lobby, and when someone last arrived, from two new `OnlineMatch` network variables.

**Tech Stack:** Unity 2022.3.62f3, C#, Netcode for GameObjects, Steamworks lobbies, NUnit EditMode tests.

**Spec:** `docs/superpowers/specs/2026-11-30-matchmaking-queue-design.md`

## Global Constraints

- Full lobby = `Constants.MAX_PLAYERS` (4) seats taken.
- Countdown: `MatchRules.AUTO_START` = 60 s (unchanged constant).
- Nudge after `MatchRules.NUDGE_AFTER` = 120 s with no new machine; resets on every machine's first seat.
- Vote passes when seats taken ≥ 2 and votes × 2 > seats taken (2/2, 2/3, 3/4).
- Friends-only lobbies, local play and bot play behave exactly as today (Clock In, no automatic start).
- Only the host changes the mode (M, Match Rules): unchanged.
- Added UI stays small: the nudge lives in the existing status line, not a new panel.
- Strings go in `tools/strings_en.py`, then `python tools/strings.py`; diff `strings.csv` by key afterwards (hand-added keys get dropped).
- New files under `Assets/` get a `.meta` via `bash tools/newmeta.sh <path>`.
- Tests run only through `bash tools/run-tests.sh [filter]`.
- Branch `steam-phase1a`; never check out `main` in the real folder.

## Review Focus

1. **A vote dropping below majority mid-countdown** (a voter leaves or unvotes): the countdown stops and the line goes back to looking. Test: Task 2 `Vote_LostMidCount_Stops`.
2. **A 4th player arriving during a vote countdown:** the countdown keeps its time (no restart); the 4th seat sits down not ready and the existing forced-ready path still readies them. Test: Task 2 `FourthArrives_DuringVoteCount_KeepsTime`.
3. **The forced ready at countdown end must not toggle a vote:** `ReadyAsA` goes through South, which now means "vote" in a queue lobby. Test: Task 4 `South_InQueue_Voted_IsNoneNotUnvote` plus Task 3 routing `ReadyAsA` to `PlayerReady` directly.
4. **Customizing open when the match starts:** the sliders must close cleanly when the forced ready lands. Covered by `ReadyAsA` → `CloseAndReady` behaviour kept in Task 3.
5. **Lone player votes:** never starts (needs 2 seats). Test: Task 1 `VotePassed_OneSeat_False`.

---

### Task 1: Queue rules and copy (`MatchRules`)

**Files:**
- Modify: `Assets/Scripts/Online/MatchRules.cs`
- Modify: `tools/strings_en.py` (then regenerate `Assets/Resources/Localization/strings.csv`)
- Test: `Assets/Tests/Editor/MatchRulesTests.cs`

**Interfaces:**
- Produces:
  - `public const double NUDGE_AFTER = 120.0;`
  - `public static bool VotePassed(int votes, int seatsTaken)`
  - `public static bool QueueCounting(int seatsTaken, int votes)`: `seatsTaken >= Constants.MAX_PLAYERS || VotePassed(votes, seatsTaken)`
  - `public static bool ShowNudge(double lastArrivalAt, double now, bool counting)`: false when counting or `lastArrivalAt == 0`; true when `now - lastArrivalAt >= NUDGE_AFTER`
  - `public static string StatusLine(bool filling, bool searching, float autoStartRemaining, int seatsTaken, bool nudge)` replaces the 3-arg overload (update its callers)
  - `public static string FindPrompt(bool looking)`: `STOP LOOKING` when looking, else `FIND PLAYERS`
  - `public static string VotePrompt(bool voted, int votes, int seatsTaken)`: `VOTE START {votes}/{seats}` or `UNVOTE {votes}/{seats}`
- Remove: `FillPrompt`, `FIND_REFUSED` and its string key (Task 5 drops the refusal).

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void VotePassed_OneSeat_False() => Assert.IsFalse(MatchRules.VotePassed(1, 1));
[Test] public void VotePassed_TwoOfTwo_True() => Assert.IsTrue(MatchRules.VotePassed(2, 2));
[Test] public void VotePassed_OneOfTwo_False() => Assert.IsFalse(MatchRules.VotePassed(1, 2));
[Test] public void VotePassed_TwoOfThree_True() => Assert.IsTrue(MatchRules.VotePassed(2, 3));
[Test] public void VotePassed_TwoOfFour_False() => Assert.IsFalse(MatchRules.VotePassed(2, 4));
[Test] public void QueueCounting_FullLobby_NoVotes_True() => Assert.IsTrue(MatchRules.QueueCounting(4, 0));
[Test] public void QueueCounting_ThreeSeats_OneVote_False() => Assert.IsFalse(MatchRules.QueueCounting(3, 1));
[Test] public void ShowNudge_After120s_True() => Assert.IsTrue(MatchRules.ShowNudge(10, 130, false));
[Test] public void ShowNudge_Before120s_False() => Assert.IsFalse(MatchRules.ShowNudge(10, 129.9, false));
[Test] public void ShowNudge_WhileCounting_False() => Assert.IsFalse(MatchRules.ShowNudge(10, 500, true));
[Test] public void ShowNudge_NoArrival_False() => Assert.IsFalse(MatchRules.ShowNudge(0, 500, false));
[Test] public void StatusLine_Filling_ShowsSeats() => Assert.AreEqual("LOOKING FOR PLAYERS · 2/4", MatchRules.StatusLine(true, false, 0, 2, false));
[Test] public void StatusLine_Counting_ShowsStartsIn() => Assert.AreEqual("STARTS IN 45", MatchRules.StatusLine(true, false, 44.2f, 3, false));
[Test] public void StatusLine_Nudge() => Assert.AreEqual("NOBODY NEW FOR A WHILE · VOTE TO START", MatchRules.StatusLine(true, false, 0, 2, true));
[Test] public void VotePrompt_NotVoted() => Assert.AreEqual("VOTE START 1/3", MatchRules.VotePrompt(false, 1, 3));
```

Update the existing `StatusLine`/`FillPrompt` tests in the file to the new signatures and copy, or delete them.

- [ ] **Step 2: Run and see them fail**

Run: `bash tools/run-tests.sh MatchRulesTests`
Expected: `NO RESULTS` with `error CS0117` for the missing members.

- [ ] **Step 3: Implement the members above in `MatchRules.cs`, and add the strings**

Keys in `tools/strings_en.py` (key, note, English):
- `matchmaking.looking`, `{0} = seats taken`, `LOOKING FOR PLAYERS · {0}/4`
- `matchmaking.startsin`: change the English to `STARTS IN {0}`
- `matchmaking.nudge`, `Shown after 2 minutes with nobody new`, `NOBODY NEW FOR A WHILE · VOTE TO START`
- `matchmaking.findplayers`, `Prompt`, `FIND PLAYERS`
- `matchmaking.stoplooking`, `Prompt`, `STOP LOOKING`
- `matchmaking.vote`, `{0} votes, {1} seats`, `VOTE START {0}/{1}`
- `matchmaking.unvote`, `{0} votes, {1} seats`, `UNVOTE {0}/{1}`
- `dispatch.voted`, `Ticket: this player voted to start`, `WANTS TO START`
- remove `matchmaking.findrefused`

`StatusLine` order: searching → `SEARCHING`; not filling → `FRIENDS_ONLY`; remaining > 0 → starts-in; nudge → nudge; else looking with seats. Run `python tools/strings.py` and diff `strings.csv` by key (only the keys above changed).

- [ ] **Step 4: Run the tests and see them pass**

Run: `bash tools/run-tests.sh MatchRulesTests`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Online/MatchRules.cs Assets/Tests/Editor/MatchRulesTests.cs tools/strings_en.py Assets/Resources/Localization/strings.csv
git commit -m "Matchmaking queue: vote, nudge and status rules"
```

---

### Task 2: Countdown from a full lobby or a passed vote (`AutoStartClock`)

**Files:**
- Modify: `Assets/Scripts/Online/AutoStartClock.cs`
- Test: `Assets/Tests/Editor/AutoStartClockTests.cs` (rewrite the cases built on "2 machines restart the count")

**Interfaces:**
- Consumes: `MatchRules.QueueCounting`, `MatchRules.AutoStartAt`
- Produces:
  - `public void Seated(ulong machine, double now)`: a machine's first seat in the session sets `LastArrivalAt = now`. It no longer moves the countdown.
  - `public double LastArrivalAt { get; }` (0 = nobody yet)
  - `public double StartAt(bool open, int seatsTaken, int votes, double now)`: 0 unless `open && QueueCounting(seatsTaken, votes)`. While that holds, it returns `AutoStartAt(t)`, where `t` is when it first became true. Dropping to false resets it, so the next pass counts from then.
  - `Reset()` also clears `LastArrivalAt`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void ThreeSeats_NoVotes_NoStart()        => Assert.AreEqual(0, new AutoStartClock().StartAt(true, 3, 0, 10));
[Test] public void FourSeats_StartsSixtyAfter()         { var c = new AutoStartClock(); Assert.AreEqual(70, c.StartAt(true, 4, 0, 10)); Assert.AreEqual(70, c.StartAt(true, 4, 0, 30)); }
[Test] public void VotePassed_StartsSixtyAfter()        => Assert.AreEqual(65, new AutoStartClock().StartAt(true, 2, 2, 5));
[Test] public void Closed_NoStart()                     => Assert.AreEqual(0, new AutoStartClock().StartAt(false, 4, 0, 10));
[Test] public void Vote_LostMidCount_Stops()            { var c = new AutoStartClock(); c.StartAt(true, 3, 2, 0); Assert.AreEqual(0, c.StartAt(true, 3, 1, 20)); Assert.AreEqual(90, c.StartAt(true, 3, 2, 30)); }
[Test] public void FourthArrives_DuringVoteCount_KeepsTime() { var c = new AutoStartClock(); c.StartAt(true, 3, 2, 0); c.Seated(9, 20); Assert.AreEqual(60, c.StartAt(true, 4, 2, 20)); }
[Test] public void Seated_FirstSeatOnly_SetsLastArrival() { var c = new AutoStartClock(); c.Seated(1, 5); c.Seated(1, 50); Assert.AreEqual(5, c.LastArrivalAt); c.Seated(2, 60); Assert.AreEqual(60, c.LastArrivalAt); }
[Test] public void Reset_ClearsLastArrival()            { var c = new AutoStartClock(); c.Seated(1, 5); c.Reset(); Assert.AreEqual(0, c.LastArrivalAt); }
```

- [ ] **Step 2: Run and see them fail**

Run: `bash tools/run-tests.sh AutoStartClockTests` → compile errors on the new `StartAt` signature.

- [ ] **Step 3: Rewrite `AutoStartClock` to the interface above, and update its summary comment**

- [ ] **Step 4: Run the tests and see them pass**

Run: `bash tools/run-tests.sh AutoStartClockTests` → all pass (`OnlineGame` won't compile until Task 3; if the runner needs a clean compile, do Task 3 Step 3 first).

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Online/AutoStartClock.cs Assets/Tests/Editor/AutoStartClockTests.cs
git commit -m "Matchmaking queue: count down from a full lobby or a passed vote"
```

---

### Task 3: Shared vote and queue state (`OnlinePlayer`, `OnlineMatch`, `OnlineGame`)

**Files:**
- Modify: `Assets/Scripts/Online/OnlinePlayer.cs`
- Modify: `Assets/Scripts/Online/OnlineMatch.cs`
- Modify: `Assets/Scripts/Online/OnlineGame.cs` (`AutoStart`, `Filling`, `MachinesSeated` ~lines 593-700; the remote-ready refresh ~line 877)
- Modify: `Assets/Scripts/Menu/MenuInteractions.cs` (`ReadyAsA`)
- Test: `Assets/Tests/Editor/OnlineGameNetworkTests.cs`, `Assets/Tests/Editor/OnlinePlayersNetworkTests.cs`

**Interfaces:**
- Consumes: `AutoStartClock.StartAt(open, seatsTaken, votes, now)`, `AutoStartClock.LastArrivalAt`
- Produces:
  - `OnlinePlayer`: `NetworkVariable<bool> voted` (owner write); `public bool Voted { get; }`; `public void ShareVote(bool on)` (owner only, change only).
  - `OnlineMatch`: `NetworkVariable<bool> queue`, `NetworkVariable<double> lastArrivalAt`; `public bool Queue { get; }`, `public double LastArrivalAt { get; }`; `public void SetQueue(bool on, double lastArrival)` (server only, writes on change).
  - `OnlineGame`:
    - `public bool InQueue`: `match != null && session.IsRunning && match.Queue`
    - `public int SeatsTaken`
    - `public int Votes`: seated players with `Voted`
    - `public bool ShowNudge`: `MatchRules.ShowNudge(match.LastArrivalAt, ServerTime, AutoStartSet)`
  - `MenuInteractions`: `public bool Voted { get; private set; }` (this seat's vote, cleared on leaving the seat and on session end); `ToggleVote()` calls `OnlinePlayer.ShareVote`.

- [ ] **Step 1: Write the failing network tests** (use the existing host + client fixtures in these files)
  - `Queue_OpenLobby_ClientSeesQueueTrue`: host `SetFill(true)`, then client `Match.Queue == true`; friends-only → false.
  - `Vote_ClientVotes_HostCountsOne`: client `ShareVote(true)` → host `OnlineGame.Votes == 1`.
  - `TwoSeats_BothVote_AutoStartSet`: both vote in an open lobby → `AutoStartSet` on both machines, remaining ≈ 60.
  - `TwoSeats_NoVotes_NoAutoStart`: open lobby, 2 machines, no votes, 70 s of server time → `AutoStartAt == 0` (the old 2-machine start is gone).
  - `CountdownEnds_ForcesReady_NotVote`: after `at + FORCE_GRACE`, every seat is Ready and every `Voted` is unchanged.
  - `LastArrival_SharedToClient`: the client's first seat → the client's `Match.LastArrivalAt` equals the host's clock value.

- [ ] **Step 2: Run and see them fail**

Run: `bash tools/run-tests.sh OnlineGameNetworkTests` → compile errors.

- [ ] **Step 3: Implement**
  - `OnlineGame.AutoStart`: `autoStartClock.StartAt(inPlayerSelect && Filling(), SeatsTaken, Votes, now)`, then `match.SetQueue(Filling(), autoStartClock.LastArrivalAt)` each host frame. Leave the `FORCE_GRACE` ready-up and `SeatWaitingPlayers` as they are.
  - Votes clear on all machines when the session leaves player select for a match, so a rematch starts unvoted.
  - `MenuInteractions.ReadyAsA`: close the sliders if open (`dispatchMenu.Reset()` + `RefreshDispatchSliders()`), then call `PlayerReady(true)` directly instead of `PlayerReadyButton`, so the forced ready never passes through South's vote rule.

- [ ] **Step 4: Run the tests and see them pass**

Run: `bash tools/run-tests.sh "OnlineGameNetworkTests|OnlinePlayersNetworkTests|AutoStartClockTests"` → all pass.

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Online/OnlinePlayer.cs Assets/Scripts/Online/OnlineMatch.cs Assets/Scripts/Online/OnlineGame.cs Assets/Scripts/Menu/MenuInteractions.cs Assets/Tests/Editor/OnlineGameNetworkTests.cs Assets/Tests/Editor/OnlinePlayersNetworkTests.cs
git commit -m "Matchmaking queue: share votes and queue state"
```

---

### Task 4: Dispatch buttons (`DispatchMenu`, `MenuInteractions`)

**Files:**
- Modify: `Assets/Scripts/Menu/DispatchMenu.cs`
- Modify: `Assets/Scripts/Menu/MenuInteractions.cs` (`PlayerCustomize`, `FindMatchButton`, `FillButton`, `PlayerReadyButton`, `PlayerUnreadyDespawnButton`)
- Test: `Assets/Tests/Editor/DispatchMenuTests.cs`

**Interfaces:**
- Consumes: `OnlineGame.InQueue`, `MenuInteractions.Voted`
- Produces:
  - `DispatchAction` gains `Vote`, `Unvote`, `StopLooking`; `Fill` is removed.
  - `public DispatchAction Press(DispatchButton button, bool readied, bool searching = false, bool queue = false, bool voted = false)`
- Rules when `queue` (an open lobby) or `searching`:
  - **South:** `Vote` when not voted, `Unvote` when voted. The sliders stay open. `None` when `readied` (the forced ready has landed).
  - **West:** opens or closes the sliders whatever the vote. It is blocked only when `readied`.
  - **LeftShoulder:** `StopLooking` while searching or in a queue, even with the sliders open. Otherwise `Find`, also with the sliders open.
  - **RightShoulder:** `None`. Fill is gone as its own control.
  - **East:** `CancelFind` while searching, as today; then close the sliders; then `Leave` (leaving the queue). `Unvote` is not on B.
- Rules outside a queue: unchanged from today.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void South_InQueue_Votes()                    => Assert.AreEqual(DispatchAction.Vote,   new DispatchMenu().Press(DispatchButton.South, false, false, true, false));
[Test] public void South_InQueue_Voted_Unvotes()            => Assert.AreEqual(DispatchAction.Unvote, new DispatchMenu().Press(DispatchButton.South, false, false, true, true));
[Test] public void South_InQueue_Voted_IsNoneNotUnvote()    => Assert.AreEqual(DispatchAction.None,   new DispatchMenu().Press(DispatchButton.South, true,  false, true, true));
[Test] public void South_InQueue_SlidersOpen_StayOpen()     { var m = new DispatchMenu(); m.Press(DispatchButton.West, false, false, true); m.Press(DispatchButton.South, false, false, true); Assert.IsTrue(m.Open); }
[Test] public void West_Voted_StillOpensSliders()           => Assert.AreEqual(DispatchAction.OpenSliders, new DispatchMenu().Press(DispatchButton.West, false, false, true, true));
[Test] public void LeftShoulder_Searching_SlidersOpen_Stops() { var m = new DispatchMenu(); m.Press(DispatchButton.West, false); Assert.AreEqual(DispatchAction.StopLooking, m.Press(DispatchButton.LeftShoulder, false, true)); }
[Test] public void LeftShoulder_SlidersOpen_Finds()         { var m = new DispatchMenu(); m.Press(DispatchButton.West, false); Assert.AreEqual(DispatchAction.Find, m.Press(DispatchButton.LeftShoulder, false)); }
[Test] public void RightShoulder_DoesNothing()              => Assert.AreEqual(DispatchAction.None, new DispatchMenu().Press(DispatchButton.RightShoulder, false));
[Test] public void South_FriendsOnly_StillReadies()         => Assert.AreEqual(DispatchAction.Ready, new DispatchMenu().Press(DispatchButton.South, false));
```

- [ ] **Step 2: Run and see them fail**

Run: `bash tools/run-tests.sh DispatchMenuTests`

- [ ] **Step 3: Implement `Press` and wire `MenuInteractions`**
  - South `Vote`/`Unvote` → `ToggleVote()` plus the enter/back sound.
  - LeftShoulder `StopLooking` → `play.Match.Cancel()` then `play.Lobby.SetFill(false)` (host); a client's `StopLooking` does nothing. `Find` → `play.Match.Find()`.
  - Delete `FillButton` and its input binding (check the controls asset/`KeyboardControls` for the R/RB binding).

- [ ] **Step 4: Run the tests and see them pass**

Run: `bash tools/run-tests.sh DispatchMenuTests` → all pass.

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Menu/DispatchMenu.cs Assets/Scripts/Menu/MenuInteractions.cs Assets/Tests/Editor/DispatchMenuTests.cs
git commit -m "Matchmaking queue: vote, customize and stop looking from Dispatch"
```

---

### Task 5: F with friends queues the party (`Matchmaker`)

**Files:**
- Modify: `Assets/Scripts/Online/Matchmaker.cs` (`Find`, the class summary)
- Test: `Assets/Tests/Editor/MatchmakerTests.cs`

**Interfaces:**
- Produces: `Find()` with others in the lobby calls `lobby.SetFill(true)` and returns true, with no search and no notice. It's already filling → returns false. All other paths are unchanged.

- [ ] **Step 1: Write the failing tests**
  - `Find_WithFriends_OpensLobby_NoSearch`: fake `otherMachines = 1`, `Find()` → true, `lobby.Filling`, the fake service's search count is 0, and no `Notice`.
  - Replace the existing `Find_WithOthers_Refused` test.

- [ ] **Step 2: Run and see them fail** → `bash tools/run-tests.sh MatchmakerTests`

- [ ] **Step 3: Implement**

- [ ] **Step 4: Run and see them pass** → `bash tools/run-tests.sh MatchmakerTests`

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Online/Matchmaker.cs Assets/Tests/Editor/MatchmakerTests.cs
git commit -m "Matchmaking queue: F with friends opens the lobby to strangers"
```

---

### Task 6: Dispatch screen (`DispatchBoard`, `TicketView`, `DispatchRules`)

**Files:**
- Modify: `Assets/Scripts/UI/Dispatch/DispatchBoard.cs` (the `fillPrompt` becomes the Find prompt; ready-line/prompt relabel; status line inputs)
- Modify: `Assets/Scripts/UI/Dispatch/TicketView.cs`, `TicketState` (+ `Voted`)
- Modify: `Assets/Scripts/Editor/DispatchLobbyBuilder.cs` (an F/LB button glyph under `HIRING…` on empty tickets; the Find prompt in the bottom row before `MATCH RULES`)
- Test: `Assets/Tests/Editor/DispatchBoardTests.cs`, `Assets/Tests/Editor/DispatchLobbyBuilderTests.cs`

**Interfaces:**
- Consumes: `MatchRules.StatusLine(…, seatsTaken, nudge)`, `MatchRules.FindPrompt`, `MatchRules.VotePrompt`, `OnlineGame.InQueue/SeatsTaken/Votes/ShowNudge`, `Matchmaker.Searching`, `MenuInteractions.Voted`
- Produces:
  - `internal void ShowFindPrompt(bool shown, bool looking)`: replaces `ShowFillPrompt`. It's shown on the host only, and in friends-only lobbies too, since F there starts looking.
  - The Clock In prompt label reads `MatchRules.VotePrompt(...)` while `InQueue`, and `CLOCK IN` otherwise.
  - `TicketState.Voted`: a ticket that is taken, voted and not ready shows `WANTS TO START` in place of `GETTING READY…`.
  - `DispatchRules.ReadyLine` (top right "0 / 1 READY") shows `{votes} / {seats} VOTED` while `InQueue`.
  - Empty tickets show the F/LB glyph under `HIRING…` only when this machine is the host and not yet looking.

- [ ] **Step 1: Write the failing tests**
  - `FindPrompt_Host_NotLooking_FindPlayers`, `FindPrompt_Client_Hidden`, `FindPrompt_Looking_StopLooking`
  - `Ticket_Voted_ShowsWantsToStart`, `Ticket_Ready_ShowsStampNotVote`
  - `ReadyLine_InQueue_ShowsVotes`: `"1 / 3 VOTED"`
  - `StatusLine_PassesSeatsAndNudge` (the board's cached rebuild also changes when seats or nudge change)
  - Builder: `EmptyTicket_HasFindGlyph`, `PromptRow_HasFindPrompt`

- [ ] **Step 2: Run and see them fail** → `bash tools/run-tests.sh "DispatchBoardTests|DispatchLobbyBuilderTests"`

- [ ] **Step 3: Implement.** Rebuild the scene with the builder's menu item, and keep the glyph and the labels at the existing prompt sizes (56/36).

- [ ] **Step 4: Run and see them pass**, then run the full suite: `bash tools/run-tests.sh`. Compare it against the known failure `PlayerPrefabTests.Avatar_HoldsNothingOfTheLocalView` (not this work).

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/UI/Dispatch Assets/Scripts/Editor/DispatchLobbyBuilder.cs Assets/Tests/Editor/DispatchBoardTests.cs Assets/Tests/Editor/DispatchLobbyBuilderTests.cs Assets/Scenes
git commit -m "Matchmaking queue: Dispatch prompts, votes on tickets, status line"
```

---

### Task 7: Documents and the playtest checklist

**Files:**
- Modify: `docs/online.md` (the "Matchmaking" section: Find/queue, vote, nudge, countdown; remove Fill; rewrite the manual check)
- Modify: `docs/design/DoA GDD.docx` (rules, controls, Dispatch UI; Revision History + minor version bump on the cover)
- Modify: `docs/design/DoA TDD.docx` (`AutoStartClock`, `OnlineMatch`/`OnlinePlayer` vars, `DispatchMenu` actions; Revision History + bump)
- Modify: `EDITOR-TODO.md` (new `16s. Matchmaking queue` playtest: two PCs + one split-screen PC)

- [ ] **Step 1:** Edit both `.docx` files with the docx skill. Keep the styles, and keep the table of contents in step with any heading. The GDD holds no class names, and the TDD holds no design rationale.
- [ ] **Step 2:** In `EDITOR-TODO.md`, add the playtest:
  - F on A → `LOOKING FOR PLAYERS · 1/4`.
  - F on B → B joins A.
  - Both vote → `STARTS IN 60` → the match starts.
  - Customize during the countdown.
  - Unvote mid-count → it stops.
  - Wait 2 min → the nudge.
  - Friends lobby + F → the party queues.
- [ ] **Step 3: Commit**

```bash
git add docs/online.md "docs/design/DoA GDD.docx" "docs/design/DoA TDD.docx" EDITOR-TODO.md docs/superpowers
git commit -m "Matchmaking queue: docs and playtest checklist"
```
