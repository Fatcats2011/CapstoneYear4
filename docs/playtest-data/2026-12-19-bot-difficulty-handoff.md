# Handoff: CPU difficulty (Normal and Hard)

Written 2026-12-19, branch `steam-phase1a`. Nothing for this has been built.

## Ryan's call

> "I like the bots now as a 'hard difficulty' maybe ease them off for a normal difficulty"

Today's bots become **Hard**, unchanged. **Normal** is new and easier.

## Evidence (playtest, evening of 2026-12-18)

19 matches of 60 s or more. Ryan was Player 1 most of the night, so "testers" means seats 2 to 4.

| Per match | Ryan (P1) | Testers | Bots |
|---|---|---|---|
| Score | 610 | 330 | 609 |
| Average place | 1.9 | 2.7 | 2.3 |
| Falls in water | 1.3 | 2.4 | 0.6 |
| Boosts | 8.9 | 8.5 | 19.0 |
| Steals | 1.0 | 0.7 | 0.7 |

- Standard (6 mixed matches): testers 320, bots 684, Ryan 507.
- Testers beat the bots in Hot Potato (1 match) and edged them in Crown (2 matches).

**How far to trust it**

- Small sample, and the seat split is approximate.
- Scores are from the end of the main round: the golden round and results were not logged (logger bug, fixed since).
- `matches.csv` from that night shows each match's rules one row late (same, fixed since).
- The survey answers have not been compared with any of this.

## Proposed design (not yet approved)

- A "CPU Drivers: Normal / Hard" row in Match Rules. Normal is the default, public lobbies included. Hidden when bots are off.
- Three ways to make Normal:
  1. **Older driver (recommended):** `BotDriver.UsePlanner = false`. Slower corners, far fewer boosts, and it eases off when ahead of the best human (`BotSkill`). Its strength against people is unmeasured.
  2. **Tune today's bots down:** finer control, more testing.
  3. **Slow them:** quick, but looks fake.

## Where to work

- `Assets/Scripts/Player/BotDriver.cs`
  - `UsePlanner` and `Strength` (about line 189) are static and set from command-line switches.
  - Boosting is about lines 663 to 715. In game modes the older driver uses `profile.BoostEvery` unscaled, so Normal needs its own spacing there.
- `Assets/Scripts/Player/BotSkill.cs`: skill range and boost spacing.
- `Assets/Scripts/Management/HouseRules.cs`: the new value, `Pack` / `Unpack` (bit 28 is free), `Equals`, the summary text, and saving.
- `Assets/Scripts/Management/ModeRules.cs` and `Assets/Scripts/Menu/RulesPanel.cs`: the row, its place in `ORDER`, and its hint.
- Strings in every language. `strings.csv` has been hand-edited before, so check before regenerating it.
- GDD and TDD in `docs/design` (see `CLAUDE.md`).

## Done when

- The row works offline and online, and is saved.
- Hard plays exactly as today.
- A bot race (`tools/botbench.py`, `-botplanner` / `-botstrength`) shows Normal clearly behind Hard in Standard and in the modes.
- A new player can beat Normal. Only a playtest can confirm this.

## Logger

`Assets/Scripts/Temp/PlaytestLog` is temporary and not yet compiled with its latest fixes. Add the difficulty to `matches.csv` before the next playtest. Data is in `%USERPROFILE%\AppData\LocalLow\The Boo Crew\Dead on Arrival\PlaytestData`.
