# Bot Look-ahead Driver Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bots that drive at the user's pace by trying input plans in a fast copy of the scooter's handling and taking the best, so drifting, holding for the boost and counter-steering come out of the handling maths.

**Architecture:** `ScooterModel` (pure) steps a small scooter state from pad inputs, using tuning read from the live `BallDriving` plus a few slide constants fitted to the user's recordings. `BotPlanner` (pure, with a road-check callback) rolls 30 to 40 candidate input plans through the model 1.5 s ahead and scores them along the bot's racing line. `BotDriver` keeps target choice, pathing and its safety nets, and asks the planner for steer, pedals, drift and cruise boost behind a switch; the old driving block stays until the user's playtest accepts the new one.

**Tech Stack:** Unity 2022.3, C#, NUnit tests in `Assets/Tests/Editor` (namespace `DoA.Tests`), `python tools/compile-check.py`, `bash tools/run-tests.sh <filter>`, Python 3 tools (`tools/analyse_matches.py`, `tools/botbench.py`).

**Spec:** `docs/superpowers/specs/2026-12-01-bot-lookahead-driver-design.md`

## Global Constraints

- Bots act only through `IDriveInput` (Steer, Accelerate, Brake, `DriftButton`, `BoostButton`). No transform or physics changes, no advantage a player lacks.
- Bots never ease off: in planner mode every bot drives at strength 1 whatever the score. Strength below 1 is for tests and the bench only.
- No hand-set corner speed in planner mode. `BotSkill.CornerSpeed` is not used by the planner.
- Every tuning value the model shares with the scooter is read from the live `BallDriving` and `MatchPhysics`, never copied as a constant. Only the fitted slide constants are fixed.
- The planner runs only while grounded. Jumps (`JumpAhead`), back-out (`BotStuck`), backing round and the boost into a steal victim stay as they are and override the planner while active.
- In planner mode the old drift rules (`BotBrain.DriftHold`, `WaterNear`, the 2 s cap) are not applied. `EdgeAhead` takes over only when every plan is ruled out or the bot is off the road.
- A plan that leaves the road toward water is ruled out. Toward a wall, or a drop that is not water, is a heavy cost.
- Planner defaults: horizon 1.5 s, step 0.05 s, re-plan every 0.1 s, bots staggered so no two plan in the same frame.
- Fit target: replaying a clip's recorded inputs, position error after 1.5 s is 2 m or less at the median and 4 m or less at the worst clip, on flat road. **If the fit misses this at every horizon of 0.8 s or more, stop and report to the user.**
- Cost budget: 0.3 ms a frame per bot, averaged, in a three-bot match.
- Success gate (bench, Standard, `Design Scene(Main)`, strength 1): average speed ≥ 23 m/s; sharp-turn speed ≥ 21 m/s; full throttle ≥ 90%; drift boosts/min ≥ 8; drift time counter-steering ≥ 8%; falls/min ≤ 0.3.
- No new package, sound or UI.
- GDD and TDD (`docs/design/*.docx`) updated in the same work, each with a Revision History line and a minor version bump (GDD 3.30 → 3.31, TDD 3.37 → 3.38; check the covers first).
- Never two test jobs at once (one shared mirror; other sessions use it too). Full EditMode suite ≈ 50 minutes: run by class while working.
- Not in this plan: deleting the old driving block, `BotSkill` and their tests. That follows the user's playtest.

## Review Focus

1. **The bot is bumped, spun out or respawned mid-plan** (its real state jumps away from the plan): the carried plan must be dropped and a fresh one made from the real state → Task 5 test `Plan_StateJumped_DropsCarriedPlan`; Task 6 re-plans at once on `Upset`.
2. **The game ends a drift the bot thinks it is holding** (speed under 6 m/s, throttle lifted, a hit): the bot must let go of the button and plan from "not drifting" → Task 6 test `Planner_GameDroppedDrift_ReleasesButton`.
3. **A racing line with fewer than two points, or the bot at its end** (target right beside it): the planner reports no plan and the driver aims at the target as today → Task 5 test `Plan_LineTooShort_IsInvalid`.
4. **Handling changes under it** (Speed mutator, golden order or Mother Lode carried, a designer edits the prefab): model and bend table follow → Task 2 test `Step_SpeedScale_RaisesTopSpeedAndTurn`; Task 4 test `Speeds_TuningChanged_Rebuilds`.
5. **A long frame** (a hitch longer than the re-plan interval or the model step): the model sub-steps and the driver re-plans, with no skipped release → Task 2 test `Step_LongDt_MatchesManySmallSteps`.

---

### Task 1: Recorder and analyser count drift boosts and log the model's start state

**Files:**
- Modify: `Assets/Scripts/Player/BallDriving.cs`, `Assets/Scripts/Management/MatchRecorder.cs`, `tools/analyse_matches.py`
- Test: `Assets/Tests/Editor/MatchRecordTests.cs` (create if absent)

**Interfaces:**
- Produces on `BallDriving` (read-only): `int DriftDirection`, `float DriftPoints`, `int DriftTier`, `float ModelYaw` (the model's yaw relative to the control object, degrees; 0 = straight), `bool BoostReady` (`boostAble`).
- Produces: `MatchRecord.Sample(...)` with five extra trailing arguments `int driftSide, float driftPoints, int driftTier, float modelYaw, bool boostReady`, written as five extra columns at the row's end (columns 20 to 24, 1-based); `MatchRecord.Rate(float averageFps)` returning `"f,<fps>"`, written once as the file closes.
- Produces in the analyser: rows `drift boosts per minute` and `% of drift counter-steering` in both columns.

- [ ] **Step 1:** Write tests `Sample_EndsWithDriftSidePointsTierYawAndBoostReady` (a sample with side −1, points 45.5, tier 1, yaw 12.25, ready true ends `,-1,45.5,1,12.25,1`) and `Rate_IsAnFLine` (`MatchRecord.Rate(143.6f)` is `"f,143.6"`).
- [ ] **Step 2:** `bash tools/run-tests.sh MatchRecordTests` → fails to compile on the new arguments.
- [ ] **Step 3:** Add the accessors, the arguments, and the recorder's frame counting; pass the new values at `MatchRecorder.cs:190`.
- [ ] **Step 4:** Run again → pass.
- [ ] **Step 5:** Analyser: read rows of 19 or 24 columns. A drift boost is a sample where `drifting` goes 1 → 0 and the previous sample's tier column is above 0; for 19-column rows estimate the tier by integrating `1.2 + 40 × strength` per second, with strength mapped from the stick as 0.3 / 1.4 by drift side (side = sign of the first off-centre stick in the drift) and thresholds 30, 60, 90. Counter-steering is drift time with `stick × side < −0.2`. Ignore `f` lines elsewhere; print the frame rate in the per-file line.
- [ ] **Step 6:** `python tools/analyse_matches.py` over the existing matches → the new rows print, about 10 and 14% for the person on the five 2026-12-01 files.
- [ ] **Step 7:** Commit `Match recorder: drift side, charge, tier, model yaw, boost ready and frame rate; analyser counts drift boosts`.

### Task 2: `ScooterModel`, the fast copy of the handling

**Files:**
- Create: `Assets/Scripts/Player/ScooterModel.cs` (holds `ScooterTuning`, `ScooterFit`, `ScooterState`, `ScooterInput`, `ScooterModel`)
- Modify: `Assets/Scripts/Player/BallDriving.cs` (add `public ScooterTuning Tuning()`)
- Test: `Assets/Tests/Editor/ScooterModelTests.cs`

**Interfaces:**
- Produces:

```csharp
public struct ScooterTuning   // every field read from BallDriving / MatchPhysics by BallDriving.Tuning()
{
    public float AccelerationPower, SteeringPower, BoostingSteerModifier, BoostPower, BoostDuration, BoostRecharge;
    public float DriftTurnScalar, DriftTurnMinimum, DriftSidewaysScalar, DriftBoostThreshold, DriftBoostMode;
    public float DriftBoost1, DriftBoost2, DriftBoost3;
    public float Drag, BoostingDrag;          // startingDrag, boostingDrag
    public float ForceScale;                  // SpeedScale × ModeForce × golden × lode multipliers, as FixedUpdate applies them
    public float TurnScale;                   // MatchPhysics.TurnScale
    public float TopSpeed => AccelerationPower * ForceScale * 0.35f;   // scaledVelocityMax; golden/lode excluded as in the game
}
public struct ScooterFit { public float FacingLag, Grip, DriftGrip, DragScale; public static readonly ScooterFit Default; }
public struct ScooterState
{
    public Vector2 Position, Velocity;        // x, z
    public float Heading, ModelYaw;           // degrees
    public int DriftSide;                     // 0 = not drifting
    public float DriftPoints, BoostLeft, BoostRechargeLeft;   // tier: ScooterModel.Tier(DriftPoints, tuning.DriftBoostThreshold)
}
public struct ScooterInput { public float Steer, Accelerate, Brake; public bool Drift, Boost; }
public static class ScooterModel
{
    public const float SUBSTEP = 0.02f;
    public static void Step(ref ScooterState state, in ScooterInput input, in ScooterTuning tuning, in ScooterFit fit, float dt);
    public static int Tier(float driftPoints, float threshold);
    public static float DriftStrength(float steer, int side, in ScooterTuning tuning);   // 0.3 .. 1.4 with the prefab's values
}
```

- [ ] **Step 1:** Write the tests, using a tuning with the PlayerAvatar prefab's values (acceleration 47, steering 170, drift scalar 1.4, minimum 0.3, sideways 3, threshold 30, mode 0.4, drift boosts 800 / 1200 / 1600, boost 60 for 1.6 s, recharge 3, boosting steer 0.4, scales 1):
  - `DriftStrength_FullIn_Neutral_Counter` → 1.4, 0.85, 0.3 for side +1 with stick 1, 0, −1, and mirrored for side −1.
  - `Step_DriftCharge_ReachesTiersOnTime` → holding a drift full in, tier 1 between 0.50 and 0.56 s and tier 3 between 1.55 and 1.61 s; neutral, tier 1 between 0.83 and 0.89 s; full counter, tier 1 between 2.24 and 2.32 s.
  - `Step_TurnRate_FollowsSpeedCurve` → at a held speed `v`, heading changes by `stick × 170 × (1.65p / ((2p − 1)² + 1))` degrees a second, `p = v / 16.45`, checked at 8, 16 and 24 m/s within 2%.
  - `Step_Boosting_CutsSteeringTo40Percent`.
  - `Step_DriftRelease_WithTier_CutsSpeedThenAdds` → from 24 m/s straight, releasing at tier 1 gives 0.65 × 24 + 800 × 0.02 = 31.6 m/s along the heading in that step (within 0.5); at tier 0 no change beyond normal drive.
  - `Step_Drift_EndsUnderSixMetresASecond` and `Step_Drift_EndsWhenThrottleLifted` (throttle under 0.05), both with no boost paid.
  - `Step_DriftNeedsStickOffCentre` → `Drift` with stick 0 does not start one; the side is the stick's sign when it starts and does not change while held.
  - `Step_NoBoostWhileDrifting` and `Step_NoDriftWhileBoosting`.
  - `Step_Boost_LastsItsDurationThenRecharges` → 1.6 s, then not available again for 3 s.
  - `Step_SpeedScale_RaisesTopSpeedAndTurn` → `ForceScale` 1.5 raises `TopSpeed` to 24.675 and the steady flat-out speed rises with it.
  - `Step_LongDt_MatchesManySmallSteps` → one `Step` of 0.25 s ends within 0.05 m and 0.5° of thirteen steps that sum to 0.25 s, including a drift release inside it.
- [ ] **Step 2:** `bash tools/run-tests.sh ScooterModelTests` → fails to compile.
- [ ] **Step 3:** Implement. `Step` splits `dt` into sub-steps of at most `SUBSTEP`. Each sub-step, in this order, mirroring `BallDriving.Update` then `FixedUpdate`:
  1. Start, keep or end the drift (rules above; a release with tier above 0 sets a "pay boost" flag for this sub-step).
  2. Start a horn boost if asked, allowed and recharged; count down `BoostLeft` / `BoostRechargeLeft`.
  3. Turn the heading: drifting, `SteeringPower × side × DriftStrength × curve(speed, TopSpeed)`; otherwise `Steer × SteeringPower × curve(speed, TopSpeed + (boosting ? BoostPower × 0.35 : 0)) × (boosting ? BoostingSteerModifier : 1)`; all times `TurnScale`. Add drift points `(2 × (1 − mode) + strength × mode × 100) × dt`.
  4. Move `ModelYaw` toward `Steer × BallDriving.STEERING_MODEL_ROTATION × curve(speed, TopSpeed) × (boosting ? BoostingSteerModifier : 1)` (make that constant `internal`) with time constant `fit.FacingLag` seconds.
  5. Force: `AccelerationPower × max(Accelerate − Brake, 0)` (boosting: `AccelerationPower`), plus the boost burst on its first sub-step, times `ForceScale`; direction is heading + `ModelYaw` normally, heading when paying a drift boost, and `normalize(DriftSidewaysScalar × forward ∓ right)` while drifting. A drift boost first multiplies velocity by 0.65, then adds `DriftBoostN × 0.02 × ForceScale` along the heading.
  6. Slide: the part of velocity across the force direction decays at `fit.Grip` (drifting: `fit.DriftGrip`) per second. Drag: velocity decays at `Drag × fit.DragScale × (1 + clamp01(1 − speed / 20))` per second, or `BoostingDrag × fit.DragScale` while boosting. Braking adds decay in proportion to `Brake`.
  7. Advance position.

  `ScooterFit.Default` starts as `FacingLag 0.08, Grip 6, DriftGrip 3, DragScale 1`; Task 3 replaces the numbers.
- [ ] **Step 4:** Run again → pass. `python tools/compile-check.py` → clean.
- [ ] **Step 5:** Commit `ScooterModel: a fast copy of the scooter's handling, with tests`.

### Task 3: Fit the model to the user's driving, and prove it

**Files:**
- Create: `tools/make_clips.py`, `Assets/Tests/Editor/Fixtures/ScooterClips/*.csv`, `Assets/Tests/Editor/ScooterFitTests.cs`
- Modify: `Assets/Scripts/Player/ScooterModel.cs` (`ScooterFit.Default` values)

**Interfaces:**
- Consumes: `ScooterModel.Step`, `ScooterTuning`, `ScooterFit` (Task 2); the recordings in `%USERPROFILE%\AppData\LocalLow\The Boo Crew\Dead on Arrival\matches`.
- Produces: `ScooterFit.Default` fitted; `ScooterFitTests.ReplayError(clip, fit, seconds)` used again in Task 7; constants `ScooterFit.MEDIAN_ERROR`, `ScooterFit.WORST_ERROR` (the model's measured error in metres at the trusted horizon, for the planner's edge margin) and `ScooterFit.TRUSTED_HORIZON` (seconds; 1.5 when the fit target is met at 1.5 s).

- [ ] **Step 1:** `tools/make_clips.py`: from person seats in Standard main-round files, cut 3 s clips (30 samples) that are grounded throughout, start not drifting and not boosting, have no `fell` or `robbed` event inside, and whose height changes by under 0.5 m. Keep 8 of each kind: straight flat out; a sharp bend with no drift; a drift held full in; a drift with at least 0.3 s of counter-steer; a drift release that pays a boost; a horn boost. Write each as the raw `s` rows under a one-line header naming the kind and source file.
- [ ] **Step 2:** Run it; check 48 clips land in the fixtures folder (fewer of a kind is acceptable if the recordings have fewer; note the counts in the commit).
- [ ] **Step 3:** Write `ScooterFitTests`:
  - `ReplayError` starts the model from a clip's first sample (position, velocity, heading; no drift, no boost), feeds each sample's stick, pedals, and `Drift` / `Boost` taken from the recorded `drifting` / `boosting` flags' rising and falling edges, with the prefab tuning from Task 2's tests, and returns the distance between model and recording at the given time.
  - `[Explicit] Search_PrintsBestFit` → coordinate search over `FacingLag` 0.02 to 0.3, `Grip` 1 to 20, `DriftGrip` 0.5 to 10, `DragScale` 0.6 to 1.4, minimising the summed error at 0.5, 1.0 and 1.5 s over all clips; logs the best four numbers and the median and worst error at 1.5 s.
  - `Replay_After1Point5Seconds_MedianWithin2m_WorstWithin4m` using `ScooterFit.Default`.
- [ ] **Step 4:** Run `Search_PrintsBestFit`; put its numbers into `ScooterFit.Default`, `MEDIAN_ERROR`, `WORST_ERROR`, and set `TRUSTED_HORIZON` to 1.5.
- [ ] **Step 5:** `bash tools/run-tests.sh ScooterFitTests` → the replay test passes. **If it fails:** try a better slide form (the spec leaves the form to the builder), then horizons 1.2, 1.0, 0.8 s; set `ScooterFit.TRUSTED_HORIZON` to the longest that passes (the planner's horizon is capped by it) and make the replay test use it. If none passes, stop and report the error table to the user.
- [ ] **Step 6:** Commit `ScooterModel fitted to the user's recorded driving; replay clips and fit test`.

### Task 4: Bend speeds from the model, not from a skill number

**Files:**
- Create: `Assets/Scripts/Player/BotBends.cs`
- Modify: `Assets/Scripts/Player/BotLine.cs` (overload), `Assets/Scripts/Player/BotBrain.cs` (overload)
- Test: `Assets/Tests/Editor/BotBendsTests.cs`, `Assets/Tests/Editor/BotLineTests.cs`

**Interfaces:**
- Consumes: `ScooterModel`, `ScooterTuning`, `ScooterFit` (Task 2).
- Produces:

```csharp
public sealed class BotBends
{
    public const float ROAD_HALF_WIDTH = 5f;   // a "road of normal width": the plan may run this far wide of the bend's line
    public static readonly float[] TURNS = { 30f, 60f, 90f, 120f, 150f, 180f };
    public BotBends(in ScooterTuning tuning, in ScooterFit fit);
    public bool Matches(in ScooterTuning tuning);     // false when any tuning field differs: build a new one
    public float SpeedAt(float turnDegrees);          // highest entry speed that makes the bend, interpolated; TopSpeed-capped below 30°
}
// BotLine: public static float BendSpeed(IReadOnlyList<Vector3> line, int nearest, Func<float, float> speedAtBend)
// BotBrain: public static float SpeedFor(float distance, float turn, Func<float, float> speedAtBend)
```

- [ ] **Step 1:** Tests: `SpeedAt_SharperBend_IsNeverFaster` (non-increasing over `TURNS`); `SpeedAt_90Degrees_IsAtLeast20` with the prefab tuning and fitted constants (the user takes sharp turns at 23.8 m/s); `SpeedAt_GentleBend_IsTopSpeedOrMore`; `Speeds_TuningChanged_Rebuilds` (`Matches` false after `ForceScale` 1.5, and the new table's 90° speed is higher); `BendSpeed_WithTable_UsesIt` in `BotLineTests` (a line with one 90° bend 30 m ahead returns `SpeedFor(30, 90, table)`).
- [ ] **Step 2:** Run → fail to compile.
- [ ] **Step 3:** Implement. For each turn in `TURNS`, bisect entry speed between 6 m/s and `TopSpeed × 2`: a speed "makes the bend" if any of these input schedules, rolled through the model for 3 s around a bend of that angle with an 8 m arc, never goes further than `ROAD_HALF_WIDTH` from the bend's line: steer full in; brake then steer; drift full in; drift in then counter. The existing `SpeedFor(distance, turn, cornerSpeed)` keeps its braking-distance shape; the new overload takes the at-bend speed from the function instead of from `cornerSpeed`.
- [ ] **Step 4:** Run `BotBendsTests` and `BotLineTests` → pass.
- [ ] **Step 5:** Commit `Bend speeds worked out from the scooter model`.

### Task 5: `BotPlanner`

**Files:**
- Create: `Assets/Scripts/Player/BotPlanner.cs`
- Test: `Assets/Tests/Editor/BotPlannerTests.cs`

**Interfaces:**
- Consumes: Tasks 2 and 4.
- Produces:

```csharp
public enum RoadHit { Clear, Wall, Water }
public struct PlanShape
{
    public float SteerA, SteerB, SwitchAt;   // stick before and after SwitchAt seconds
    public int DriftSide;                    // 0 = no drift; else the side it holds
    public float ReleaseAt;                  // seconds; infinity = held past the horizon
    public float Accelerate, Brake;
    public bool Boost;
    public ScooterInput At(float t);
}
public sealed class BotPlanner
{
    public const float HORIZON = 1.5f, STEP = 0.05f, REPLAN_FAST = 0.1f, REPLAN_SLOW = 0.3f, HORIZON_LEAST = 0.6f;
    public const float ROAD_CHECK_EVERY = 0.3f, JUMPED = 3f;
    // Scoring weights, in metres of progress (starting values; Task 7 tunes them)
    public const float W_END_SPEED = 0.5f, W_CHARGE = 0.1f, W_OVERSPEED = 2f, W_HEADING = 0.05f, W_OFF_LINE = 0.5f, WALL_COST = 30f, KEEP_BONUS = 1f;
    public bool HasPlan { get; }
    public float Score { get; }                       // the chosen plan's
    public int Candidates { get; }                    // how many were rolled last time (tests, profiling)
    public float ReplanEvery(float strength);         // REPLAN_SLOW at 0 → REPLAN_FAST at 1
    public static int MaxTier(float strength);        // 0 below 0.25, 1 below 0.5, 2 below 0.8, else 3
    /// Chooses a plan from the real state. False (and HasPlan false) when the line is too short or every plan is ruled out
    public bool Plan(in ScooterState now, in ScooterTuning tuning, in ScooterFit fit, IReadOnlyList<Vector3> line, int nearest,
                     float lateral, BotBends bends, Func<Vector3, Vector3, RoadHit> road, float strength, float roadY);
    public ScooterInput Input(float sincePlan);       // the chosen plan's inputs this long after Plan
    public void Drop();                               // forget the carried plan
}
```

- [ ] **Step 1:** Tests, on lines built by hand, the prefab tuning, fitted constants, a `road` callback over a simple corridor (walls or water at ±6 m of the line):
  - `Plan_Straight_FullThrottleNoStick` (|steer| ≤ 0.1, accelerate 1, brake 0, no drift).
  - `Plan_Straight_BoostsWhenCharged_NotWhenWaterWithin70m` (keep the old 70 m water rule's intent: a boost plan whose path within the horizon is clear but whose straight continuation meets water inside 70 m is not chosen).
  - `Plan_SharpBendAtSpeed_StartsDriftIntoIt` (90° right bend 15 m ahead at 24 m/s → `Drift` true with steer > 0).
  - `Plan_MidDrift_GentleBend_CounterSteers` (drifting right on a line that bends 15° right over 30 m → steer < −0.2 and still drifting).
  - `Plan_MidDrift_ReleasesOnceTierReached_AndStraightAhead` (drift points just over the top allowed tier's threshold, straight line ahead → `Drift` false now).
  - `Plan_Strength0_NeverDrifts`; `MaxTier_ByStrength` (0, 1, 2, 3 at 0.1, 0.3, 0.6, 1).
  - `Plan_NeverCrossesWater` (water on the outside of a bend: over 200 random starts no chosen plan's rollout crosses it; fixed seed).
  - `Plan_AllRuledOut_ReturnsFalse` (water on every side within 2 m).
  - `Plan_LineTooShort_IsInvalid` (0 or 1 points, or `nearest` at the last point).
  - `Plan_StateJumped_DropsCarriedPlan` (second `Plan` from a position `JUMPED` or more from where the carried plan predicted → the carried plan gets no `KEEP_BONUS`).
  - `Plan_NearEqualPlans_KeepsTheCarriedOne`.
  - `Plan_RespectsLateralOffset` (lateral +3 m → the chosen rollout ends right of the line).
  - `Plan_CandidateCount_IsAtMost40`.
- [ ] **Step 2:** `bash tools/run-tests.sh BotPlannerTests` → fails to compile.
- [ ] **Step 3:** Implement.
  - Candidates. Not drifting: stick −1, −0.5, 0, 0.5, 1 at full throttle; stick ±1 with throttle 0; stick ±1 with brake 1; for each side, drift with (in), (neutral), (counter), (in then counter at 0.5 s), each held, plus (in) released at 0.6, 1.0 and 1.6 s capped to the horizon; boost with stick −0.5, 0, 0.5 when recharged. Already drifting: that side only, with holds and releases at 0, 0.3, 0.6, 1.0 s. Plus the carried plan shifted by the time since it was made. Drift candidates are dropped when `MaxTier(strength)` is 0, and release times are dropped to fit the count under strength.
  - Horizon `Lerp(HORIZON_LEAST, min(HORIZON, ScooterFit.TRUSTED_HORIZON), strength)`.
  - Roll each with `ScooterModel.Step` at `STEP`. Every `ROAD_CHECK_EVERY` call `road(previousCheckedPoint, point)` at height `roadY`, widening the end point outward by `ScooterFit.MEDIAN_ERROR × (t / horizon)`: `Water` rules the plan out, `Wall` adds `WALL_COST` once.
  - Score = progress along the line (arc length from `nearest` to the end point's nearest line point, line shifted right by `lateral`) + `W_END_SPEED × end speed along the line` + `W_CHARGE × min(drift points, MaxTier × threshold)` if still drifting at the end − `W_OVERSPEED × max(0, end speed − BotLine.BendSpeed(line, endNearest, bends.SpeedAt))` − `W_HEADING × |end heading − line heading there|` − `W_OFF_LINE × max(0, distance from line − 3)` + `KEEP_BONUS` for the carried plan.
  - No allocation per call: candidate and state buffers are fields.
- [ ] **Step 4:** Run → pass. `python tools/compile-check.py` → clean.
- [ ] **Step 5:** Commit `BotPlanner: rolls input plans through the scooter model and takes the best`.

### Task 6: `BotDriver` drives by the planner, behind a switch

**Files:**
- Modify: `Assets/Scripts/Player/BotDriver.cs` (the driving block, about lines 353 to 422, and `Drift`), `tools/botbench.py`, `tools/trailer/takes.json`, and wherever the `recordmatches` take key becomes a command-line switch (follow that route)
- Test: `Assets/Tests/Editor/BotDriverPlayTests.cs`

**Interfaces:**
- Consumes: `BotPlanner`, `BotBends`, `ScooterModel`, the `BallDriving` accessors and `Tuning()`.
- Produces: `public static bool BotDriver.UsePlanner = true;` `public static float BotDriver.Strength = 1f;` command-line `-botplanner 0|1` and `-botstrength <0..1>` setting them at start-up; `python tools/botbench.py <label> [--planner 0|1] [--strength S]` passing them through; `internal bool PlannerDriving` (tests).

- [ ] **Step 1:** Tests in `BotDriverPlayTests` (follow the file's existing scene set-up):
  - `Planner_OnAStraight_ReachesTopSpeedHeldFlatOut`.
  - `Planner_GameDroppedDrift_ReleasesButton` (force the scooter under 6 m/s mid-drift → within two frames `DriftButton(false)` has fired and the next plan starts from not drifting).
  - `Planner_InTheAir_HoldsItsLastStickAndThrottle`.
  - `Planner_AllPlansRuledOut_EdgeCodeTakesOver` (`PlannerDriving` false that frame and the bot brakes).
  - `Planner_Off_OldBlockDrives` (`UsePlanner` false → `PlannerDriving` never true).
  - `Planner_TwoBots_NeverPlanInTheSameFrame`.
- [ ] **Step 2:** Run `bash tools/run-tests.sh BotDriverPlayTests` → the new tests fail.
- [ ] **Step 3:** Implement in `BotDriver`:
  - Build `ScooterState` each plan from the real scooter: position, `Velocity()`, heading, `ModelYaw`, `DriftDirection` if `Drifting` else 0, `DriftPoints`, boost time left and recharge from `Boosting`, `BoostElapsedTime`, `BoostReady`.
  - Planner path runs when `UsePlanner`, grounded, `onLine`, and not stuck-reversing, backing round or jumping. Re-plan when `ReplanEvery(Strength)` has passed, at once after `Upset` (then `Drop()` first), and when `driving.Drifting` disagrees with the held button. Stagger by seat: a bot's first plan is delayed by `seat × ReplanEvery / 4`.
  - Apply `Input(sincePlan)`: steer, accelerate, brake; `DriftButton` on change of `Drift`; `BoostButton` on `Boost` through the existing `boostHeld` / `ReleaseBoost` path. The victim-hit boost still fires as today.
  - The `road` callback wraps the existing NavMesh ray and water test (`WaterPast`) used by `EdgeAhead`: no hit → `Clear`; hit with water past it → `Water`; else `Wall`.
  - `BotBends` is kept static, rebuilt when `Matches(tuning)` is false.
  - In planner mode skip `BotBrain.DriftHold`, `WaterNear`, `BotBrain.Pedals`, `BotLine.BendSpeed(…, CornerSpeed)` and the cruise-boost block; `EdgeAhead` is evaluated only when `Plan` returned false or the bot is off the road. `Skill` is not read.
  - `UsePlanner` false: the block runs exactly as before.
- [ ] **Step 4:** Run `BotDriverPlayTests`, then `BotBrainTests`, `BotLineTests`, `BotChaseTests` one at a time → pass.
- [ ] **Step 5:** Bench plumbing: `--planner` and `--strength` in `tools/botbench.py`, passed to the take as `-botplanner` / `-botstrength`.
- [ ] **Step 6:** Commit `BotDriver: drives by the look-ahead planner, with a switch back to the old block`.

### Task 7: Bench old against new, tune, and check the cost

**Files:**
- Modify: `Assets/Scripts/Player/BotPlanner.cs` (weights and candidate list only), `Assets/Scripts/Player/ScooterModel.cs` (only if the bench fit check fails)

- [ ] **Step 1:** `python tools/botbench.py planner-off --planner 0` then `python tools/botbench.py planner-1 --planner 1 --strength 1` (never at the same time). Record both tables.
- [ ] **Step 2:** Tune `BotPlanner` weights and candidates, one change per bench run (`planner-2`, …), until every line of the success gate in Global Constraints is met. Keep each run's label and what changed in the commit message. If six rounds don't meet it, stop and report the table and what is short.
- [ ] **Step 3:** Strength scaling: bench `--strength 0` and `--strength 0.5`; average speed must rise from 0 to 0.5 to 1.
- [ ] **Step 4:** Fit at the bench's frame rate: run `tools/make_clips.py` on one bench match (bot seats allowed by a `--bots` switch) into a temporary folder and `ReplayError` over them; median ≤ 2 m and worst ≤ 4 m at the planner's horizon. If not, report it before going on.
- [ ] **Step 5:** Cost: in the editor with three bots, Profiler sample around `BotPlanner.Plan` (add a `ProfilerMarker`), averaged over 30 s: ≤ 0.3 ms a frame per bot. If over, drop candidates first (release times, then the half-stick plans), then raise `STEP` to 0.075.
- [ ] **Step 6:** `bash tools/run-tests.sh BotPlannerTests` → still pass after tuning. Commit `Look-ahead driver tuned on the bench: <final numbers>`.

### Task 8: Design documents and the playtest checklist

**Files:**
- Modify: `docs/design/DoA GDD.docx`, `docs/design/DoA TDD.docx` (docx skill, keep styles), `EDITOR-TODO.md`

- [ ] **Step 1:** GDD: the CPU-rivals section says bots drive at full strength at all times with no catch-up, drift through bends, hold drifts for the boost and counter-steer; remove the "a bit worse than you, with catch-up" wording. Revision History line; cover version up one minor.
- [ ] **Step 2:** TDD: add `ScooterModel`, `ScooterFit` and the replay-fit test, `BotBends`, `BotPlanner` (candidates, scoring, road check, budget), the `UsePlanner` switch and what the old block still does, the recorder's new columns and `f` line, the bench's `--planner` / `--strength`. Note that the old block and `BotSkill` are kept until the playtest. Revision History line; cover version up one minor. Keep each table of contents in step with any heading added.
- [ ] **Step 3:** `EDITOR-TODO.md`: add `## 16u. Look-ahead bot driver: playtest (15 minutes)` after 16t, as short bullets: play two Standard matches against three bots; do bots keep pace on straights and through bends; do you see them drift with sparks and get the boost; do they fall in the river; is a full-strength bot able to beat you; is it too much; frame rate with three bots. Say that the recordings from these matches are wanted (they are written automatically in the editor).
- [ ] **Step 4:** Commit `Look-ahead bot driver: GDD, TDD and the playtest checklist`.
