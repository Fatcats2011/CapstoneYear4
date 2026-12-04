# Bot look-ahead driver — design

Date: 2026-12-01. Branch: steam-phase1a. Follows `2026-12-01-bot-driving-and-presence-design.md` (the "go bigger" step that design parked).

## Intent

The user cannot get the bots to play well and wants bots **capable of beating real players**. In the user's words: bots never hold a drift for the speed boost, and they need to understand the "tech" of counter-steering.

The bots lose on driving, not on choices. From the user's recorded match of 2026-12-01 (Standard, user $1171, bots $72 / $377 / $400):

| | Bot | User |
|---|---|---|
| Score per minute | 96 | 397 |
| Average speed (m/s) | 16.5 | 24.3 |
| Speed in sharp turns (m/s) | 14.4 | 23.8 |
| Time at full throttle | 65% | 99% |
| Time drifting | 8% | 23% |
| Drift boosts per minute (estimated) | under 3 | about 10 |
| Drift time spent counter-steering | 3% | 14% |
| Steals per minute | 0.23 | 1.36 |
| Falls per minute | 0.34 | 0 |

Hand-tuning the current driver did not close the corner-speed gap earlier the same day (bots oversteer and scrub speed). This design replaces how a bot picks its stick, pedals, drift and boost each moment.

## What exists today (so the builder doesn't redo it)

- `BotDriver.cs` (1270 lines): chooses a target, paths on the NavMesh, builds a smoothed racing line (`BotLine`), then steers at a look-ahead point with `BotBrain.Steer`, sets pedals from a per-bend speed limit (`BotLine.BendSpeed`, `BotSkill.CornerSpeed`), and holds drift by rule (`BotBrain.DriftHold`: bend of 50° within 12 m, release within 15° of aim, 2 s cap, never near water). The driving block is `BotDriver.cs` roughly lines 353 to 422.
- It drives through `IDriveInput` (Steer, Accelerate, Brake, and the `DriftButton` / `BoostButton` events), exactly as a pad does. Online, bots run on the host only.
- Safety nets around the driving block: stuck and back-out (`BotStuck`), backing round, edge and water detection (`EdgeAhead`, `WaterAhead`, `WaterNear`), golden-round jumps (`JumpAhead`), rival passing offset.
- `BotSkill`: catch-up skill 0.6 to 0.95 from the score gap to the best human; scales corner speed, look-ahead and boost spacing.
- Measuring: `MatchRecorder` writes 10 samples a second per seat (position, velocity, heading, stick, pedals, boosting, drifting, grounded, score) to `persistentDataPath/matches`; `tools/analyse_matches.py` compares person and bot; `tools/botbench.py <label>` runs a bot match headless into `../BotBench`.
- About 50 minutes of the user's own driving is recorded (matches from 2026-11-14 to 2026-12-01).

## How the scooter handles (read from `BallDriving.cs` and the PlayerAvatar prefab)

- Heading turns by `stick × steeringPower (170) × Map_SpeedToSteering(speed, topSpeed)` degrees a second; `topSpeed = accelerationPower (47) × 0.35 × mutator scales`. Boosting multiplies steering by 0.4.
- A physics ball carries the position. Force each physics step pushes along the model's facing (which lags the stick), or while drifting along `3 × forward ∓ right`. Drag rises below 20 m/s.
- Drift: starts on the button with the stick off-centre, grounded, not boosting or reversing; side is fixed at the start. While drifting the stick maps to a turn strength from 0.3 (full counter-steer) through 0.85 (neutral) to 1.4 (full in). It ends below 6 m/s or with the throttle under 0.05.
- Drift charge per second: `1.2 + 40 × turn strength`. Tiers at 30, 60, 90 points:

| Stick during a drift | Turn strength | First tier | Top tier |
|---|---|---|---|
| Full in | 1.4 | 0.52 s | 1.57 s |
| Neutral | 0.85 | 0.85 s | 2.56 s |
| Full counter-steer | 0.3 | 2.27 s | 6.8 s |

- Releasing with tier 1, 2 or 3: speed is cut to 65%, then one physics step of 800 / 1200 / 1600 acceleration along the heading (about +16 / +24 / +32 m/s), and grass slow-down is ignored for 1 s.
- Horn boost: 60 force burst, 1.6 s, recharge 3 s (5 s carrying).

## Goals

1. A bot at full skill drives at about the user's pace: flat out nearly always, drifting through bends, holding drifts to a chosen tier, counter-steering to keep a drift on gentle bends and straights.
2. That behaviour comes out of the handling maths, not from rules written per technique.
3. Bots always drive at full strength (the user's call); a strength input exists for tests and the bench.
4. No more falls than today.
5. The numbers above are re-measured the same way after the change.

## Success measures (our proposal; the user has not set numbers)

Measured with the bench and analyser, full-skill bots, Standard mode, main map:

| Measure | Now | Target |
|---|---|---|
| Average speed (m/s) | 16.5 | 23 or more |
| Speed in sharp turns (m/s) | 14.4 | 21 or more |
| Time at full throttle | 65% | 90% or more |
| Drift boosts per minute | under 3 | 8 or more |
| Drift time counter-steering | 3% | 8% or more |
| Falls per minute | 0.34 | 0.3 or fewer |

The real test is the user's playtest: a full-skill bot should be able to win a Standard match against them.

## Non-goals

- Stealing and target choice. A faster bot gets more chances to rob; steals are re-measured after this lands, and tactics are a separate piece of work if still short.
- A difficulty menu or any easing for weaker players.
- Machine learning, or any new package or runtime.
- Changing the scooter's handling or giving bots any advantage a player lacks.
- The golden round's jumps, reversing, stuck recovery and airborne time: the existing code keeps those.

## Anti-goals

- Bots that win by cheating (more speed, grip or boost than a player has).
- Bots that are fast but fall in the water more than today.
- A driver so costly it drops the frame rate with three bots on the host.
- A driver tied to hard-coded handling numbers, so that a tuning change to the scooter silently breaks the bots.

## Constraints

- Unity 2022.3.62, built-in physics; bots act only through `IDriveInput`.
- Runs on the host for up to three bots, on Windows, Mac and Linux builds.
- Pure logic goes in static or plain classes with EditMode tests, as the other bot classes do. The full EditMode suite takes about 50 minutes; filter by class while working.
- GDD and TDD in `docs/design` are updated in the same work (project rule), with a Revision History line and a minor version bump each.
- No sounds or UI are added.

## Approaches considered

1. **Hand-taught tech.** New rules in today's driver: drift earlier, full lock, counter-steer to hold the line, hold to a tier, chain drifts. Quickest. It is the same hand tuning that failed to fix corner speed, and every technique needs its own rules and constants.
2. **The user's lines.** Build a map from the recordings of where the user drifts, counter-steers and releases, and follow it. Drives like the user, but only on roads they have driven, never better than them, and needs redoing per map.
3. **Look-ahead driver (picked by the user).** The bot tries a set of input plans in a fast copy of the handling maths a second or so ahead and takes the best. Techniques fall out of the maths; it can exceed the user. Biggest build; depends on the fast copy matching the real scooter.

Also dropped: machine learning (training setup, days of training, retrain on any handling change, an extra runtime on three platforms) and stepping Unity's real physics ahead of time (far too slow, and it would disturb the live scene).

## Design (our calls unless marked)

### Parts

- **`ScooterModel`** (new, pure). A small state (position on the flat, velocity, heading, drifting and side, drift points, boosting time left, horn charge, grounded assumed) and `Step(state, input, dt)`. The heading, drift and charge rules are copied from `BallDriving` exactly. The ball's slide (how fast the velocity swings round to the heading, and its drag) is approximated with a few constants **fitted to the recordings**. Every tuning value it shares with the scooter (steering power, drift scalars, thresholds, boost values, mutator scales, golden and lode multipliers) is read from the live `BallDriving` and `MatchPhysics`, not copied as constants.
- **`BotPlanner`** (new, pure apart from a road-check callback). Builds the candidate plans, rolls each through `ScooterModel`, scores them, returns the first inputs of the best.
- **`BotDriver`** keeps target choice, pathing, the racing line and every safety net. The block that sets steer, pedals, drift and the cruise boost calls the planner instead. The boost into a steal victim, jumps, back-out and backing round stay as they are and override the planner when active.

### Plans

A plan is a stick, pedal, drift and boost schedule over the horizon. About 30 to 40 candidates each time:

- No drift: stick at −1, −0.5, 0, 0.5, 1, full throttle; plus a lift and a brake version of the sharpest two.
- Drift left and right: stick full in, neutral, or full counter-steer, and in-then-counter; held for the whole horizon or released at one of a few times.
- If already drifting: the same holds and releases for the current side only.
- Horn boost now, if charged, on the straightest plans.
- The plan chosen last time, carried forward, so it doesn't flicker between near-equal plans.

Horizon 1.5 s in 0.05 s steps. A bot re-plans 10 times a second, bots staggered so no two plan in the same frame, and holds the chosen inputs in between.

### Scoring a plan

- **For:** distance gained along the bot's racing line by the end; end speed along the line; drift charge banked toward the next tier (so holding a drift is worth something before it pays out).
- **Against:** ending faster than the bends beyond the horizon allow (`BotLine.BendSpeed` at the end point); ending pointed away from the line; drifting far from the line.
- **Ruled out:** any plan whose path leaves the road toward water (the same NavMesh ray and water test the driver uses today, checked at a few points along the plan). Leaving toward a wall is a heavy cost, not a ban.
- If every plan is ruled out, the driver's existing edge code takes over for that moment.

### Skill

The planner takes a strength from 0 to 1. Strength sets: the horizon (shorter when weaker), how often it re-plans (slower when weaker, like slower reactions), the highest drift tier it will wait for, and how many drift plans it considers. At strength 0 it plans no drifts. Strength 1 is the full driver. `CornerSpeed` and the old look-ahead scaling go once the old path is removed.

**The user's call (2026-12-01): bots never ease off.** Every bot drives at strength 1 whatever the score. The score-gap catch-up in `BotSkill` no longer affects driving or boost spacing and is removed with the old path (its tests with it); this replaces the "a bit worse than you, with catch-up" goal of the earlier design the same day, and the GDD's wording on bot skill changes to match. Strength below 1 stays as a planner input for tests and the bench only. Consequence to watch in the playtest (ours to flag, not a decision): with no easing and no difficulty setting, three full-strength bots may be too much for a new player.

### Checking the model against the real scooter

- A few short clips of the user's driving are copied from the recordings into the test fixtures (straight, sharp bend, long drift with counter-steer, drift release, horn boost).
- A test replays each clip's recorded inputs through `ScooterModel` from the clip's start state and compares positions. Target: after 1.5 s, typical error 2 m or less, worst clips 4 m or less, on flat road.
- If the fit can't meet that, the horizon is shortened until it does. If no useful horizon fits, stop and bring it back to the user: the fallback is approach 1, using what the model work taught.
- The recorder gains the drift tier at release (a new column at the row's end; the analyser accepts rows with and without it), so drift boosts are counted, not estimated.

### Switching over

A static switch chooses the planner or the old driving block, default planner. The bench is run both ways under the same label scheme. The old block and its constants are deleted once the user's playtest accepts the new driver; until then both are kept.

### Cost

Budget: an average of 0.3 ms a frame per bot on the user's PC, measured with the profiler in a three-bot match. If over, cut candidates first, then horizon steps.

### Order of work

1. `ScooterModel` and its tests; fixtures; fit to the recordings; recorder and analyser drift-tier count.
2. `BotPlanner` and its tests; wired into `BotDriver` behind the switch.
3. Bench old against new; tune the scoring weights until the success measures are met.
4. Strength input; bench at strength 0, 0.5 and 1 to confirm it scales; remove the score-gap catch-up from driving.
5. GDD and TDD updates; playtest checklist entry in `EDITOR-TODO.md` (next free number after 16t).

### Tests (EditMode, pure)

- Model: turn rate at given speeds; drift charge reaches each tier at the times in the table above; release gives the right speed change; drift ends under 6 m/s; boosting cuts steering.
- Planner: on a straight it holds full throttle and no stick; into a 90° bend at speed it starts a drift into the bend; on a gentle bend mid-drift it counter-steers; it releases at the tier the skill allows; it never picks a plan that crosses a water edge; with all plans ruled out it reports so.
- Replay fit, as above.

## Calls made after the builder check (ours, not the user's)

- **No hand-set corner speed.** The "too fast for the bends beyond the horizon" cost does not use `BotSkill.CornerSpeed`. The speed a bend allows comes from the model itself: for each bend sharpness, the highest entry speed from which some plan (drifting allowed) stays on a road of normal width, worked out once from `ScooterModel` and looked up. `BotLine.BendSpeed` may be reused with that table in place of the skill number. It is recomputed if the scooter's tuning values change.
- **Frame rate.** The scooter's facing lags the stick by a per-frame blend, so the slide depends on frame rate. The model treats the lag as a time constant in seconds, fitted to the user's recordings (their frame rate). The recorder writes the average frame rate into each match's header from now on. The fit is also checked once against a bench run at its own frame rate; re-planning 10 times a second is relied on to absorb the difference. If the bench check misses the fit target, bring it back.
- **Recorder columns.** Added at the end of each sample row, and the analyser accepts rows with or without them: drift side, drift points, drift tier at release, model yaw, horn charge. Existing recordings are enough for fitting, using clips that start with no drift and no boost and run on through one. Clips from new recordings may replace them later.
- **Ground that isn't flat.** The planner runs only while grounded and uses the flat model with no slope correction. In the air it holds its last stick and throttle and lets go of nothing; the existing jump code still decides jumps. A road edge with a drop that is not water costs the same as a wall.
- **Who wins at an edge.** In planner mode the old drift rules (`BotBrain.DriftHold`, no drift near water, the 2 s cap) are not applied: the planner's own water check replaces them, with a margin from the road edge sized to the model's measured error. The plan is scored against the racing line moved sideways by the existing rival-passing offset. The old edge code (`EdgeAhead`) takes over only when every plan is ruled out or the bot is off the road.
- **Bench strength.** `tools/botbench.py` gains a way to set every bot's strength; the success measures are taken at strength 1, which is also what the game uses.

## Left to the builder

- The exact form of the slide approximation and its fitted constants.
- The scoring weights, found on the bench.
- The exact candidate list and release times, within the budget.
- How the planner's road check is batched.
- Which clips become fixtures.
