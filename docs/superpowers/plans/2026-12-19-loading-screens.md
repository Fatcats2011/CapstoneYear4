# Loading Screens Overhaul Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the two painted loading pictures with live screens that show the mode, its rules, the modifiers, a controls picture, the players and mode tips, readable in all 16 languages.

**Architecture:** The screens are built in code on the existing `Loading Screen World Canvas` (a world-space canvas under the `Scene Manager` object, filmed to `Tutorial.renderTexture` and shown through the dissolve material), so the wipe, the ready press and the online hold keep working. The old picture and leaderboard objects on that canvas are hidden at runtime, not deleted: no prefab or scene is edited. Every decision (what the page says, which tip, which controls picture, when the screen may close, whether text fits) lives in a pure static rules class with EditMode tests; `LoadingScreenView` only draws what those classes return.

**Tech Stack:** Unity 2022.3, C#, TextMeshPro, NUnit EditMode tests in `Assets/Tests/Editor` (namespace `DoA.Tests`), Python + Pillow for art and strings tools.

**Spec:** `docs/superpowers/specs/2026-12-19-loading-screens-design.md`. Read it first; this plan argues from it.

## Global Constraints

- Do not commit. Ryan commits when he asks for it. Other sessions may be editing this folder: touch only the files a task names.
- Do not edit any `.prefab` or `.unity` file. The Unity editor may be open; new `.cs.meta` files appear when it imports.
- Run tests with `bash tools/run-tests.sh <ClassName>`; quick compile check `python tools/compile-check.py` (ends in `COMPILES`). One test run at a time: there is one test mirror.
- Every word on screen comes from `Loc.Get` / `LocalizedText.On`. Keys go in `tools/strings_en.py` (key, translator note, English), translations in `tools/strings_tr.py`, then `python tools/strings.py`. Never hand-edit `strings.csv`.
- English lines are stored in capitals; code never upper-cases a localized line.
- Wording rules (spec, "Wording that translates"): plain words, the game's existing terms, one whole sentence per key, numbers and buttons as `{0}` slots, tile lines of eight English words or fewer.
- Truth: a line is checked against the code before it ships. `rules.desc.*` and `mode.start.*` in `tools/strings_en.py`, `GoldRushRules`, `TimedModeRules` and `StealValueRules` are the reference.
- The golden screen never shows the golden order's top value, who can still win, or a gap to first.
- No new sounds.
- `Comfort.ReduceMotion` on: fades only, nothing slides or pops.
- Fixed numbers: tips change every 4 s; online minimum on screen 8 s; local ready prompt no sooner than 2 s after the screen has covered; controls picture switches every 8 s (4 s online on a machine with both devices); no tip list shorter than 3.

## Review Focus

1. **A client loads before the match starts.** `HouseRules.Playing` is stale on a client during the first load. The pre-match page must read the host's shared rules, or it shows the last match's mode. Test in Task 1 (`LoadingRules`).
2. **A player leaves or a pad is unplugged while the screen is up.** The strip must drop or keep the card without an exception, and the ready count must still be reachable. Test in Task 7.
3. **A mode with every optional tip filtered out** (steals off, golden off). The list must still have 3 tips. Test in Task 1.
4. **A very long or all-symbol Steam name.** It shrinks, then ends in "…", and never overlaps the money. Test in Task 8.
5. **The host's 8 s floor when a machine drops mid-load.** `MachineLeft` must not show the match early, and must not strand it either. Test in Task 4.

---

### Task 1: What the page says (`LoadingContent`, `LoadingRules`) and its English strings

**Files:**
- Create: `Assets/Scripts/UI/Loading/LoadingContent.cs`
- Create: `Assets/Scripts/UI/Loading/LoadingRules.cs`
- Modify: `tools/strings_en.py` (new keys), then run `python tools/strings.py`
- Test: `Assets/Tests/Editor/LoadingContentTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public readonly struct LoadingLine { public readonly string Key; public readonly object[] Args; }
  public sealed class LoadingPage {
      public string TitleKey;            // "rules.mode.x" or "rules.golden"
      public LoadingLine Win;            // empty Key on the golden page
      public LoadingLine[] Tiles;        // exactly 3, or 0 on a leaderboard-only page
      public List<string> Badges;        // HouseRules.Modifiers, already localized
      public LoadingLine[] Tips;         // at least 3
      public bool LeaderboardOnly;       // golden load with no golden round
  }
  public static class LoadingContent {
      public const int MIN_TIPS = 3;
      public static LoadingPage PreMatch(HouseRules rules);
      public static LoadingPage Golden(HouseRules rules);
      public static readonly string[] GeneralTips; // keys used to top a short list up
  }
  public static class LoadingRules {
      /// The rules the match about to load plays by: a client reads the host's shared rules
      public static HouseRules ForPreMatch(bool isClient, int? sharedPacked, HouseRules current, bool publicLobby);
  }
  ```
- Key names: `loading.win.<mode>`, `loading.tile.<mode>.1..3`, `loading.tile.standard.nosteals`, `loading.tip.<mode>.<n>`, `loading.tip.general.<n>`, `loading.golden.tile.1..3`, `loading.tip.golden.<n>`, `loading.tip.prefix` ("TIP"), `loading.ready.count` ("{0} / {1}"), `loading.cpu` (reuse an existing bots word if one fits), `loading.keyboard`. `<mode>` is `mode.ToString().ToLowerInvariant()`, as `GameModes.Key` does.

- [ ] **Step 1: Truth-check the spec's draft lines.** For each tile and tip in the spec's tables, find the code that makes it true (file and constant) and write the list as a comment block at the top of `LoadingContent.cs`. Reword or drop any line that is not true; a number in a line comes from its constant as `{0}` (`GoldRushRules.RUSH_HOUR_SECONDS`). Use the corrected tables in the spec as the starting text.
- [ ] **Step 2: Write the failing tests**
  ```csharp
  [Test] public void PreMatch_EveryPlayableMode_HasAWinLineThreeTilesAndThreeTips() {
      foreach (GameMode mode in GameModes.Playable) {
          LoadingPage page = LoadingContent.PreMatch(new HouseRules(MatchLength.Normal, true, true, mode: mode));
          Assert.AreEqual(GameModes.Key(mode), page.TitleKey);
          Assert.IsNotEmpty(page.Win.Key);
          Assert.AreEqual(3, page.Tiles.Length);
          Assert.GreaterOrEqual(page.Tips.Length, LoadingContent.MIN_TIPS);
      }
  }
  [Test] public void PreMatch_StandardWithStealsOff_SaysNothingAboutStealing() // no Tiles or Tips key contains "steal"; tile 3 is loading.tile.standard.nosteals; still >= 3 tips
  [Test] public void PreMatch_GoldRush_FillsTheRushHourSeconds() // the steal tile's Args[0] equals (int)GoldRushRules.RUSH_HOUR_SECONDS
  [Test] public void PreMatch_Normal_HasNoBadges() // HouseRules.Normal -> Badges.Count == 0
  [Test] public void PreMatch_ChangedRules_BadgesAreTheLobbyCardsModifiers() // equals rules.Modifiers
  [Test] public void Golden_WithGoldenOn_HasThreeTilesAndGoldenTips() // TitleKey "rules.golden", Win.Key empty
  [Test] public void Golden_WithGoldenOff_IsLeaderboardOnly() // Tiles.Length == 0, LeaderboardOnly
  [Test] public void EveryKeyThePagesUse_IsInTheStrings() // Loc.Get(key) != key for every key of every mode's pages and GeneralTips
  [Test] public void ForPreMatch_AClient_PlaysTheHostsSharedRules() // isClient, sharedPacked = goldRush.Pack(), current = Normal -> Mode GoldRush
  [Test] public void ForPreMatch_AClientWithNothingSharedYet_FallsBackToCurrent()
  [Test] public void ForPreMatch_APublicLobby_IsNormal()
  ```
- [ ] **Step 3: Run** `bash tools/run-tests.sh LoadingContentTests`. Expected: fails to compile (types missing).
- [ ] **Step 4: Add the English keys** to `tools/strings_en.py` with a translator note on each (say what the line is, where it shows, and "plain words, no slang"), run `python tools/strings.py`.
- [ ] **Step 5: Implement** both classes. Tips whose subject is off in `rules` are left out (steal tips need `rules.StealsOn`); a list under `MIN_TIPS` is topped up from `GeneralTips`. `ForPreMatch` mirrors `ModeLobbyCard.Rules()` (`Assets/Scripts/UI/ModeLobbyCard.cs:81`).
- [ ] **Step 6: Run** `bash tools/run-tests.sh "LoadingContentTests|LocalizedTextTests|StringsCsvTests"`. Expected: PASS.

### Task 2: Tip order (`TipCycle`)

**Files:**
- Create: `Assets/Scripts/UI/Loading/TipCycle.cs`
- Test: `Assets/Tests/Editor/TipCycleTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class TipCycle {
      public const float SECONDS = 4f;
      public TipCycle(int count, System.Random random);
      public int Current { get; }
      /// Advances by time passed; true when Current changed
      public bool Tick(float deltaSeconds);
  }
  ```

- [ ] **Step 1: Write the failing tests**
  ```csharp
  [Test] public void Tick_ChangesTheTip_EveryFourSeconds() // 3.9 s: false; 0.2 s more: true
  [Test] public void ALongWait_ShowsEveryTipOnce_BeforeAnyRepeats() // count 5: the first 5 Currents are 5 different indexes
  [Test] public void ANewPass_NeverStartsOnTheTipJustShown() // across the wrap, consecutive Currents differ (count >= 2)
  [Test] public void OneTip_NeverChanges() // count 1: Tick(100f) is false
  [Test] public void ABigDelta_MovesOnlyOneTip() // Tick(30f) changes Current once (a frame hitch doesn't skip tips)
  ```
- [ ] **Step 2: Run** `bash tools/run-tests.sh TipCycleTests`. Expected: compile failure.
- [ ] **Step 3: Implement** (shuffled order, reshuffled each pass).
- [ ] **Step 4: Run** again. Expected: PASS.

### Task 3: Which controls picture (`ControlsPictureRules`)

**Files:**
- Create: `Assets/Scripts/UI/Loading/ControlsPictureRules.cs`
- Test: `Assets/Tests/Editor/ControlsPictureRulesTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum ControlsDevice { Controller, Keyboard }
  public static class ControlsPictureRules {
      public const float SWITCH_SECONDS = 8f, SWITCH_SECONDS_ONLINE = 4f;
      /// The devices in use on this machine (control scheme names of its local human players), controller first
      public static List<ControlsDevice> Devices(IEnumerable<string> localSchemes);
      /// The picture showing after `seconds` on screen
      public static ControlsDevice Showing(List<ControlsDevice> devices, float seconds, bool online);
      /// The seat (0-based) whose own bindings the picture shows, or -1 for the default controls
      public static int OwnBindingsSeat(ControlsDevice device, IReadOnlyList<(int seat, string scheme)> localPlayers);
  }
  ```

- [ ] **Step 1: Write the failing tests**
  ```csharp
  [Test] public void Devices_AllControllers_IsTheControllerOnly()
  [Test] public void Devices_AllKeyboard_IsTheKeyboardOnly()
  [Test] public void Devices_Both_IsControllerThenKeyboard()
  [Test] public void Devices_NoPlayers_IsTheController() // a load with nobody joined still draws something
  [Test] public void Showing_OneDevice_NeverSwitches()
  [Test] public void Showing_BothLocal_SwitchesEveryEightSeconds() // 7.9 Controller, 8.1 Keyboard, 16.1 Controller
  [Test] public void Showing_BothOnline_SwitchesEveryFourSeconds() // 4.1 Keyboard, so both show inside the 8 s minimum
  [Test] public void OwnBindings_TheKeyboardPicture_IsAlwaysItsOnePlayers()
  [Test] public void OwnBindings_OneControllerPlayer_IsTheirs()
  [Test] public void OwnBindings_TwoControllerPlayers_IsTheDefault() // -1
  ```
  A null or unknown scheme counts as a controller (`KeyboardControls.SCHEME` is the only keyboard scheme).
- [ ] **Step 2: Run** `bash tools/run-tests.sh ControlsPictureRulesTests`. Expected: compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** again. Expected: PASS.

### Task 4: When the screen may close (`LoadingTiming`, `SceneManager`, `OnlineSceneFlow`)

**Files:**
- Create: `Assets/Scripts/UI/Loading/LoadingTiming.cs`
- Modify: `Assets/Scripts/Menu/SceneManager.cs` (`LoadSceneAsync`, lines 283-291: replace the hard-coded `WaitForSeconds(5f)`; record when the screen finished covering in `AnimateMaterial`)
- Modify: `Assets/Scripts/Online/OnlineSceneFlow.cs` (`Begin` ~233, `ShowIfEveryoneHasIt` ~271, `Tick` ~89, rematch path)
- Test: `Assets/Tests/Editor/LoadingTimingTests.cs`, add to `Assets/Tests/Editor/OnlineSceneFlowTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public static class LoadingTiming {
      public const float LOCAL_PROMPT_SECONDS = 2f, ONLINE_MIN_SECONDS = 8f;
      /// Local: seconds still to wait before the ready prompt may show (0: now)
      public static float PromptWait(float secondsSinceCovered);
      /// Online host: whether the match may show
      public static bool MayShow(bool everyoneLoaded, float secondsSinceCovered, bool rematch);
      /// 1 -> 0 as the online minimum runs down, for the countdown bar (0 on a rematch)
      public static float BarLeft(float secondsSinceCovered, bool rematch);
  }
  ```
  `SceneManager` gains `public float SecondsCovered { get; }` (unscaled time since the cover wipe finished, 0 while uncovered) for the view and the online flow.

- [ ] **Step 1: Write the failing tests**
  ```csharp
  // LoadingTimingTests
  [Test] public void PromptWait_AFastLoad_WaitsOutTheTwoSeconds() // PromptWait(0.5f) == 1.5f
  [Test] public void PromptWait_ASlowLoad_IsZero() // PromptWait(6f) == 0f
  [Test] public void MayShow_EveryoneLoadedEarly_WaitsForEightSeconds() // (true, 3f, false) false; (true, 8f, false) true
  [Test] public void MayShow_ASlowMachine_ShowsAsSoonAsItLoads() // (false, 20f, false) false; (true, 20f, false) true: the floor is never added on top
  [Test] public void MayShow_ARematch_HasNoMinimum() // (true, 0f, true) true
  [Test] public void BarLeft_RunsFromOneToZero_OverEightSeconds() // 0 -> 1, 4 -> 0.5, 9 -> 0
  // OnlineSceneFlowTests (use the file's existing fakes and injected clock)
  [Test] public void Host_EveryoneLoadedInTwoSeconds_ShowsAtEight() // no RequestShow until the clock passes 8 s, then exactly one
  [Test] public void Host_AMachineLeavesMidLoad_StillWaitsForEight_ThenShows()
  [Test] public void Host_ARematch_ShowsAsSoonAsEveryoneHasIt()
  ```
- [ ] **Step 2: Run** `bash tools/run-tests.sh "LoadingTimingTests|OnlineSceneFlowTests"`. Expected: compile failure.
- [ ] **Step 3: Implement.** In `OnlineSceneFlow`, `ShowIfEveryoneHasIt` asks `LoadingTiming.MayShow`; when it says no only because of time, `Tick()` asks again each frame. The clock is the flow's existing injected `realTime()`, started in `Begin`. In `SceneManager.LoadSceneAsync`, the confirm branch waits `LoadingTiming.PromptWait(SecondsCovered)` in unscaled time, then enables the confirm. The auto-load branch (rematch, menu) keeps `loadingScreenDelay` untouched.
- [ ] **Step 4: Run** `bash tools/run-tests.sh "LoadingTimingTests|OnlineSceneFlowTests|SceneFlowTests|LoadRoundTests"`. Expected: PASS.

### Task 5: Art: clean device pictures, button anchors, icons

**Files:**
- Create: `tools/loading-controls-art.py`
- Create (by the tool): `Assets/Resources/Loading/Controls_Controller.png`, `Controls_Keyboard.png`, `Assets/Resources/Loading/Icons/*.png`
- Create: `Assets/Scripts/UI/Loading/ControlsAnchors.cs`
- Test: `Assets/Tests/Editor/ControlsAnchorsTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public static class ControlsAnchors {
      /// Where a control sits on its picture, 0..1 from the bottom left; false for a path the picture doesn't draw
      public static bool TryPoint(ControlsDevice device, string controlPath, out Vector2 point);
      public const string CONTROLLER = "Loading/Controls_Controller", KEYBOARD = "Loading/Controls_Keyboard";
      public static string Icon(string name); // "Loading/Icons/" + name
  }
  ```
  Icon names: `crown`, `package`, `gold`, `clock`, `steal`, `infected`, `potato`, `points`, `speed`, `gravity`, `bounce`, `waves`, `bots`, `nosteals`, `nogolden`.

- [ ] **Step 1:** Write `tools/loading-controls-art.py` (Pillow; follow `tools/loading-keyboard-art.py` and `tools/button-art.py`). It cuts the controller out of `Assets/Sprites/UI/DOA_LoadingScreenNEW.png` with its labels and leader lines painted out, draws the keyboard picture the same way the keyboard tool does but without words, and draws the icons as flat white shapes on transparent 128 px squares (tinted in game). Reuse `Assets/Resources/UI/WinnerCrown.png`, `Assets/Sprites/UI/GoldPackageIcon 1.png`, `PackageIcon_*.png` and `CountDownClock.png` where they read at 128 px. Existing `.meta` files are kept. Run it: `python tools/loading-controls-art.py`.
- [ ] **Step 2:** Look at both pictures (open the PNGs). No leftover words or line stubs; nothing of the device cut off.
- [ ] **Step 3: Write the failing test**
  ```csharp
  [Test] public void EveryControlTheDiagramLabels_HasAPoint_OnBothPictures()
  // Controller: every path a controller Accelerate/Brake/Boost/Drift can be bound to (docs/controls.md: face buttons but B, shoulders, triggers, stick presses, d-pad) plus leftStick and rightStick.
  // Keyboard: every default key from KeyboardControls for Accelerate, Brake, Steer, Boost, Drift and the camera keys.
  [Test] public void Points_AreInsideThePicture() // 0..1 on both axes
  [Test] public void APathThePictureDoesNotDraw_IsRefused() // TryPoint(Keyboard, "<Keyboard>/f13", ...) is false
  ```
- [ ] **Step 4: Implement** `ControlsAnchors` with the points measured from the two PNGs. A rebound keyboard key outside the drawn keys gets no line; Task 6 shows its name in the label instead.
- [ ] **Step 5: Run** `bash tools/run-tests.sh ControlsAnchorsTests`. Expected: PASS.

### Task 6: The pre-match screen (`LoadingScreenView`): title, badges, tiles, controls picture, tips

**Files:**
- Create: `Assets/Scripts/UI/Loading/LoadingScreenView.cs`
- Create: `Assets/Scripts/UI/Loading/ControlsPicture.cs`
- Modify: `Assets/Scripts/Menu/SceneManager.cs` (`StartGameLoad`, `LoadMenuScene`, `HideLoadingScreen`: show and clear the view where `tutorialImage.sprite` is set today)
- Test: `Assets/Tests/Editor/LoadingScreenViewTests.cs`

**Interfaces:**
- Consumes: `LoadingContent`, `LoadingRules`, `TipCycle`, `ControlsPictureRules`, `ControlsAnchors`, `LoadingTiming.BarLeft`, `SceneManager.SecondsCovered`.
- Produces:
  ```csharp
  public sealed class LoadingScreenView : MonoBehaviour {
      /// Builds (once) on the loading world canvas and hides the old picture, leaderboard and confirm objects
      public static LoadingScreenView On(Canvas loadingCanvas);
      public void ShowPreMatch(LoadingPage page, PlayerRoster roster, bool online, bool rematch);
      public void ShowGolden(LoadingPage page, PlayerRoster roster, bool online); // Task 8
      public void ShowPlain();   // back to the menu: frame and logo only
      public void Clear();       // on hide: stops ticking, frees portraits
      internal IReadOnlyList<TMP_Text> Texts { get; } // every localized text on the page, for the fit test
  }
  public sealed class ControlsPicture : MonoBehaviour {
      public void Show(IReadOnlyList<(int seat, string scheme, InputActionMap map)> localPlayers, bool online);
      internal ControlsDevice Showing { get; }
  }
  ```

Layout follows the mockup `loading-screens-v3.html`, on the canvas's own rect. Text is made with `GameCard.Words` (Bangers) and `LocalizedText.On`; boxes with `GameCard.Box`. Labels: Brake, Steer, Accelerate, Drift, Boost, Camera, reusing the Controls panel's existing keys for those words where they exist. Each label sits outside the picture with a line to `ControlsAnchors.TryPoint` of the bound path (`RebindRules.PathOf`) when `OwnBindingsSeat` gives a seat (note `BindingStore` seats are 1-based), else of the default path. The picture cross-fades when `ControlsPictureRules.Showing` changes. Arrival: tiles one after another 0.12 s apart; with `Comfort.ReduceMotion` everything is in place and only fades. Unscaled time throughout (the game may be paused behind the screen).

- [ ] **Step 1: Write the failing tests** (EditMode, a bare `Canvas` on a new GameObject; `Loc` on its CSV source)
  ```csharp
  [Test] public void ShowPreMatch_KingsCrown_ShowsItsNameWinLineAndThreeTiles() // the texts include Loc.Get("rules.mode.kingscrown"), the win line and 3 tile lines
  [Test] public void ShowPreMatch_Normal_ShowsNoBadges_AndChangedRules_ShowOnePerModifier()
  [Test] public void ShowPreMatch_HidesTheOldPictureAndLeaderboard() // the canvas's old children are inactive after On()
  [Test] public void TheTipLine_ChangesAfterFourSeconds() // drive the view's internal Step(float delta)
  [Test] public void ALanguageChange_RewritesThePage() // Loc.SetLanguage("de") -> the title is the German mode name
  [Test] public void ShowPreMatch_Twice_DoesNotStackPages() // no duplicate tiles after a second call
  [Test] public void ControlsPicture_KeyboardAndPads_SwitchesAtEightSeconds()
  [Test] public void ControlsPicture_OnePadPlayerWithDriftRebound_PointsDriftAtTheirButton() // the Drift label's line ends at ControlsAnchors' point for the rebound path
  [Test] public void ReduceMotion_PutsEverythingInPlaceAtOnce()
  [Test] public void ShowPlain_ShowsNoTilesTipsOrControls()
  [Test] public void Online_ShowsACountdownBar_ThatIsEmptyByEightSeconds() // fill follows LoadingTiming.BarLeft
  [Test] public void Local_AndARematch_ShowNoCountdownBar()
  ```
- [ ] **Step 2: Run** `bash tools/run-tests.sh LoadingScreenViewTests`. Expected: compile failure.
- [ ] **Step 3: Implement** the view and the picture; wire `SceneManager`: `StartGameLoad` calls `ShowPreMatch(LoadingContent.PreMatch(LoadingRules.ForPreMatch(...)), roster, online, rematch)`, `LoadMenuScene` calls `ShowPlain()`, `HideLoadingScreen` calls `Clear()` after the wipe. Find the canvas through `tutorialImage.canvas`.
- [ ] **Step 4: Run** `bash tools/run-tests.sh "LoadingScreenViewTests|SceneFlowTests"`. Expected: PASS.

### Task 7: The player strip and ready marks

**Files:**
- Create: `Assets/Scripts/UI/Loading/PlayerStrip.cs`
- Modify: `Assets/Scripts/UI/Loading/LoadingScreenView.cs` (hosts the strip)
- Modify: `Assets/Scripts/Menu/LoadingScreenManager.cs` (`InitalizeButtonGameobjects`, `ConfirmButton`, `DisableButtonGameobjects` forward to the strip; the old button objects stay hidden)
- Test: `Assets/Tests/Editor/PlayerStripTests.cs`

**Interfaces:**
- Consumes: `Scoreboard.ShownName(int seat)`, `GhostPortrait.Of(HighlightReel.Avatar(slot), seat, parent)`, `SpiritTears.ColourOf`, `Colourblind.BadgeOf(seat)`, `ButtonGlyph.Follow(PlayerInput)`, `PlayerSlot.IsBot / Input / Index`.
- Produces:
  ```csharp
  public sealed class PlayerStrip : MonoBehaviour {
      public void Show(PlayerRoster roster, bool online);
      public void PromptReady();          // local: each human card shows its own ready button
      public void MarkReady(int seat);    // the button becomes a tick
      public void Tick();                 // portraits; drops the card of a seat that left
      public void Clear();
      internal int Cards { get; }
      internal bool IsReady(int seat);
  }
  ```

Each card: ghost portrait (a colour swatch when `GhostPortrait.Of` returns null), a colour bar, the name, the seat label (`PlayerNames.Fallback(seat)`), "KEYBOARD" for a keyboard player, "CPU" for a bot. A bot is ready from the start. Online there is no ready button and no mark (clients aren't told who has loaded). Colourblind mode adds the seat's badge. The ready count line under the strip reads `loading.ready.count`.

- [ ] **Step 1: Write the failing tests**
  ```csharp
  [Test] public void Show_OneCardPerPlayer_InSeatOrder()
  [Test] public void ABot_SaysCpu_AndIsReadyAtOnce()
  [Test] public void PromptReady_ThenMarkReady_TurnsThatSeatsButtonIntoATick_AndNoOtherSeats()
  [Test] public void Online_ShowsNoReadyButtons()
  [Test] public void ASeatThatLeaves_LosesItsCard_WithoutAnError() // remove a slot from the roster, Tick(): Cards drops by one, no exception
  [Test] public void MarkReady_ForASeatWithNoCard_IsIgnored()
  [Test] public void Clear_FreesEveryPortrait()
  ```
- [ ] **Step 2: Run** `bash tools/run-tests.sh PlayerStripTests`. Expected: compile failure.
- [ ] **Step 3: Implement**, and forward `LoadingScreenManager`'s three methods so `PlayerInstantiate.LoadingConfirm` keeps working unchanged.
- [ ] **Step 4: Run** `bash tools/run-tests.sh "PlayerStripTests|LoadingScreenViewTests|SceneFlowTests"`. Expected: PASS.

### Task 8: The golden round screen and its leaderboard

**Files:**
- Create: `Assets/Scripts/UI/Loading/LoadingLeaderboard.cs`
- Modify: `Assets/Scripts/UI/Loading/LoadingScreenView.cs` (`ShowGolden`)
- Modify: `Assets/Scripts/Menu/SceneManager.cs` (`StartFinalOrderLoad`, `ShowLeaderboard`, `HideLeaderboard`: call the view; the old text rows stay hidden)
- Test: `Assets/Tests/Editor/LoadingLeaderboardTests.cs`

**Interfaces:**
- Consumes: `ScoreManager.Instance.GetHandlerOfIndex(i)`, `OrderHandler.Placement / Score`, `Scoreboard.ShownName`, `Scoreboard.ScoreText(GameMode, int)`, `PlayerStrip`'s card pieces for the ghost and colour.
- Produces:
  ```csharp
  public readonly struct LeaderRow { public readonly int Seat, Place; public readonly string Name, Figure; }
  public static class LoadingLeaderboardRules {
      /// Rows in placement order; Figure is the score exactly as the in-match scoreboard writes it
      public static List<LeaderRow> Rows(IReadOnlyList<(int seat, int place, int score, string name)> players, GameMode mode);
      /// A name cut to fit: unchanged when it fits at `floor` size, else ending in "…"
      public static string Fit(string name, System.Func<string, float> widthAtFloor, float room);
  }
  public sealed class LoadingLeaderboard : MonoBehaviour { public void Show(List<LeaderRow> rows, PlayerRoster roster); public void Clear(); }
  ```

- [ ] **Step 1: Write the failing tests**
  ```csharp
  [Test] public void Rows_AreInPlacementOrder_WithTies_KeepingSeatOrder()
  [Test] public void Rows_TheFigure_IsTheScoreboardsOwnText() // equals Scoreboard.ScoreText(mode, score)
  [Test] public void Rows_NeverCarryACompanyName_AGap_OrAMaximum() // Name is the player name; LeaderRow has only Seat, Place, Name, Figure
  [Test] public void Fit_AShortName_IsUnchanged()
  [Test] public void Fit_ATooLongName_EndsInAnEllipsis_AndFitsTheRoom() // "XxDeliveryGhostKing2011xX" with room for 10 characters
  [Test] public void Fit_AnAllSymbolName_StillFits() // "░░░░░░░░░░░░░░░░░░░░"
  [Test] public void ShowGolden_GoldenOn_ShowsThreeTilesAndEveryPlayer()
  [Test] public void ShowGolden_LeaderboardOnly_ShowsNoTilesAndNoReadyPrompt()
  [Test] public void ALongName_NeverOverlapsTheFigure() // the name's right edge is left of the figure's left edge after layout
  ```
- [ ] **Step 2: Run** `bash tools/run-tests.sh LoadingLeaderboardTests`. Expected: compile failure.
- [ ] **Step 3: Implement.** The golden load reads `HouseRules.Playing` (already right on every machine by then). `ShowGolden` uses the same ready prompt, count and countdown bar as the pre-match page.
- [ ] **Step 4: Run** `bash tools/run-tests.sh "LoadingLeaderboardTests|LoadingScreenViewTests|SceneFlowTests"`. Expected: PASS.

### Task 9: Translations and the every-language fit check

**Files:**
- Modify: `tools/strings_tr.py` (every `loading.*` key: 13 cells in `COLUMNS` order, plus `ES419` / `PT` overrides where the wording differs), then `python tools/strings.py`
- Create: `Assets/Scripts/UI/Loading/LoadingTextFit.cs`
- Test: `Assets/Tests/Editor/LoadingTextFitTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public static class LoadingTextFit {
      public const float TILE_FLOOR = 22f, TIP_FLOOR = 20f, LABEL_FLOOR = 22f, WIN_FLOOR = 26f, BADGE_FLOOR = 18f; // at 1080p; tuned by eye in Task 10
      /// Sets a text up to wrap to two lines first, then shrink no lower than `floor`, with line spacing that clears marks above capitals
      public static void Apply(TMP_Text text, float size, float floor);
      /// Whether the text, as laid out, shows every character in at most two lines at or above its floor
      public static bool Fits(TMP_Text text, float floor);
  }
  ```
  `LoadingScreenView`, `ControlsPicture`, `PlayerStrip` and `LoadingLeaderboard` call `Apply` on every localized text (go back and swap their sizing over to it).

- [ ] **Step 1: Translate** every `loading.*` key, following the wording rules in Global Constraints and reusing the existing translations of steal, boost, crown, infected, free, cursed package, out. Lines with `{0}` numbers: check the plural form in Polish, Czech and Romanian for the real number.
- [ ] **Step 2: Write the failing test**
  ```csharp
  [Test] public void EveryLoadingLine_InEveryLanguage_FitsItsBox_At100And150Percent() {
      // for each code in LocaleCodes.All, for each TextSize index 0 and 2, for each GameModes.Playable mode with every modifier on,
      // and the golden page: build the page, force a layout, and Assert LoadingTextFit.Fits for every text in view.Texts,
      // with a message naming the language, the key and the size it wanted
  }
  [Test] public void Fits_IsFalse_ForALineThatNeedsThreeLines() // guards the checker itself
  [Test] public void AccentedCapitals_ClearTheLineAbove() // a two-line "ŐŐŐ\nŐŐŐ": the second line's ascent stays below the first line's baseline
  ```
- [ ] **Step 3: Run** `bash tools/run-tests.sh LoadingTextFitTests`. Expected: FAIL, naming the lines that don't fit.
- [ ] **Step 4: Implement** `LoadingTextFit`, switch the views to it, then fix every failing line by rewording that language's translation shorter (never by lowering a floor or cutting text).
- [ ] **Step 5: Run** `bash tools/run-tests.sh "LoadingTextFitTests|StringsCsvTests|LocalizedTextTests|AccentRulesTests"`. Expected: PASS.

### Task 10: See it, document it, test everything

**Files:**
- Modify: `Assets/Tests/Editor/ScreenTourCapture.cs` (a new `[UnityTest, Explicit] ScreenTourCapture_FilmsLoading`)
- Modify: `docs/design/DoA GDD.docx`, `docs/design/DoA TDD.docx`, `docs/controls.md`, `EDITOR-TODO.md`
- Delete nothing: the old sprites stay until Ryan has played the new screens.

- [ ] **Step 1:** Add `ScreenTourCapture_FilmsLoading`: shoots the pre-match screen for each playable mode with modifiers on, the golden screen, the leaderboard-only screen and the plain screen, in `en` and `de`, at text size 100% and 150%, plus a keyboard-and-pads pair 8 s apart, to `Logs/screen-tour/loading-*.png`. Run `bash tools/run-tests.sh ScreenTourCapture_FilmsLoading`.
- [ ] **Step 2:** Look at every picture. Check against the spec: nothing cut off, nothing overlapping, accents clear, the controls picture is the biggest thing on screen, no top value / "can win" / gap on the golden screen, not mirrored. Fix what is wrong and tune the floors in `LoadingTextFit` by eye; rerun Task 9's test after any change.
- [ ] **Step 3:** Send Ryan the English and German pictures.
- [ ] **Step 4:** Update the GDD (the loading screens, tips, timing, golden leaderboard) and the TDD (the `UI/Loading` classes and their tests) with the docx skill, keeping styles; add a Revision History line and bump each minor version on the cover. In `docs/controls.md` correct "Stays English: the two loading screens" and "The loading screen's controls picture is drawn art of the default controls". Add a playtest entry to `EDITOR-TODO.md`: local 1 to 4 players with a keyboard and pads, each mode, a rebind, online host and client, a rematch, golden on and off, another language.
- [ ] **Step 5:** Run the full suite: `bash tools/run-tests.sh`. Expected: no new failures against the run before Task 1.

## Open question for Ryan (does not block Tasks 1 to 9)

Today a rematch, a Restart and the trip back to the menu each hold the loading screen for 8 seconds after loading finishes (the scene's `loadingScreenDelay`). The plan leaves that as it is. Shortening it is a one-number change in the scene, which only Ryan's editor should make.
