# Gameplay data collection: design

Draft, 2026-12-22. **Not approved. Nothing is built.**

## Why

To balance the game and its modes from how people really play it, not from bot matches and our own playtests.

Questions it must answer:

1. Which modes and modifiers get played, and which get played again?
2. Which matches get quit, how far in, and who was winning?
3. Does the early leader always win, and does the golden round change the winner too often or too rarely?
4. Are the Normal and Hard CPU drivers too strong or too weak against people?
5. Where on the maps do players fall, steal, clash and deliver?
6. Do new players find boosting, and where do they give up in the tutorial?

## Goals and limits

**Goals**

- One small report per match, sent to a database only the developer can read.
- Nothing sent without the player's yes.
- No effect on play: no hitch, no error message, no difference offline.
- Free to run at indie scale.

**Not in this version**

- Driving routes and position heat maps (only the places where events happen).
- Frame rate and PC hardware.
- A live dashboard or public page of data.

**Never**

- Steam ID, account or lobby ID, install ID, or anything that follows one player over time.
- Names (Steam or typed), chat, or any free text.
- IP addresses stored or logged.
- Using the data for advertising, anti-cheat or anything besides game design.

## Approaches considered

| Approach | Gives | Costs |
|---|---|---|
| **Own server: Cloudflare Worker + D1** (chosen) | A row per match; any question can be asked later | We build, secure and analyse it |
| Steam Stats | Totals only, no server | Cannot compare matches or modes properly |
| Unity Analytics / GameAnalytics | Ready dashboards | Third-party package and their event limits |

Chosen because balance and mode questions need per-match detail.

## Consent

**Open decision.** Recommended: **ask first**.

| Option | For | Against |
|---|---|---|
| **Ask first** (recommended) | One rule that works everywhere | Fewer, less representative matches |
| On by default outside the EU, ask inside it | More data | Needs the player's country; two behaviours to build and explain |
| On by default everywhere | Most data | Not safe across the EU |

As designed here (ask first):

- The question appears once, on the title screen, before the first match or tutorial can start.
- Yes and No look equal. Neither is preselected, and the controller's default focus is not on Yes.
- Draft wording: "Help balance the game? After each match, send the rules, the result, each seat's stats and where things happened on the map to the developer. No name or Steam ID is sent. Our server receives your IP address to accept the data; we don't keep it." Buttons: **Yes**, **No**, **Privacy notice**.
- Options has a switch, **Send match data**, and a link to the notice. Turning it off stops sending and deletes anything waiting.
- **Online:** only the host sends, and only if every human machine in the match said yes. Each machine tells the host its choice.
- **Split-screen:** one question and one setting for the PC.
- The question and notice are translated with the rest of the game.
- **Privacy notice:** one short text, shown on a screen in the game (from the question and from Options) and on a single web page served by the same Worker, which the store page links to. It is drafted as part of the build; the developer supplies the name and contact it must show.
- **New player** is one saved yes/no on the PC, not an ID. The question and notice mention it.

## What is sent

**The match**

| Field | Example |
|---|---|
| Format version, game version, date (no time of day) | 1, 1.2, 2027-01-14 |
| Map, mode, modifiers (length, waves, round minutes, speed, gravity, bounce, steals, golden round) | Standard, 3 waves |
| Online or local; humans, bots; CPU setting | online, 2, 2, Hard |
| Match number since the game was opened; mode of the match before; whether it was a rematch | 3, Gold Rush, yes |
| Seconds played; outcome: finished, quit to menu, game closed, connection lost | 372, finished |
| Standings at half the planned time, and at the start of the golden round | seat 2 leading |

**Each seat**

Seat number, human or bot, **new player** (yes or no: this PC had never finished a match or tutorial before), **left early** (seconds in, when a player leaves and the match carries on, with their stats and placement at that moment), placement, score (only in modes won on score), deliveries by size, steals, times robbed, falls, bumps, clashes, boosts, seconds to first boost.

**Events**

Delivery, steal, fall, bump, clash: seconds into the match, seat, position on the map.

**Tutorial** (local only): the furthest step reached (boost, pickup, steal, drop-off, final) and whether it was finished, skipped or quit.

**Not sent:** matches with no human playing, and anything from the editor, development builds or capture tools.

## How it works

- **In the game:** a collector listens to what the game already raises (as the temporary playtest logger does) and sends one report when the match ends or is left.
- **Sending:** HTTPS, in the background, with a short timeout. A failure is silently dropped.
- **Game closed mid-match:** the report is saved and sent at the next launch, if the setting is still on. At most one is kept.
- **Server:** a Worker that accepts only new reports. It checks the field names, ranges and size (64 KB at most), limits how often one source can send, and never returns stored data.
- **Database:** D1, one row per match plus one per seat, with events packed into the match row. Rows older than 12 months are deleted automatically.
- **Reading it:** a script on the developer's PC downloads the database and writes a per-mode report and event maps. Downloads are kept out of the repository.

**Capacity** (estimate): a few KB per match, so on the order of 100,000 matches in the free 500 MB database, and well over 10,000 matches a day within the daily write limit.

## Security and privacy

- No password or key in the game.
- Worker invocation logs off (they are on by default and can keep IP addresses). Check what Cloudflare holds after a test request.
- D1 jurisdiction chosen when the database is created; it cannot be changed later.
- Two-factor sign-in on the Cloudflare account.
- A privacy notice, reachable before the choice and from the store page: who you are and a contact, what and why, legal basis, Cloudflare as processor, transfers, retention, rights, and that stored rows cannot be traced back to a person.
- Anyone can send fake reports to the address. Validation and the rate limit reduce this; the report script flags odd bursts.

## Before release

- [ ] Delete `Assets/Scripts/Temp/PlaytestLog` (it runs in release builds today). Do this whether or not this design goes ahead.
- [ ] Capture a release build's network traffic (`submitAnalytics: 1` is set in ProjectSettings) and turn off what should not be sent.
- [ ] Publish the privacy notice and keep a copy of Cloudflare's data processing agreement.
- [ ] Write one page: why the data is collected, legal basis, whether children are likely to play.
- [ ] Update the GDD (the question, the Options switch) and the TDD (collector, server, tests).

## Testing

- Unit tests: report contents, consent rules (including the online every-machine rule), nothing built or sent without a yes.
- Server tests: rejects bad, oversized and repeated reports.
- By hand: a local and an online match, a quit, a closed game, no internet; watch the traffic with the setting off and see nothing leave.

## Open before building

1. Consent option (above).
2. Which country the developer is in. It decides whether an EU or UK representative, a UK fee or other paperwork applies.
3. How under-16 consent applies. Needs advice if the game is likely to attract children.
4. Cloudflare account and the address the Worker will use.
5. The name and contact address the privacy notice will show.

## Left to the builder

Class and file layout, the report format, table layout, the rate-limit method (confirm what the free plan offers), how "half the planned time" is measured per mode, and the script's output format.

Research behind this: [Game telemetry legal pitfalls](../../research/reports/Game%20telemetry%20legal%20pitfalls.md) (not legal advice).
