# Bot driving and presence — design

Date: 2026-12-01. Branch: steam-phase1a. Builds on `2026-10-28-bot-personalities-design.md`.

## Intent

The user finds the bots "still terrible at the game". They want bots that are a bit worse than them, with catch-up
help so matches stay close but winnable, and above all bots whose presence they feel: **bots racing them to the same
packages, and stealing when they're carrying.**

The user's research (racing-game AI practice) and their own recorded play set the direction. 20 recorded matches
(`%USERPROFILE%\AppData\LocalLow\The Boo Crew\Dead on Arrival\matches`, Nov 14-25; `python tools/analyse_matches.py`):

| | bots | user |
|---|---|---|
| deliveries / min | 0.52 | 1.51 |
| falls / min | 1.05 | 0.29 |
| speed in gentle turns (m/s) | 19.9 | 27.3 |
| speed in sharp turns (m/s) | 16.4 | 24.9 |
| % braking | 9 | 1 |
| % drifting | 0 | 15 |
| boosts / min | 6.5 | 2.0 |
| % full throttle | 61 | 78 |
| steals / min | 0.18 | 0.19 |

The bots mostly lose on driving: too much braking, no drifting, slow through turns, boosting off edges, falling in water.

## What exists today (so the builder doesn't redo it)

`BotDriver` already outputs the same controls as a pad (`IDriveInput`: steer, accelerate, brake, boost; `DriftButton`
is declared but never raised), paths on the Scooter NavMesh and steers at the next path corner (`BotBrain.NextCorner`),
caps speed for corners (`BotBrain.SpeedFor`, `CornerLimit`), watches for water and walls ahead (`EdgeAhead`), handles
golden-round jumps (`JumpAhead`), backs out when stuck (`BotStuck`) and gives up on targets it can't reach. Target
choice is `BotTactics` + `BotPersonality` (thief, hunter, courier) + `BotModeTactics` for game modes.

## Goals

1. **Drive like a decent player** (the user's research, option 1 below):
   - **Racing line:** smooth the NavMesh path's corners into a line that keeps off the road's edge and cuts corners
     where the road allows. NavMesh corners hug edges today.
   - **Look-ahead:** steer at a point a distance along that line, the distance growing with speed, not at the next corner.
   - **Curvature speed:** cap speed from how much the line bends ahead; brake early for real hairpins only.
   - **Drift:** hold the drift button through sharp turns, as the user does, and release on the exit for the drift boost.
   - **Fewer, better boosts:** boost on straights with clear road ahead, not into an edge or a bend.
   - **Rival avoidance:** check ahead along the line within braking distance for other scooters; shift sideways
     (lateral offset) to pass or avoid instead of piling in. Not when the rival is its steal victim.
   - **Soft re-entry:** after a bump, spin-out or respawn, project onto the nearest point of the line and blend back
     onto it over about a second instead of snapping.
   - **Stuck detection** stays (`BotStuck`).
2. **Skill and catch-up:** one skill value per bot, 0 to 1, drives look-ahead accuracy, cornering speed, braking points
   and boost judgement. Never better-than-player physics.
   - Base skill is "a bit worse than the user".
   - Each bot compares its score with the **best human score** in the match. Far ahead: skill drops. Behind: skill rises.
   - With no human in the match (a bot-only probe), skill stays at base.
3. **Racing you to packages:** each bot works out which free package each human is heading for (closing on it and
   roughly facing it). That package scores higher for a bot that can get there first or nearly first. The courier
   gives it the most weight.
4. **Stealing when you carry:** a human carrying an order is worth more as a steal target than a bot carrying one.
   - The thief leads the chasing, as now, with extra weight on humans.
   - The hunter goes after a human carrying something big (Hard or Golden, or worth at least `StealValueRules.HARD`)
     even when it isn't behind.
   - The courier never steals; it races for packages instead.
   - Steals-off matches turn all stealing off, as now.

## Success measures (our proposal)

Measured with `tools/analyse_matches.py` on recorded bot matches at base skill, against the user's column:

- falls / min ≤ 0.4
- deliveries / min ≥ 1.0 (below the user's 1.51, so the user still wins most matches)
- % braking ≤ 4; % drifting ≥ 8; boosts / min ≤ 3.5
- speed in gentle and sharp turns within 20% of the user's
- Playtest: the user feels the bots racing them to packages and coming after them when carrying, and still wins most
  Standard matches by a modest margin.

## Non-goals

- Machine learning or imitation learning, and racing lines taken from the user's recordings. If option 1 doesn't
  improve the bots enough, that's the next, bigger step (user: "if it doesn't improve then we'll go bigger").
- New maps, modes or physics changes. Bots use the scooter physics as players do.
- A difficulty slider in the menus.
- Labels for personalities (they stay unlabelled).

## Anti-goals

- Bots that cheat: extra speed, teleporting, transform hacks. Catch-up only moves the skill value.
- Bots that always beat the user, or are always far behind. Matches should feel close.
- Every bot piling onto the user at once so they can't play. At most one bot hounds a given human at a time unless
  the bots are desperate. That's our call, to stop it being miserable.
- Breaking what works now: game modes (`BotModeTactics`), the golden round's jumps, water and wall avoidance, online
  host-only running.

## Constraints

- Bots run only where the rules run (the host online; this PC offline/solo with bots). No new network messages.
- Humans are seats whose `PlayerSlot.IsBot` is false.
- Decisions stay testable as pure functions (`BotBrain`, `BotTactics` style) with EditMode tests; `BotDriver` gathers
  the scene and applies them.
- The full EditMode suite takes about 50 minutes in the test mirror; run by class while tuning. Other sessions share
  the mirror and network test ports; never run two test jobs at once.
- Keep the GDD and TDD in `docs/design` current (CLAUDE.md): the GDD for what players see (bot behaviour, catch-up),
  the TDD for how (racing line, skill, tuning harness).

## Approaches considered

1. **Upgrade the heuristic driver (chosen).** Racing line from smoothed NavMesh corners, look-ahead steering, curvature
   speed, drift, lateral offset for rivals, soft re-entry, one skill value. Works on every route, mode and map; builds
   on existing code and tests; easy to debug. Lines feel computed rather than human.
2. **Option 1 plus racing lines mined from the user's recordings.** More human-feeling where data exists, but only 38
   minutes of user driving, mostly on the main map. Kept for later.
3. **Machine learning / imitation learning.** Rejected: far too little data, heavy package, hard to debug.

The user picked 1.

## Decided

- Approach 1.
- Catch-up: a bit worse than the user, slower when far ahead of the best human, sharper when behind.
- Presence means racing the user to the same packages and stealing when the user carries.
- Personalities stay. Thief leads stealing; hunter joins on big packages; courier never steals and races for packages most.

## Package racing limit (the user's call)

"Up to two, but not always even 1." At most two bots race a human for the same package, and often none do: when a human
heads for a new package, whether any bot contests it is rolled once for that package (our proposal: about half the
time, more often for the courier and for bots behind; the builder tunes it), so the user meets races regularly but
not every time. Bots that aren't contesting stay on their own choices. Stealing stays one bot per human at a time
unless desperate.

## Calls made after the builder check (ours, not the user's)

- **Skill scale:** skill 1.0 aims at the user's recorded column; base skill is 0.75 and is what must meet the success
  measures. Catch-up moves skill between 0.6 and 0.95, smoothly with the score gap to the best human, re-read whenever
  scores change. It never drops below 0.6, so a bot far ahead still visibly races.
- **Humans:** every seat whose `PlayerSlot.IsBot` is false, local or online. The best human is the best among those
  still seated; with none, skill stays at base.
- **"Desperate" (for the hounding limit):** the bot's existing `BotTactics.Desperation` at 0.75 or more (150 points
  behind the leader).
- **Drift first:** the first task proves a bot can drift through `DriftButton` the same way a pad does, offline and on
  an online host with a client watching. If it can't, drift is dropped from this round and noted.
- **Measuring:** Standard mode on the main map (`Design Scene(Main)`), three bots, no human, catch-up off (base skill),
  recorded before and after. The gate is those numbers, then the user's playtest.

## Left to the builder

- The racing-line method (e.g. pulling corners inward by the NavMesh edge distance, then a smoothing pass), look-ahead
  distances, the skill curve and its gap sizes, avoidance distances, the re-entry blend time, drift entry/exit angles.
- How "a human is heading for this package" is judged, and the bonus sizes.
- A repeatable way to record bot matches unattended (for example the trailer tool's build with `-recordmatches`, or a
  PlayMode run) so `analyse_matches.py` can measure progress; record before and after.
- Which existing constants become skill-scaled and which stay fixed.
