# Results Stage Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** the results play on a purpose-built stage, in the mansion courtyard after a golden round and in the city centre otherwise, with players revealed one at a time and a longer stand-off when the finish is close.

**Architecture:** one `ResultsStage` prefab (podium, banner, lights, crowd, spots, camera marks) is placed in both match scenes by an editor setup tool. `RevealRules` (pure) turns the final scores and places into a timed list of beats; `ResultsReveal` plays it on the stage, the camera and the cards. With no golden round the host sets `GameState.Results` in the game scene instead of loading `FinalAreaScene`; nothing new is sent online.

**Tech Stack:** Unity 2022.3.62f3, URP, C#, TextMeshPro, Netcode (existing messages only), Blender (headless) for the models, NUnit EditMode tests run in the test mirror.

**Spec:** `docs/superpowers/specs/2026-12-20-results-stage-design.md` (read it first; this plan argues from it)

## Global Constraints

- **Tests run only in the mirror:** `bash tools/run-tests.sh <filter>`. One run at a time (there is one mirror). The first game-scene load of a run can take 40 s.
- **No commits unless Ryan asks.** Each task ends at a checkpoint: tests green, then stop and report. The working tree holds other sessions' uncommitted edits: edit live files in place, never revert or reformat them.
- **Line endings:** keep each file's own (several are CRLF, `GameManager.cs` among them).
- **Text:** every new string goes in `tools/strings_en.py` and the translation tables and is generated with `tools/strings.py` for all 16 languages. Never hand-edit `Assets/Resources/Localization/strings.csv`.
- **Sounds:** CC0 sources only, each approved by Ryan before it is added; none synthesised. Until then every cue is silent.
- **Art:** the podium, banner and light beam are real models, not Unity primitives. Added UI stays small.
- **Online:** no new network message. The reveal's order and winner come only from the final scores and places.
- **Players:** `Constants.MAX_PLAYERS` is 4.
- **Reduce motion** (`Comfort.ReduceMotion`): no camera push-in, no flashing text (it shows steady), no confetti burst. The reveal's length does not change.
- **Design documents:** the GDD and TDD are updated in Task 9, in the same piece of work (CLAUDE.md).
- **Scene and prefab changes** are made by `ResultsStageSetup` (idempotent), never by editing scene YAML. Ryan runs it once in the main editor (EDITOR-TODO entry); play tests call `ResultsStageSetup.EnsureBuilt()` before entering Play Mode because the mirror is re-synced each run.
- **Timings and sizes** below are starting values from the spec; tune on film, keep them as named constants.

## Review Focus

1. **A scene with no stage** (the setup tool was never run): the match still reaches the results, cards show, the prompt opens. Test in Task 5 (`NoStage_ResultsStillShowAndOpenThePrompt`) and Task 6 (`NoStageInTheCity_LoadsTheGoldenScene`).
2. **Everyone on zero** (a four-way tie at $0, common in tests and idle matches): a tie for first, but not "too close to call". Test in Task 2 (`Close_AllZero_IsNotClose`).
3. **A player leaves online mid-reveal:** their beat is skipped, nothing throws, the reveal ends and the vote opens. Test in Task 5 (`ALeaverMidReveal_IsSkipped`).
4. **Results applied twice** (a client's queued state, a late joiner): one reveal runs; the second call restarts it cleanly with no doubled cards, lights or performers. Test in Task 5 (`ResultsTwice_OneRevealRuns`).
5. **Reduce motion on:** no push-in, flash or burst, same length, same end state. Test in Task 5 (`ReduceMotion_SameLengthNoPushIn`).

## File Structure

| File | Responsibility |
|---|---|
| `Assets/Scripts/Menu/RevealRules.cs` (new) | Pure: spots, groups, stand-off, close test, beat times |
| `Assets/Scripts/Menu/ResultsStage.cs` (new) | The stage in a scene: spots, lights, crowd, confetti, banner, camera marks, opening and closing the area |
| `Assets/Scripts/Menu/ResultsCrowd.cs` (new) | The standing crowd's moods |
| `Assets/Scripts/Menu/ResultsReveal.cs` (new) | Plays a `RevealPlan` on a stage, camera and cards |
| `Assets/Scripts/Editor/ResultsStageSetup.cs` (new) | Builds the prefab, places it in both scenes, removes the old podium, adds the city's results canvas and camera |
| `tools/results-stage/build_models.py` (new) | Blender: podium, banner, beam to `Assets/Models/Results Stage/` |
| `Assets/Scripts/Menu/ResultsMenu.cs` | Runs the reveal instead of the 5 s wait; the wipe for the city path |
| `Assets/Scripts/Menu/ResultsAwardsView.cs` | Cards revealed one at a time, placed under steps, scores held, count-up |
| `Assets/Scripts/Menu/ResultsVoteView.cs` | Prompt as a bottom strip |
| `Assets/Scripts/Menu/ResultsScoreRules.cs` | Hot Potato shows the place |
| `Assets/Scripts/Management/ModeMatch.cs`, `TimedModeRules.cs`, `ModeReferee.cs` | Hot Potato places by order out |
| `Assets/Scripts/Management/OrderManager.cs`, `Assets/Scripts/Menu/SceneManager.cs` | The no-load path to the results; held reload for a rematch |
| `Assets/Scripts/Highlights/HighlightDirector.cs`, `Assets/Scripts/Online/OnlineDriving.cs` | Client reel ends at Results; remote ghosts placed locally |

---

### Task 1: Hot Potato places by the order players went out

**Files:**
- Modify: `Assets/Scripts/Management/TimedModeRules.cs`, `ModeMatch.cs`, `ModeReferee.cs`, `Assets/Scripts/Menu/ResultsScoreRules.cs`
- Test: `Assets/Tests/Editor/ModeMatchTests.cs` (or the existing Hot Potato test file; find it by `SURVIVOR_POINTS_PER_SECOND`), `Assets/Tests/Editor/ResultsScoreRulesTests.cs`

**Interfaces:**
- Produces: `TimedModeRules.OUTLASTED_POINTS = 1` (replaces `SURVIVOR_POINTS_PER_SECOND`, which is deleted); `ModeMatch.Leave(int seat, float now, Action<int, int> addScore = null)`; `ResultsScoreRules.ScoreText(GameMode mode, int points, int place)` (the place is a new third argument; every caller passes it).

- [ ] **Step 1: Failing tests.**
  - `HotPotato_PaysNothingForTime`: a 4-player match ticked 10 s with no explosion adds no score.
  - `HotPotato_EachExplosion_PaysEveryoneStillIn`: after the 1st, 2nd and 3rd explosions the four seats hold 0, 1, 2, 3 points in the order they went out.
  - `HotPotato_ALeaver_CountsAsOutThen`: `Leave(seat, now, addScore)` on a player still in pays 1 to each player still in; on a player already out pays nothing.
  - `HotPotato_SafetyLimit_LeavesSurvivorsLevel`: two still in at `POTATO_ROUND_LIMIT` have equal points.
  - `ScoreText_HotPotato_IsThePlace`: `ScoreText(GameMode.HotPotato, 3, 1)` is `"1" + Loc.Get("hud.ordinal.1")`; no digits of time, no `$`.
- [ ] **Step 2:** `bash tools/run-tests.sh "HotPotato_|ScoreText_HotPotato"`; expect the new tests to fail.
- [ ] **Step 3: Implement.** In `ModeMatch.Tick`'s Hot Potato case, drop the per-second `Pay` loop; when `Explode` ran this tick, call `addScore(seat, OUTLASTED_POINTS)` for every seat in `Players & ~Out`. `Leave` does the same when the mode is Hot Potato and the leaver was not out. `ModeReferee` passes its `AddScore` to `Leave`.
- [ ] **Step 4: Sweep the readers.** `grep -rn "HotPotato" Assets/Scripts` and check each reader of a Hot Potato score: `MatchAwards`/`MoneyTally` ("Mode" source: no amount for Hot Potato), `SteamFeatures`, `BotModeTactics`, `ModeFeedbackRules`, `GainFeedbackRules.LeadCalled`, `PlaytestLog`, `DynamicNumberUI`. Fix any that reads the points as time; note each in the checkpoint report. `ResultsMenu` passes the place to `ScoreText`.
- [ ] **Step 5:** `bash tools/run-tests.sh "ModeMatch|TimedMode|ModesPlayTests|ResultsScoreRules|MatchAwards|MoneyTally"`; all pass.
- [ ] **Step 6: Checkpoint.** Report to Ryan; commit only if asked.

### Task 2: Reveal rules (pure)

**Files:**
- Create: `Assets/Scripts/Menu/RevealRules.cs`
- Test: `Assets/Tests/Editor/RevealRulesTests.cs`

**Interfaces:**
- Produces (all inputs are arrays in finishing order, index 0 best; `places` are 1-based and tied players share one):

```csharp
public enum RevealBeatKind { Open, Settle, Reveal, StandOff, Winner, Hold }
public struct RevealSpot { public int Step; public int Slot; }   // Step 0 = top. Slot 0 = centre, 1 = left half, 2 = right half (top step shared)
public struct RevealBeat { public RevealBeatKind Kind; public float At; public float Length; public int[] Who; } // Who: finishing indices
public sealed class RevealPlan
{
    public RevealBeat[] Beats; public RevealSpot[] Spots; public int[] StandOff; public int[] Winners;
    public bool Close; public float Length;   // Length = the Hold beat's At
}
public static class RevealRules
{
    public const float OPEN = 1.5f, SETTLE = 0.5f, REVEAL = 1.5f, STAND_OFF = 1.5f, CLOSE_EXTRA = 4f, WINNER = 1.5f;
    public const float CLOSE_SHARE = 0.10f;
    public static bool ClosePossible(GameMode mode);                       // Standard, GoldRush, KingsCrown
    public static bool Close(GameMode mode, int[] scores, int[] places);
    public static RevealSpot[] Spots(int[] places);
    public static int[] StandOff(int[] places);
    public static RevealPlan Plan(GameMode mode, int[] scores, int[] places);
}
```

- **Rules the tests pin:**
  - `Spots`: player `i` stands on step `i`, slot 0. Exception, a tie for first (`places[1] == 1`, with `k` players in place 1): players 0 and 1 share step 0 (slots 1 and 2); any further tied players `2..k-1` take the next steps, `i - 1`; everyone below the tie stands on step `i`. With two tied, step 1 stays empty (spec: "two on the top step, any others on the next steps").
  - `StandOff`: everyone in place 1; plus, when exactly one player is in place 1, everyone in the next place. Empty for one player.
  - `Close`: `ClosePossible(mode)` and at least two players and `scores[0] > 0` and (`places[1] == 1` or `scores[0] - scores[1] <= CLOSE_SHARE * scores[0]`).
  - `Plan`: `Open` at 0; `Settle` at `OPEN`; one `Reveal` beat per place group below the stand-off, last place first, each `REVEAL` long; `StandOff` (`STAND_OFF`, plus `CLOSE_EXTRA` when close); `Winner` (`WINNER`, `Who` = the stand-off players, `Winners` = place 1); `Hold`. One player: `Open`, `Settle`, `Winner`, `Hold`.

- [ ] **Step 1: Failing tests** in `RevealRulesTests`:
  - `Plan_FourPlayers_MatchesTheSpecTable`: scores 975/420/135/60 Standard → reveal beats at 2.0 (`Who` {3}) and 3.5 ({2}), `StandOff` at 5.0 ({0,1}), `Winner` at 6.5, `Length` 8.0, `Close` false.
  - `Plan_Close_AddsFourSeconds`: 1000/950/… → `Close`, `Winner` at 10.5, `Length` 12.0.
  - `Close_AtTheThreshold`: 1000/900 close; 1000/899 not.
  - `Close_AllZero_IsNotClose`: 0/0/0/0 → not close; `StandOff` {0,1,2,3}; `Winners` {0,1,2,3}.
  - `Close_NeverInHotPotatoOrInfection`: a tie for first in each → not close.
  - `StandOff_LoneWinnerTwoSeconds_IsThree`: places 1,2,2,4 → {0,1,2}; one `Reveal` beat ({3}).
  - `Spots_TieForFirst_ShareTheTop`: places 1,1,3,4 → (0,1) (0,2) (2,0) (3,0).
  - `Spots_ThreeTiedFirst`: places 1,1,1,4 → (0,1) (0,2) (1,0) (3,0). `Spots_FourTiedFirst`: places 1,1,1,1 → (0,1) (0,2) (1,0) (2,0).
  - `Reveal_TieLowerDown_IsOneBeat`: places 1,2,3,3 → one `Reveal` beat with `Who` {2,3}.
  - `Plan_TwoPlayers_StraightToTheStandOff`, `Plan_ThreePlayers`, `Plan_OnePlayer_NoStandOff`.
  - `Plan_Length_WithinLimits`: every case for 1 to 4 players is at most 8.0 not close and 12.0 close.
- [ ] **Step 2:** `bash tools/run-tests.sh RevealRulesTests`; fails to compile.
- [ ] **Step 3: Implement `RevealRules`.**
- [ ] **Step 4:** `bash tools/run-tests.sh RevealRulesTests`; all pass.
- [ ] **Step 5: Checkpoint.**

### Task 3: The stage, built once and placed in the courtyard

**Files:**
- Create: `tools/results-stage/build_models.py`, `Assets/Models/Results Stage/` (`Podium.fbx`, `Banner.fbx`, `Beam.fbx`), `Assets/Scripts/Menu/ResultsStage.cs`, `Assets/Scripts/Menu/ResultsCrowd.cs`, `Assets/Scripts/Editor/ResultsStageSetup.cs`, `Assets/Prefabs/Results Stage.prefab` (made by the setup)
- Modify: `Assets/Scripts/Menu/ResultsMenu.cs`, `Assets/Scripts/Management/ResultsMovementController.cs`, `Assets/Tests/Editor/ResultsScreenTests.cs`
- Test: `Assets/Tests/Editor/ResultsStageTests.cs`

**Interfaces:**
- Consumes: `RevealSpot` (Task 2).
- Produces:

```csharp
public enum StageShot { Wide, Reveal, Winner, Group }
public enum CrowdMood { Waiting, LeanIn, Cheer, BigCheer }
public enum ResultsCue { DrumRoll, DrumSlow, DrumStop, Cymbal, Murmur, Cheer, BigCheer, Spotlight, Tick }
public class ResultsStage : MonoBehaviour
{
    public static ResultsStage InScene { get; }          // the loaded stage (null: none)
    public bool IsOpen { get; }
    public void Open();                                   // show stage and crowd, darken the surroundings, quiet the area
    public void Close();                                  // undo all of Open
    public Vector3 StepSpot(RevealSpot spot);
    public Quaternion Facing { get; }                     // how a ghost on the stage faces
    public Vector3 WaitingSpot(int index, int count);     // the row in front, centred for the count
    public Transform Mark(StageShot shot);
    public void LightStep(int step, bool on, bool winner = false);
    public void Roam(int light, Vector3 at, float brightness); // the two roaming spotlights (0, 1)
    public void Crowd(CrowdMood mood);
    public void Confetti(bool burst);
    public void Cue(ResultsCue cue);                      // silent while its clip is unset
    public void SetTitle(string title, string mode);      // the banner's two lines, shrunk to fit
    public float ViewportX(RevealSpot spot, float aspect, float fieldOfView); // from the Group mark, not the live camera
}
public static class ResultsStageSetup   // menu "DoA/Setup/Results Stage"
{
    public const string PREFAB = "Assets/Prefabs/Results Stage.prefab";
    public static void EnsureBuilt();                     // no-op when prefab and both scenes are set up
}
```

- **Decisions:**
  - Models (Blender, metres): four steps in a row, left to right second, first, third, fourth. Tops at 1.0, 1.5, 0.6, 0.25; widths 2.2, 3.6, 2.2, 2.2; depth 2.4. A numbered plaque on each front. The podium wears the fountain's brick material (taken from `Assets/Prefabs/Foutain.prefab`). The banner is a cloth between two posts, 5 m up behind the first step. The beam is an open cone, unlit, additive.
  - Lights: one realtime spot per step, two roaming spots, one crowd wash; no shadows (the pipeline has none for extra lights). Darkening the surroundings is a global volume on the stage (exposure down, vignette) plus the renderers listed in a serialized `dimWhenOpen` array (the mansion windows' emissive in the courtyard).
  - Crowd: 12 civilian prefabs (`Assets/Prefabs/Civilian*.prefab`, mayor and first lady included in the courtyard), six a side, agents and pathing components off, facing the first step. `ResultsCrowd` drives bob, lean and hop per mood.
  - `Open` also disables, and `Close` restores: every `CivilianManager`'s spawned civilians, every `MovingPlatform`, every `OrderBeacon` object. (Used by the city in Task 6; harmless in the courtyard.) Boost pads need nothing: the reveal's balls are kinematic (Task 5).
  - The banner's text is two world-space TextMeshPro texts using the screen title's font asset and fallbacks; `ResultsMenu` calls `SetTitle(Loc.Get("results.employee"), Loc.Get(ResultsScoreRules.HeadlineKey(mode)))`.
  - Setup in `FinalAreaScene`: instance the prefab where `Podium` stands (about 6.2, 37.7, 29.4), facing the old camera; delete `Podium` and `Podium Grass`; move the two dead trees only if they cross the frame; the `Wide`/`Reveal`/`Winner`/`Group` marks are placed so the fountain statue is left of frame and the mansion front is behind the first step; list the window renderers in `dimWhenOpen`. Leave `ResultsMovementController` and P1 to P4 in the scene as the no-stage fallback.
  - This task keeps today's show (camera clip, cards together). `ResultsMovementController.SpawnPlayers` puts each ball at `StepSpot(RevealRules.Spots(places)[i])` and calls `Open()` when a stage is in the scene; `ResultsMenu.ClearResultsView` calls `Close()`.

- [ ] **Step 1: Failing tests** in `ResultsStageTests` (EditMode, opens the scene without Play Mode, after `EnsureBuilt()`):
  - `Courtyard_HasOneStage_WithFourStepsAndAllMarks`.
  - `Courtyard_OldPodiumIsGone`.
  - `Stage_OpenThenClose_RestoresEverything`: lights, crowd, volume weight, `dimWhenOpen` materials and any disabled component are as before.
  - `Stage_TopStepHoldsTwo`: slots 1 and 2 of step 0 are at least 1.4 m apart and both over the first step's bounds.
  - `Setup_RunTwice_AddsNothingTwice`.
  - `Banner_FitsTheLongestTitle`: for every language, both lines fit the cloth's width.
- [ ] **Step 2:** `bash tools/run-tests.sh ResultsStageTests`; fails to compile.
- [ ] **Step 3: Models.** Write `tools/results-stage/build_models.py`, run Blender headless, import the FBXs (no extra materials, no cameras or lights).
- [ ] **Step 4: Implement `ResultsStage`, `ResultsCrowd`, `ResultsStageSetup`;** wire `ResultsMovementController` and `ResultsMenu` as decided.
- [ ] **Step 5:** `bash tools/run-tests.sh "ResultsStageTests|ResultsScreenTests|MatchRulesPlayTests"`; all pass (update `ResultsScreenTests`' probe to read the stage's spots).
- [ ] **Step 6: Film it.** `bash tools/run-tests.sh ResultsScreenCapture` with golden on and off (both still end in the courtyard at this point). Look at every PNG in the mirror's `Logs/results`: nothing between the camera and any step, no ghost floating or sunk, the winner brightest, the statue not behind the first step. Adjust marks and sizes; re-film.
- [ ] **Step 7: Checkpoint.** Show Ryan two frames.

### Task 4: Cards and prompt ready for a reveal

**Files:**
- Modify: `Assets/Scripts/Menu/ResultsAwardsView.cs`, `Assets/Scripts/Menu/ResultsVoteView.cs`, `tools/strings_en.py` and translations
- Test: the existing cards' test file (find by `ResultsAwardsView.Build`), `Assets/Tests/Editor/ResultsVoteViewTests.cs`

**Interfaces:**
- Produces on `ResultsAwardsView`:

```csharp
public void Prepare(int score, int seat, int place, string player, string money, System.Func<Texture> picture = null); // fills, shows nothing
public void Reveal(int score, bool withScore);     // the card pops up now; without its score the money slot is empty
public void ShowScore(int score);
public void CountUp(int a, int b, float seconds, float stallShare); // both from 0 towards their scores together, stalling at stallShare (0.9) of the lower one
public void FinishCount();                         // both jump to their real text
public bool AwardsHeld { get; set; }               // while true, Show(board, ...) keeps the award blocks hidden; setting false shows them one after another (STAGGER)
public void PlaceUnder(System.Func<int, float?> viewportX); // each card's x from this (null: the old score markers)
public void TooClose(bool on);                     // "results.tooclose", large, top centre; steady under Reduce motion, else a pulse
public void HideScreenTitle();                     // the scene title and the mode headline are not drawn (the banner has them)
```

- `ShowPlayer` stays and means `Prepare` + `Reveal(score, true)` (the no-stage fallback and existing tests).
- `Pack` still closes the row up around the winner; `BOTTOM` grows by `PROMPT_STRIP = 44f`.
- `ResultsVoteView`: `Corner(font, vote)` becomes `Strip(font, vote)`: one line centred along the bottom edge, height 44 at 1080p, prompts side by side, the wait count at its right end. `Build` and `BuildReturn` signatures unchanged.
- New string: `("results.tooclose", "Results: flashed during a close finish's stand-off", "TOO CLOSE TO CALL")`.

- [ ] **Step 1: Failing tests:**
  - `Prepare_ShowsNoCard`; `Reveal_WithoutScore_HidesTheMoney`; `ShowScore_ShowsIt`.
  - `CountUp_StallsBelowBoth_ThenFinishCountShowsTheRealText` (975 and 950: at the end of the count both read under 950; after `FinishCount` they read `$975` and `$950`).
  - `AwardsHeld_KeepsAwardBlocksHidden_UntilReleased` (awards that arrive while held show on release; awards that arrive after release show at once).
  - `PlaceUnder_PutsEachCardAtItsX_AndKeepsThemOnScreen` at 16:9, 21:9 and 4:3.
  - `TooClose_FitsEveryLanguage` (one line, inside the canvas width at 4:3).
  - `Strip_SitsUnderTheCards_AndCoversNoCard` at 16:9 and 4:3, for the vote and the local return.
- [ ] **Step 2:** run them; they fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** `bash tools/run-tests.sh "ResultsAwards|ResultsVote|Breakdown|Localization"`; all pass.
- [ ] **Step 5: Checkpoint.**

### Task 5: The reveal, in the courtyard

**Files:**
- Create: `Assets/Scripts/Menu/ResultsReveal.cs`
- Modify: `Assets/Scripts/Menu/ResultsMenu.cs`, `Assets/Scripts/Management/ResultsMovementController.cs`, `Assets/Scripts/Management/SoundManager.cs`
- Test: `Assets/Tests/Editor/ResultsRevealTests.cs` (EditMode, driven by `Step`), `Assets/Tests/Editor/ResultsRevealPlayTests.cs`

**Interfaces:**
- Consumes: `RevealRules.Plan`, `ResultsStage`, the Task 4 card calls.
- Produces:

```csharp
public class ResultsReveal : MonoBehaviour
{
    public static ResultsReveal Run(ResultsStage stage, Camera camera, ResultsAwardsView cards, RevealPlan plan,
        System.Func<int, Rigidbody> ballOf,        // by finishing index; null = that player is gone
        System.Action<int> arrived,                // a ghost reached its step (start its PodiumPerformer)
        System.Action done);                       // the Hold beat began
    public bool Done { get; }
    public float Clock { get; }
    internal void Step(float deltaTime);           // tests drive it; Update calls it with Time.deltaTime
    public void Stop();                            // ends now, restoring every ball it made kinematic
}
```

- **Decisions:**
  - While the reveal owns a ball it is kinematic; `Stop` and `ResultsMenu.ClearResultsView` restore `isKinematic` as it was. Balls start at `WaitingSpot` and move to `StepSpot` over 0.5 s of their beat (sink 0.2 s, rise through the step 0.3 s) with `Handovers`' happy poof at both ends.
  - Camera: the results camera's Animator is disabled when a stage is present; the camera eases between marks: `Wide` during `Open`, to `Reveal` during `Settle`, to `Winner` for 0.6 s at the `Winner` beat, to `Group` by `Hold`. Under Reduce motion it cuts `Wide` → `Group` at `Settle` and stays.
  - Per beat: `Open` → `Crowd(Waiting)`, `Cue(Murmur)`, `Cue(DrumRoll)`, every ball at its `WaitingSpot`, step lights off. `Reveal` → roam one spotlight along the waiting row for the first 0.8 s, stop on the group's ghosts, `Cue(Spotlight)`, move them, `LightStep`, `cards.Reveal(i, true)`, `Crowd(Cheer)`, `Cue(Cheer)`, `arrived(i)`. `StandOff` → `cards.Reveal(i, false)` for each finalist, both roaming lights swing between them and hold still on them for the last 0.5 s, `Crowd(LeanIn)`; when close also `cards.TooClose(true)`, `cards.CountUp(...)` over the beat, `Cue(DrumSlow)`. `Winner` → `Cue(DrumStop)`, `TooClose(false)`, `FinishCount`, `ShowScore`, winners move first then the rest of the stand-off 0.3 s later, `LightStep(step, true, winner: true)`, `Confetti(true)`, `Crowd(BigCheer)`, `Cue(Cymbal)`, `Cue(BigCheer)`, the results music starts. `Hold` → `cards.AwardsHeld = false`, `done()`.
  - The results music moves from `OnSwapResults` to the `Winner` beat when a stage is present (`SoundManager.PlayResultsTheme` made callable; the match music fades out at Results).
  - `ResultsMenu.UpdateResults` with a stage: `stage.Open()`, `SetTitle`, `cards.HideScreenTitle()`, `cards.AwardsHeld = true`, `cards.PlaceUnder(...)` from `stage.ViewportX`, pictures taken, every card `Prepare`d, then `ResultsReveal.Run`. `PodiumPerformer.On` moves into `arrived`. `QuitDelay`'s work (vote or return prompt, `canQuit = true`) moves into `done`. `RematchCrown.Won` and `ShowAwards()` stay where they are. A second `InitResults` stops the running reveal first.
  - With no stage: today's path, unchanged.

- [ ] **Step 1: Failing tests** in `ResultsRevealTests` (a stage built from the prefab in an empty scene, fake balls, `Step` driven):
  - `FourPlayers_EachCardAppearsAtItsBeat_AndNotBefore` (card 3 hidden at 1.9, shown at 2.9; the finalists' money empty until 6.5).
  - `BallsEndOnTheirSpots` (every ball within 0.05 m of `StepSpot` at `Hold`).
  - `Close_ShowsTooCloseOnlyDuringTheStandOff`.
  - `TieForFirst_BothGoUpTogether`.
  - `Done_OnlyAtHold_AndArrivedOncePerPlayer`.
  - `ALeaverMidReveal_IsSkipped` (`ballOf` returns null for one index from 3.0 s on: no exception, `Done` at `Length`).
  - `ReduceMotion_SameLengthNoPushIn` (the camera is never at the `Winner` mark; `Done` at the same clock).
  - `Stop_RestoresEveryBall`.
- [ ] **Step 2: Failing play tests** in `ResultsRevealPlayTests` (menu scene, four test players, as `ResultsScreenTests.IntoAMatch`):
  - `GoldenOn_TheRevealRuns_ThenThePromptOpens` (`canQuit` false before `Length`, true after; cards all shown; awards on the cards after `Hold`).
  - `ResultsTwice_OneRevealRuns` (raise Results handling twice: one `ResultsReveal`, four `PodiumPerformer`s, four cards).
  - `NoStage_ResultsStillShowAndOpenThePrompt` (the stage object destroyed before the results).
- [ ] **Step 3:** run both; they fail.
- [ ] **Step 4: Implement `ResultsReveal`; rewire `ResultsMenu`.**
- [ ] **Step 5:** `bash tools/run-tests.sh "ResultsReveal|ResultsScreen|ResultsStage|MatchRulesPlayTests|ResultsVote"`; all pass.
- [ ] **Step 6: Film it.** Extend `ResultsScreenCapture` to shoot every 0.5 s from the wipe to `Length + 2` and to take scores as a parameter. Film: ordinary, close, tie for first, three players, two players. Check frame by frame: no score before its reveal, every card under its ghost, the podium never covered, the stand-off readable.
- [ ] **Step 7: Checkpoint.** Show Ryan the ordinary and the close sequence as contact sheets.

### Task 5b: The stage's look, round two (Ryan, 2026-12-21)

Ryan saw the reveal on film and asked for two changes (his words): "I dont love the stone brick texture cause there is already alot of it on screen. Id like the ghosts surrounding the stage to be the same model as the players", then, asked which look, he picked the **awards stage**, and on the crowd: "I want the same ghosts model as the player uses no scooter".

**Files:**
- Modify: `tools/results-stage/build_models.py`, `Assets/Models/Results Stage/Podium.fbx` (rebuilt) and new materials under `Assets/Models/Results Stage/Materials/`, `Assets/Scripts/Editor/ResultsStageSetup.cs` (bump `VERSION`), `Assets/Scripts/Menu/ResultsCrowd.cs`, `Assets/Scripts/Menu/ResultsStage.cs` (only if the horn tone-down or the crowd's hiding needs it), `Assets/Prefabs/Results Stage.prefab` (made by the setup)
- Test: `Assets/Tests/Editor/ResultsStageTests.cs`

**Interfaces:**
- Consumes: everything Tasks 3 to 5 produced. No public signature of `ResultsStage` changes; `ResultsCrowd.Set(CrowdMood)` and `Rest()` keep their meaning, and `Rest()` still puts every crowd member back exactly as it stood.
- Produces: nothing later tasks call by name. Task 6 places this same prefab in the city.

- **Decisions:**
  - **Podium = an awards stage.** Dark polished wood (deep brown, a visible grain, a soft shine), gold trim along every step's top edges and round the base, purple carpet on each step's top (the game's UI purple family, darker than the players' purple ghost so a purple ghost still reads on it). The gold number plaques stay. No stone or brick anywhere on the stage; the base stops being a brick course. Step heights, widths, spots, plaques and the banner keep their sizes and places, so no spot, mark or light moves.
  - The wood, trim and carpet are real materials on the real model: the stage's own material assets under `Assets/Models/Results Stage/Materials/` (for example `Results Wood.mat`, `Results Carpet.mat`; trim may reuse `Results Gold.mat`). Any texture is made by the model script (procedural, baked to a PNG by Blender headless) or is a texture already in the project; nothing is downloaded. `Assets/Materials/Fountain.mat` is no longer used by the stage and is not edited.
  - It must read as wood and carpet under the stage's own lighting at the Wide, Reveal and Group marks: not black, not grey, clearly different from the paving and the fountain. The winner's step stays the brightest thing in the picture.
  - **Crowd = the players' ghost model, no scooter.** Each of the 12 crowd members is the ghost that rides a player's scooter (the ghost under `PlayerAvatar.prefab`; `TitleActor` and `ScooterLook` show how the title screen takes a player avatar apart and dresses it), on its own: no scooter, no wheels, no game scripts, colliders, sounds, lights or trails. Find out how the game already shows this ghost standing without a scooter (look at `Assets/Prefabs/Ghost.prefab`, the customization menu, and the courtyard's mayor and first lady, who wear the player's horn material) and reuse that, rather than inventing a new rig.
  - Dressed in mixed colours and hats from the game's own colour and hat lists (`PlayerColorInformationSO`, `PlayerHatInformationSO`), fixed by the setup (not random at run time, so every machine and every film shows the same crowd). No two neighbours alike. They hover at a ghost's natural height above the paving; no ghost sunk in the ground or cut off at the tail.
  - The pose must not look like holding handlebars. Use the ghost's own animations where they read without a scooter (the animator's hooray and clap for the cheers, a calm idle while waiting); `ResultsCrowd` keeps the sway, lean and hop on the transforms and may add the animator poses per mood. If no standing idle exists, pick the existing pose that reads best standing and say which in the report.
  - The crowd's ghosts have horns: the results' horn tone-down (`HORN_GLOW`, `HORN_PEAK` in `ResultsStage`) must cover them, and `Close` must restore them. Player and crowd must still be told apart at a glance: the crowd stays in the dim wash at the sides, smaller on screen than the players under the spotlights.
  - **The mayor and first lady stay** in the courtyard, standing with the crowd as now (controller's call: Ryan was asked and answered about the crowd's model, not about them; they are the golden round's hosts). The city's wandering pedestrians are still hidden during the results; the civilian prefabs are no longer used by the stage.

- [ ] **Step 1: Failing tests** in `ResultsStageTests`:
  - Replace `Stage_StoneMatchesTheFountain` with `Stage_IsWoodGoldAndCarpet_NoStone`: no renderer of the podium uses `Fountain.mat`; every step has a carpet top, wood faces and gold trim by material; the carpet's base colour is purple (b > g, r > g) and the wood's is brown (r > g > b).
  - `Crowd_IsThePlayersGhost_NoScooter`: all 12 members share the mesh of the ghost in `PlayerAvatar.prefab`; none has a scooter or wheel renderer, a collider, an `AudioSource`, a `Light` or any of the game's own `MonoBehaviour`s beyond what the look needs; no two neighbours wear the same colour and hat.
  - `Crowd_HornsAreTonedDown_AndBackOnClose`: after `Open` every crowd ghost's horn slot is toned down; after `Close` each is exactly as before.
  - Keep `Crowd_BlocksNoStepOrPlaque_FromAnyMark`, `Stage_OpenThenClose_RestoresEverything`, `Setup_RunTwice_AddsNothingTwice` and `Banner_ReadsBright_FromTheGroupMark` passing.
- [ ] **Step 2:** run `ResultsStageTests`; the new tests fail for the right reason.
- [ ] **Step 3: Model and materials.** Change `build_models.py` (trim as its own named parts, carpet tops as their own parts, UVs for the grain), run Blender headless, re-import.
- [ ] **Step 4: Setup and crowd.** `ResultsStageSetup` gives the parts their materials and builds the crowd from the player's ghost; `ResultsCrowd` drives the moods. Bump `VERSION`.
- [ ] **Step 5:** `"ResultsReveal|ResultsScreen|ResultsStage|MatchRulesPlayTests|ResultsVote|ResultsAwards"`; all pass.
- [ ] **Step 6: Film it.** The ordinary and the close case, every 0.5 s, as Task 5 did. Look at every frame: the podium reads as wood, gold and purple carpet; no brick on the stage; the crowd are plainly the players' ghost without scooters, none sunk, floating too high, T-posed or gripping thin air; horns soft; nothing between the camera and any step; players still stand out from the crowd. Adjust and re-film until it does.
- [ ] **Step 7: Checkpoint.** Two close stills (the Group shot and the Wide shot) and the two sheets, for Ryan.

### Task 6: Results in the city, local play

**Files:**
- Modify: `Assets/Scripts/Editor/ResultsStageSetup.cs`, `Assets/Scripts/Management/OrderManager.cs`, `Assets/Scripts/Menu/ResultsMenu.cs`, `Assets/Scripts/Temp/PlaytestLog/PlaytestLog.cs` (comment and any load assumption), the hints' `HintRules.cs`
- Test: `Assets/Tests/Editor/SceneFlowTests.cs`, `MatchRulesPlayTests.cs`, `ModesPlayTests.cs`, `ResultsStageTests.cs`, `HintRulesTests.cs`

**Interfaces:**
- Produces: `OrderManager.ResultsHere` (`internal static bool`): `!HouseRules.Playing.GoldenOn && ResultsStage.InScene != null && ResultsMenu.Instance != null`. `ResultsMenu.WipeThenResults()` (`internal IEnumerator`): plays the wipe in (`HideGame`), waits the wipe's length, then `GameManager.Instance.SetGameState(GameState.Results)`.

- **Decisions:**
  - `PostGameClarity(false)`: the reel's callback is `ResultsHere ? () => StartCoroutine(ResultsMenu.Instance.WipeThenResults()) : () => SceneFlow.Current.LoadFinalOrderScene()`. With no reel the same choice runs at once.
  - Setup in `Design Scene(Main)`: an instance of `Assets/Prefabs/UI/Results Canvas.prefab` with a results camera copied from the courtyard's settings (depth 100, full rect, no target texture, no Animator, disabled until the results) and the stage prefab at the city-centre fountain: start at (36.3, 0, 22) facing north, the camera north of it looking south so the clocktower (36.3, -42.6) is behind the first step and the fountain (36.3, 7.9) is left or right of it. Every spot and mark must be over ground that is not water and at least 6 m from any `Water`-tagged collider; the stage is inactive during play.
  - `HintRules.ShowsIn` is also false in `GameState.Results`.
  - `CutsceneManager.EndForState` and `PlaytestLog` expect a `Loading` state between the round and the results: read both and make each right for a match that goes Begin → Results directly (a test for each if its behaviour changes).
  - `ResultsMenu.InitResults` shows the wipe itself when Results arrives without one (a client, a test).

- [ ] **Step 1: Change the pinned tests first (they fail):**
  - `SceneFlowTests.EndOfTheLastWave_LoadsTheGoldenOrderSceneThroughTheSceneFlow` splits in two: golden on → `FinalOrderLoads == 1`; golden off with a stage → `FinalOrderLoads == 0` and the state becomes Results.
  - `NoStageInTheCity_LoadsTheGoldenScene` (golden off, no `ResultsStage.InScene`) → `FinalOrderLoads == 1`.
  - `MatchRulesPlayTests.NoGoldenOrder_TheLastWaveEndsInTheResults`: the active scene is still the game scene; `ResultsCameraOn`; `ScoresShown` after the reveal; no `Loading` state was applied on the way.
  - `ModesPlayTests` (Infection, Hot Potato): reach Results in the game scene; Hot Potato's cards show places.
  - `ResultsStageTests.City_HasOneStage_OverDryGround` (raycast under every spot and mark; no `Water` collider within 6 m) and `City_StageIsHiddenDuringPlay`.
  - `City_OpenQuietsTheArea_CloseRestoresIt` (wandering civilians, moving platforms, order beacons).
  - `HintRulesTests.ShowsIn_NotInResults`.
  - `GoldenOff_RematchFromTheCity_StartsANewMatch` and `GoldenOff_BackToLobbyFromTheCity_ReachesPlayerSelect` (local).
- [ ] **Step 2:** run them; they fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** `bash tools/run-tests.sh "SceneFlow|MatchRulesPlayTests|ModesPlayTests|ResultsStage|ResultsReveal|HintRules|GameAuthority|LocalMatchSmokeTest|ScreenTourCapture_FilmsTheHud"`; all pass.
- [ ] **Step 5: Film the city** (golden off): ordinary and close, as Task 5 Step 6. Also check: the clocktower behind the first step, no order marker or wandering civilian in frame, no ghost respawning.
- [ ] **Step 6: Checkpoint.** Show Ryan the city frames beside the courtyard's.

### Task 7: Online, both areas

**Files:**
- Modify: `Assets/Scripts/Menu/SceneManager.cs`, `Assets/Scripts/Highlights/HighlightDirector.cs`, `Assets/Scripts/Online/OnlineDriving.cs`
- Test: `Assets/Tests/Editor/OnlineSceneFlowTests.cs`, `OnlineMatchFlowNetworkTests.cs`, `OnlineDrivingNetworkTests.cs`, `HighlightDirectorTests.cs` (existing files; add cases)

**Decisions:**
- `IMatchLoader.LoadHeld(MatchScene.Game)` calls `StartGameLoad(true, reload: GameManager.Instance.MainState == GameState.Results)`, so a rematch from the city's results reloads the game scene on host and clients and `HeldSceneReady` fires.
- `HighlightDirector`: when Results is applied on a machine that is not the authority and `HighlightReel.Playing`, the reel is ended (`End()`), before `ResultsMenu` shows the wipe.
- `OnlineDriving` does not call `Show` for any scooter while `GameManager.Instance.MainState == GameState.Results`: each machine's reveal places every ball. Following resumes with the next state.
- Network test ports: use the next free ones after 7836 (check `docs/testing.md`), and list them there in Task 9.

- [ ] **Step 1: Failing tests:**
  - `Host_RematchFromTheGameScene_LoadsItAgain` and `Client_RematchFromTheGameScene_LoadsItAgain` (`OnlineSceneFlowTests`, fakes: `HeldSceneReady` fires with the game scene already active and the state Results).
  - `LoadHeldGame_DuringAMatch_StillDoesNotReload` (state Begin: the guard holds, as today).
  - `Client_ResultsWhileTheReelPlays_EndsTheReel`.
  - `Results_RemoteScootersStopFollowingTheirOwners` (a remote pose sent during Results moves nothing here; after the state changes it does).
  - `Joining_GoldenOff_TheResultsShowInTheCity_WithNoLoad` (network, game scene: the client's state goes Begin → Results with no `Loading`, its reveal runs, its vote opens).
  - `Hosting_GoldenOff_ARematchFromTheCity_StartsOnEveryMachine` (network).
- [ ] **Step 2:** run them; they fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** `bash tools/run-tests.sh "OnlineSceneFlow|OnlineMatchFlow|OnlineDriving|HighlightDirector|LoadRound|OnlineOrdersNetworkTests|DisconnectsNetworkTests"`; all pass.
- [ ] **Step 5: Checkpoint.**

### Task 8: Sounds (needs Ryan's choices)

**Files:**
- Modify: `Assets/Prefabs/Results Stage.prefab` via `ResultsStageSetup` (clip slots), `Assets/Audio/...` (the project's SFX folder), `docs/` credits list if the project keeps one for CC0 sounds
- Test: `ResultsStageTests`

- [ ] **Step 1: Find candidates.** For each of drum roll (loopable), slow single drum beat, cymbal hit, crowd murmur (loopable), small cheer, big cheer, spotlight clunk, score tick: two or three CC0 candidates with source links and licences.
- [ ] **Step 2: Stop and ask Ryan** to pick or reject each. Nothing is downloaded into the project before his answer.
- [ ] **Step 3: Add the approved clips;** `Cue` volumes balanced so the results music and the cymbal are not clipped (test `Cues_AllHaveClips_AndVolumesInRange`; a cue Ryan rejected stays silent and is listed in the test's allow-list).
- [ ] **Step 4:** `bash tools/run-tests.sh ResultsStageTests`; pass. **Checkpoint.**

### Task 9: Whole-game checks and documents

**Files:**
- Modify: `docs/design/DoA GDD.docx`, `docs/design/DoA TDD.docx`, `docs/testing.md`, `EDITOR-TODO.md`, `Assets/Tests/Editor/ResultsScreenTests.cs`

- [ ] **Step 1: Film the matrix** with `ResultsScreenCapture`: both areas × (2, 3, 4 players) × (ordinary, close, tie for first), plus 21:9 and 4:3 for the four-player ordinary and close cases, plus English, the longest language and a heavily accented one. Check every sheet against the spec's "would make it a failure" list. Fix what fails.
- [ ] **Step 2: Every test:** `bash tools/run-tests.sh`; no failures.
- [ ] **Step 3: GDD** (docx skill, styles kept, contents in step): results section (two areas, the stage, the reveal table, close finishes, ties, the prompt strip), match flow for modes with no golden round, Hot Potato (no score, places by order out, the per-second value removed); replace any figure showing the old podium. Revision History line, minor version bump on the cover.
- [ ] **Step 4: TDD:** the no-load path to the results, `ResultsStage`/`ResultsStageSetup`, `RevealRules`/`ResultsReveal`, the held reload, the client reel ending, remote ghosts at the results, the new tests and ports. Revision History line, minor version bump.
- [ ] **Step 5: `docs/testing.md` and `EDITOR-TODO.md`:** the new tests; an entry for Ryan: run `DoA/Setup/Results Stage` once in the main editor and save both scenes; then a playtest (one local four-player match of each kind, one online match with a rematch from the city's results).
- [ ] **Step 6: Final checkpoint.** Report what was verified on film and by test, and what only a person can check.
