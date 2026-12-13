# Bot Driving and Presence Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bots that drive like a decent player (a bit worse than the user, with catch-up) and that race the user to packages and come after them when they carry.

**Architecture:** New pure classes hold the decisions, each with EditMode tests: `BotLine` (racing line, look-ahead, bend speed, lateral offset), `BotSkill` (skill from the score gap to the best human), `BotClaims` (shared host-wide claims: who hounds which human, who races for which package). `BotBrain` gains drift and skill-scaled corner speed; `BotTactics` gains human weighting. `BotDriver` gathers the scene and applies them. A bot bench (`tools/botbench.py`) records all-bot matches so `tools/analyse_matches.py` can measure before and after.

**Tech Stack:** Unity 2022.3, C#, NUnit tests in `Assets/Tests/Editor` (namespace `DoA.Tests`), `python tools/compile-check.py`, `bash tools/run-tests.sh <filter>`, Python 3 tools.

**Spec:** `docs/superpowers/specs/2026-12-01-bot-driving-and-presence-design.md`

## Global Constraints

- Bots output only pad controls through `IDriveInput` (steer, accelerate, brake, boost, `DriftButton`). No transform or physics hacks; catch-up only moves the skill value.
- Skill: base 0.75, catch-up range 0.6-0.95, 1.0 aims at the user's recorded column. No human seated → base.
- Humans: seats whose `PlayerSlot.IsBot` is false, local or online; best human = best score among those still seated.
- Package racing: at most 2 bots race a human for one package; whether any do is rolled once per package (`CONTEST_CHANCE` 0.55).
- Stealing: one bot hounds a given human at a time unless that bot's `BotTactics.Desperation` ≥ 0.75. Courier never steals. Steals-off turns all stealing off.
- Personalities stay as they are (thief, hunter, courier, unlabelled). Game modes (`BotModeTactics`), golden-round jumps (`JumpAhead`), edge/water caution (`EdgeAhead`) keep working.
- Bots run only where the rules run. No new network messages.
- Success gate (bench, Standard, `Design Scene(Main)`, 3 bots, no human, base skill): falls/min ≤ 0.4; deliveries/min ≥ 1.0; % braking ≤ 4; % drifting ≥ 8; boosts/min ≤ 3.5; gentle and sharp turn speeds within 20% of the user's (27.3 and 24.9 m/s). Then the user's playtest.
- GDD and TDD (`docs/design/*.docx`) updated in the same work (CLAUDE.md), each with a Revision History line and minor version bump.
- Never two test jobs at once (one shared mirror; other sessions use it too). Full EditMode suite ≈ 50 minutes: run by class while working.

## Review Focus

1. **The racing line leaves the road** (smoothing across a river bank or a building corner): the bot must use the raw NavMesh corners for that path instead → Task 2 test `Build_LineThatLeavesTheRoad_IsRejected` plus the driver fallback in Task 4.
2. **A path with 0, 1 or 2 corners** (target right beside the bot): line building and look-ahead must not throw and must aim at the target → Task 2 tests `Build_TwoCorners_StraightLine`, `LookAhead_PastTheEnd_IsTheLastPoint`.
3. **A human leaves mid-match, or every human is gone** → skill falls back to base, claims for that seat are dropped → Task 3 test `For_NoHuman_IsBase`; Task 6 test `Claims_ReleaseSeat_DropsHoundAndContest`.
4. **Round end or rematch leaves claims behind** → `BotClaims.Clear()` on round start → Task 6 test `Clear_ForgetsEverything`, wired in Task 6 step 5.
5. **Drifting while the bot is boosting, reversing or airborne** → no drift press (BallDriving ignores it, and the bot must not hold the button) → Task 4 test `DriftHold_NotWhileBoostingOrReversing`.

---

### Task 1: Drift works for bots, and a bot bench with a "before" baseline

**Files:**
- Create: `tools/botbench.py`
- Modify: `tools/trailer/takes.json` (add take `botbench`), `tools/analyse_matches.py` (accept a folder argument already; add `--bots-only` that prints the bot column against the user's numbers in the spec)
- Modify: `Assets/Scripts/Management/MatchRecorder.cs` only if a `BotDriver`-driven seat is not written as a bot
- Test: `Assets/Tests/Editor/BotDriverPlayTests.cs` (new test `ABot_HoldingDrift_DriftsThroughATurn`)

**Interfaces:**
- Produces: `python tools/botbench.py <label> [--runs N]` → records N (default 3) all-bot Standard matches on the main map with `-recordmatches`, moves their CSVs to `../BotBench/<label>/`, prints `analyse_matches.py ../BotBench/<label>`.

- [ ] **Step 1: Write the failing PlayMode test** `ABot_HoldingDrift_DriftsThroughATurn`: in a match (same setup as `ABot_DrivesToAnOrder_AndPicksItUp`), a test `IDriveInput` stub (inside the test file) steers full right at full throttle and raises `DriftButton(true)` after 1 s at speed; within 1 s `scooter.Drifting` is true; after `DriftButton(false)` it is false.
- [ ] **Step 2:** `bash tools/run-tests.sh BotDriverPlayTests.ABot_HoldingDrift` → expect PASS if drift already works for any `IDriveInput` (this is the spike). If FAIL, find why (`BallDriving.DriftFlag` needs `leftStick != 0`, grounded, not boosting) and record a ruling; if bots cannot drift through the pad path, drop drift from Task 4 and note it.
- [ ] **Step 3:** Online check: `DriveFlags` carries `Drifting`/`DriftRight`/`DriftTier` to clients (`BallDriving` line ~335/354). Confirm by reading that a host-driven scooter's flags are sent whatever its `DriveInput`; ruling in the ledger. No new network code.
- [ ] **Step 4:** Add the `botbench` take (Standard, `seats` 1, all seats bot-driven, `length` short enough for ~3 min, no video needed if record.py allows; otherwise accept the video) and `tools/botbench.py` reusing `tools/trailer/build.py`'s build and `record.py`'s launch with `-recordmatches` added. Make sure every bot-driven seat is labelled `bot` in the CSV; fix `MatchRecorder` if seat 0 comes out `person`.
- [ ] **Step 5:** Build and run `python tools/botbench.py before` (background; ~10 min). Expected: three CSVs in `../BotBench/before/` and a bot column. Save that output into the ledger as the baseline.
- [ ] **Step 6: Commit** — `Bot driving: drift for bots checked, and a bot bench`.

---

### Task 2: The racing line (pure)

**Files:**
- Create: `Assets/Scripts/Player/BotLine.cs`
- Test: `Assets/Tests/Editor/BotLineTests.cs`

**Interfaces:**
- Produces (`public static class BotLine`):
  - `const float KEEP_OFF = 3f; SAMPLE = 2f; MAX_LOOK = 40f; BEND_WINDOW = 8f; BRAKE_SPAN = 60f;`
  - `void Build(IReadOnlyList<Vector3> corners, List<Vector3> line)` — each interior corner moved `KEEP_OFF` m along the outside of its turn (the outer bisector: away from where the turn bends), ends unchanged; then a centripetal Catmull-Rom through those points, sampled every `SAMPLE` m. 0 corners → empty; 1 → that point; 2 → straight samples between them.
  - `bool OnRoad(IReadOnlyList<Vector3> line, Func<Vector3, Vector3, bool> clear)` — true when `clear(a, b)` holds for every consecutive pair (the driver passes a NavMesh raycast).
  - `int Nearest(IReadOnlyList<Vector3> line, Vector3 position, int from)` — index of the nearest line point at or after `from - 2`, searching at most 30 points ahead (flat distance).
  - `Vector3 LookAhead(IReadOnlyList<Vector3> line, int nearest, float distance)` — the point `distance` metres along the line from `line[nearest]`; past the end, the last point.
  - `float LookDistance(float speed, float skill)` — `Mathf.Min(MAX_LOOK, Mathf.Lerp(6f, 10f, skill) + speed * Mathf.Lerp(0.35f, 0.6f, skill))`.
  - `float BendSpeed(IReadOnlyList<Vector3> line, int nearest, float cornerSpeed)` — the lowest `BotBrain.SpeedFor(distanceAlongLine, turn, cornerSpeed)` over points within `BRAKE_SPAN` m ahead, where `turn` is the heading change across a `BEND_WINDOW` m window centred there; `+∞` with no bend.
  - `float Offset(float current, float wanted, float dt)` — eases `current` towards `wanted` at 4 m/s.
  - `float Avoid(Vector3 position, Vector3 forward, float speed, IReadOnlyList<Vector3> rivals)` — the lateral offset wanted (metres, + right): for the nearest rival ahead within `speed * 1.2f + 6f` m and within 2.5 m of straight ahead, `±3` towards the side away from it (left if it is right of centre); else 0.

- [ ] **Step 1: Write the failing tests** (`BotLineTests`), values from the interface above:
  - `Build_RightAngle_CutsTheCornerAndKeepsOff`: corners (0,0,0)→(0,0,30)→(30,0,30); the line point nearest (0,0,30) is ≥ 1 m from it, and the line's total length is < 60 m (the raw polyline's).
  - `Build_TwoCorners_StraightLine`: (0,0,0)→(0,0,10) gives points all with x == 0, first (0,0,0), last (0,0,10), spacing ≤ `SAMPLE` + 0.01.
  - `Build_OneOrNone`: 1 corner → 1 point; 0 → 0 points.
  - `Build_LineThatLeavesTheRoad_IsRejected`: `OnRoad(line, (a,b) => b.x < 1f)` is false for the right-angle line, true with `(a,b) => true`.
  - `LookAhead_WalksAlongTheLine` and `LookAhead_PastTheEnd_IsTheLastPoint`.
  - `LookDistance_GrowsWithSpeedAndSkill_Capped`: (0, 0) → 6; (20, 1) → 22; (100, 1) → 40; (20, 0.75) > (20, 0.5).
  - `BendSpeed_StraightIsUnlimited_HairpinIsSlow`: straight line → `+∞`; a 160° hairpin 10 m ahead with cornerSpeed 15 → < 25.
  - `Avoid_RivalDeadAhead_ShiftsAway` (rival at (0.5,0,10), facing +z, speed 10 → −3), `Avoid_RivalBehindOrWide_Ignored` (0,0,−10) and (6,0,10) → 0.
  - `Offset_EasesAtFourMetresASecond`: (0, 3, 0.5) → 2.
- [ ] **Step 2:** `python tools/compile-check.py` → fails naming `BotLine`. Add `BotBrain.SpeedFor(float distance, float turn, float cornerSpeed)` (existing two-argument one calls it with `CORNER_SPEED`) in this task, since `BendSpeed` uses it.
- [ ] **Step 3:** Implement `BotLine.cs` (+ `.meta` via `bash tools/newmeta.sh`).
- [ ] **Step 4:** `bash tools/run-tests.sh "BotLineTests|BotBrainTests"` → all pass.
- [ ] **Step 5: Commit** — `Bot driving: a racing line with look-ahead, bend speed and room to pass`.

---

### Task 3: Skill and catch-up (pure)

**Files:**
- Create: `Assets/Scripts/Player/BotSkill.cs`
- Test: `Assets/Tests/Editor/BotSkillTests.cs`

**Interfaces:**
- Produces (`public static class BotSkill`):
  - `const float BASE = 0.75f, LOW = 0.6f, HIGH = 0.95f; const int GAP = 200;`
  - `float For(int myScore, int bestHuman, bool anyHuman)` — no human → `BASE`; ahead by g → `Lerp(BASE, LOW, g / GAP)`; behind by g → `Lerp(BASE, HIGH, g / GAP)` (clamped).
  - `float CornerSpeed(float skill)` — `Mathf.Lerp(15f, 24f, skill)` m/s at a right angle (1.0 ≈ the user's sharp-turn speed).
  - `float BoostEvery(float personalityBoostEvery, float skill)` — `personalityBoostEvery * Mathf.Lerp(1.6f, 1f, skill)` (fewer, better boosts at low skill).

- [ ] **Step 1: Failing tests:** `For_NoHuman_IsBase`; `For_Level_IsBase`; `For_FarAhead_IsLow` (300 vs 100 → 0.6); `For_FarBehind_IsHigh` (0 vs 400 → 0.95); `For_HalfGapBehind_IsBetween` (0 vs 100 → 0.85); `CornerSpeed_RisesWithSkill` (0 → 15, 1 → 24); `BoostEvery_LowSkillWaitsLonger`.
- [ ] **Step 2:** Compile-check → fails.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** `bash tools/run-tests.sh BotSkillTests` → pass.
- [ ] **Step 5: Commit** — `Bot driving: skill from the gap to the best human`.

---

### Task 4: BotDriver drives the line (look-ahead, bend speed, drift, boosts, soft re-entry, skill)

**Files:**
- Modify: `Assets/Scripts/Player/BotDriver.cs` (Update ~147-295, `FindPath`, `CornerLimit`, `StraightAhead`), `Assets/Scripts/Player/BotBrain.cs`
- Test: `Assets/Tests/Editor/BotBrainTests.cs`, `Assets/Tests/Editor/BotDriverPlayTests.cs`

**Interfaces:**
- Consumes: Task 2 `BotLine.*`, Task 3 `BotSkill.*`.
- Produces:
  - `BotBrain.DriftHold(bool holding, float speed, float bendAhead, float distanceToBend, float bearing, bool boosting, bool reversing, bool grounded)` — start holding when speed ≥ 14, |bendAhead| ≥ 50°, distanceToBend ≤ 12 m; keep holding while |bearing| ≥ 15°; never while boosting, reversing or not grounded.
  - `BotBrain.BoostClear(float straightAhead, float bendSpeed, float speed)` — straight ≥ `BOOST_DISTANCE` and `bendSpeed` ≥ speed + 10.
  - `BotDriver.Skill` (`public float { get; }`) — this frame's skill (tests, stats).
  - `BotLine.REJOIN_SECONDS = 1f` and `float BotLine.RejoinWeight(float sinceUpset)` = `Clamp01(sinceUpset / REJOIN_SECONDS)` (add to `BotLine`).

Driver behaviour:
1. After `FindPath`, build `line` with `BotLine.Build`; if `!BotLine.OnRoad(line, NavMesh raycast with the Scooter filter)`, use the raw corners as the line (Review Focus 1).
2. Steer at `BotLine.LookAhead(line, nearest, LookDistance(speed, Skill))` plus the current lateral offset (Task 5 fills it; 0 here) along the line's normal. Keep every existing override after it in order: partial-path give-up, `ToRoad`, `JumpAhead`, `EdgeAhead`, the courier dodge, mode targets (`victimBall`, `ModeMatch`): those still replace `Aim` as they do today.
3. Speed: `Pedals(speed, min(BendSpeed(line, nearest, CornerSpeed(Skill)), edge limits, TargetLimit), bearing, ...)` replaces `CornerLimit`.
4. Drift: raise `DriftButton(true/false)` on `DriftHold` changes (remove the `#pragma` around `DriftButton`). If Task 1 ruled drift out, skip.
5. Boost: the existing boost needs `BotBrain.BoostClear(...)` as well, and uses `BotSkill.BoostEvery(profile.BoostEvery, Skill)`; boost-to-hit and jump boosts unchanged.
6. Soft re-entry: on respawn, a hit (`OrderHandler` got-hit event), or flat distance from the line's nearest point > 4 m, set `sinceUpset = 0`; aim = `Vector3.Lerp(position + forward * look, lineAim, RejoinWeight(sinceUpset))`.
7. Skill: `BotSkill.For(myScore, bestHuman, anyHuman)` from the roster (humans: `!slot.IsBot`), refreshed in `Choose`.

- [ ] **Step 1: Failing tests** in `BotBrainTests`: `DriftHold_StartsIntoASharpBendAtSpeed` (false, 18, 70, 10, 0, false, false, true → true), `DriftHold_ReleasesOnTheExit` (true, 18, 0, 50, 5, ... → false), `DriftHold_NotWhileBoostingOrReversing`, `DriftHold_NotSlowOrGentle` (10 m/s or 30° → false), `BoostClear_StraightOnly`; in `BotLineTests`: `RejoinWeight_RampsOverASecond` (0 → 0, 0.5 → 0.5, 2 → 1).
- [ ] **Step 2:** Compile-check → fails.
- [ ] **Step 3:** Implement the `BotBrain`/`BotLine` additions, then the driver behaviour above.
- [ ] **Step 4:** `bash tools/run-tests.sh "BotBrainTests|BotLineTests|BotDriverPlayTests|BotTacticsTests"` → all pass (existing PlayMode bot tests are the regression check for pathing and pickups).
- [ ] **Step 5:** `python tools/botbench.py line` → compare with `before`; ledger both columns. Expected direction: falls, braking and boosts down; turn speeds and deliveries up.
- [ ] **Step 6: Commit** — `Bot driving: bots follow a racing line, look ahead, drift and boost on clear road`.

---

### Task 5: Passing and avoiding rivals

**Files:**
- Modify: `Assets/Scripts/Player/BotDriver.cs`
- Test: `Assets/Tests/Editor/BotLineTests.cs` (Avoid tests already in Task 2), `Assets/Tests/Editor/BotDriverPlayTests.cs`

**Interfaces:**
- Consumes: `BotLine.Avoid`, `BotLine.Offset`.

Each frame: rivals = other seats' scooter positions except its steal victim and its mode chase target; `offset = Offset(offset, Avoid(position, forward, speed, rivals), dt)`; the look-ahead aim shifts by `offset` along the line's right-hand normal at that point. Off when edge caution or a jump is active.

- [ ] **Step 1: Failing PlayMode test** `Bots_PassARivalStoppedOnTheLine`: P2 (a stub `IDriveInput` with no input) is placed on the bot's line 20 m ahead; within 4 s the bot's `Aim` is ≥ 1.5 m to one side of the line at P2, and the bot passes P2 without being stuck (`BotDriver` exposes `internal float Offset` for this).
- [ ] **Step 2:** Run → fails.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** `bash tools/run-tests.sh "BotLineTests|BotDriverPlayTests"` → pass.
- [ ] **Step 5: Commit** — `Bot driving: room to pass rivals instead of piling in`.

---

### Task 6: Presence: racing humans for packages, hounding humans who carry

**Files:**
- Create: `Assets/Scripts/Player/BotClaims.cs`
- Modify: `Assets/Scripts/Player/BotTactics.cs`, `Assets/Scripts/Player/BotPersonality.cs`, `Assets/Scripts/Player/BotDriver.cs` (`Choose`)
- Test: `Assets/Tests/Editor/BotClaimsTests.cs`, `Assets/Tests/Editor/BotTacticsTests.cs`, `Assets/Tests/Editor/BotPersonalityTests.cs`

**Interfaces:**
- Produces:
  - `public static class BotClaims` (host-wide, all bots on this machine): `const float CONTEST_CHANCE = 0.55f; const int MAX_CONTENDERS = 2; const float HOUND_DESPERATE = 0.75f;`
    - `bool ContestOpen(int orderKey, Func<float> roll)` — rolled once per order key and remembered (true when `roll() < CONTEST_CHANCE`).
    - `bool Join(int orderKey, int botSeat)` — true when already joined or fewer than `MAX_CONTENDERS` have; `void Leave(int botSeat)`.
    - `bool HoundedByOther(int humanSeat, int botSeat)`; `void Hound(int botSeat, int humanSeat)`; `void Unhound(int botSeat)`.
    - `void ReleaseSeat(int seat)` (as bot or as human); `void Clear()`.
  - `public static class BotContest`: `int HeadingFor(Vector3 humanPos, Vector3 humanVelocity, IReadOnlyList<Vector3> orders)` — the order within 120 m with the smallest angle to the human's velocity, angle ≤ 35° and speed ≥ 5 m/s, else -1; `bool CanContest(float myDistance, float humanDistance)` — `myDistance <= humanDistance * 1.3f + 10f`. (Same file as `BotClaims`.)
  - `BotOption` gains `bool VictimHuman; bool Hounded; bool Contested;` (`Contested`: a human is heading for this order, the contest is open and this bot may join).
  - `BotProfile` gains `float ContestBonus` (thief 1.3, hunter 1.3, courier 1.8) and `float HumanBigAppetite` (thief 0, hunter 1, courier 0).
  - `BotTactics.HUMAN_BONUS = 1.5f`. `Score`: an order with `Contested` × `ContestBonus` on its value; a steal from `VictimHuman` × `HUMAN_BONUS`; a hunter's appetite is at least `HumanBigAppetite` for a human carrying something big (Golden or Worth ≥ `StealValueRules.HARD`); a `Hounded` victim is −∞ unless desperation ≥ `HOUND_DESPERATE`.

Driver (`Choose`): fill `VictimHuman` (`!slot.IsBot`), `Hounded` (`BotClaims.HoundedByOther`), `Contested` (for each human, `HeadingFor`; if it's this order, `ContestOpen(order.Key, () => Random.value)` and `CanContest`); after picking, `Hound`/`Unhound` and `Join`/`Leave` to match the pick. `BotClaims.Clear()` when a round starts (the bot's `inRound` false → true edge) and `ReleaseSeat` when a seat empties.

- [ ] **Step 1: Failing tests:**
  - `BotClaimsTests`: `ContestOpen_RolledOncePerOrder` (roll 0.1 → true, then roll 0.9 for the same key → still true; a new key with 0.9 → false), `Join_AtMostTwo`, `Hound_OneBotPerHuman`, `Claims_ReleaseSeat_DropsHoundAndContest`, `Clear_ForgetsEverything`, `HeadingFor_FacingAndClosing` (human at origin moving +z at 10 m/s, orders at (0,0,50) and (50,0,0) → 0), `HeadingFor_Stopped_None`, `CanContest_FirstOrNearlyFirst`.
  - `BotTacticsTests`: `Steal_HumanPreferredOverBot`, `Hunter_RobsAHumanCarryingBig_EvenWhenLevel`, `Hunter_LeavesAHumanCarryingSmall_WhenLevel`, `Courier_NeverStealsFromHumans`, `Hounded_OffLimits_UnlessDesperate`, `Contested_Order_ScoresHigher_MostForTheCourier`, `StealsOff_NoStealsFromHumans`.
  - `BotPersonalityTests`: `Profiles_ContestBonus_CourierMost`.
- [ ] **Step 2:** Compile-check → fails.
- [ ] **Step 3:** Implement `BotClaims.cs` (+meta), the `BotTactics`/`BotPersonality` changes, then the driver wiring.
- [ ] **Step 4:** `bash tools/run-tests.sh "BotClaimsTests|BotTacticsTests|BotPersonalityTests|BotDriverPlayTests"` → pass.
- [ ] **Step 5: Commit** — `Bot presence: bots race humans for packages and hound humans who carry`.

---

### Task 7: Tune to the gate, docs, full run, review

**Files:**
- Modify: tuning constants only (`BotSkill`, `BotLine`, `BotBrain`, `BotPersonality`); `docs/design/DoA GDD.docx`, `docs/design/DoA TDD.docx`; `EDITOR-TODO.md` (playtest section).

- [ ] **Step 1:** `python tools/botbench.py tuned-1`; compare with the Global Constraints gate. Change one constant group at a time, re-bench, ledger each run. Stop when the gate passes or after 6 rounds; report any measure still missing it.
- [ ] **Step 2:** GDD (docx skill, keep styles): what players see from bots (racing line driving, drift, catch-up a bit below the player, racing for packages, hounding carriers, one at a time, up to two racers). TDD: `BotLine`, `BotSkill`, `BotClaims`, bot bench and `analyse_matches.py`. Revision History line + minor version bump on each cover.
- [ ] **Step 3:** `EDITOR-TODO.md` playtest section (short bullets): solo with 3 bots, Standard; feel bots racing you for packages (not every time, never more than two); carry something and get chased by one bot; pull ahead and see them sharpen; check falls into water are rare; note anything that feels unfair.
- [ ] **Step 4:** `bash tools/run-tests.sh` (background, ~50 min) → 0 failed.
- [ ] **Step 5:** Code review per the user's preference (4 Sonnet reviewers, medium effort, via Workflow); fix Critical/Important one at a time with a failing test first.
- [ ] **Step 6: Commit** — `Bot driving: tuned to the bench, docs and playtest checklist`.
