# Matchmaking queue — design (short)

Date: 2026-11-30 · Status: awaiting approval · Size: medium (short design)

## Intent
Make online matchmaking feel like a queue: press F (LB) to look for players, get grouped with up to 3 others who did the same, and have the match start on its own. Today Find works but is hidden (no prompt), starts a match with only 2 players, and blocks customizing.

## Rules (agreed)
- **F / LB** starts looking. The empty Dispatch cards ("HIRING…") and the bottom prompt bar show the F/LB prompt.
- Lookers are grouped into one lobby. **4 players** → a **1-minute countdown**, then the match starts.
- **Fewer than 4:** it keeps looking.
- **Vote Start is available at any time** while in a matchmaking lobby. A passed vote starts the same 1-minute countdown; looking continues during it, so a late arrival can still take a free seat.
- **2 minutes with nobody new** (timer resets on each arrival): an on-screen nudge suggests voting to start. It doesn't unlock anything.
- **Customize (Q)** works the whole time: while searching, while waiting, during the countdown.
- **Host** = owner of the lobby the group lands in. Only the host changes the mode (M, Match Rules), as today. Others see it on the "Tonight's Shift" sign.
- **B** leaves the queue at any point.

## Approaches
- **A. Build on today's Find (picked).** The Dispatch lobby is the waiting room; Find joins an open lobby with a free seat or opens the player's own, and lone hosts already merge. Keeps the tested Steam join/failure code. Trade-off: the host is whoever's lobby the group lands in.
- B. Separate queue lobby, then everyone moves to a fresh match lobby. Classic queue feel, but two moves per player, more failure points, most of the matchmaking code rewritten.
- (Dropped) Steam matchmaking service: Steam has no queue beyond lobbies, so it collapses into B.

Picked A: same result for players at a fraction of the risk.

## My calls (correct any)
1. **Vote Start reuses Clock In** (Space / A). In a matchmaking lobby, Clock In is relabelled "Vote Start" and doesn't lock customizing. Friends-only lobbies keep Clock In exactly as today.
2. **Vote passes on a majority of seated players**: 2 of 2, 2 of 3 (4 of 4 starts anyway). Votes can be withdrawn by pressing again; a vote falling below majority before the countdown ends stops it.
3. **No solo start:** the vote needs at least 2 seated players.
4. **F replaces Fill (R, "Open to anyone")** in the prompt bar. F with friends already in the lobby opens it to strangers so the party queues together (today that's refused). F again or B stops looking. R/Fill is removed as a separate control.
5. **No bots fill empty seats** when a vote starts a short-handed match. (Easy to add later.)
6. The 60 s countdown replaces today's "2 seated → 60 s auto-start"; a friends-only lobby still never starts by itself.
7. Bot-only/local play is untouched.

## Left to the builder
- Where vote state lives (likely next to the shared auto-start time in the online match state) and how a client sees the count.
- Exact nudge wording and placement; keep it small (house rule: added UI stays small).
- Whether the countdown keeps the existing FORCE_GRACE ready-up path or replaces it.
- Tests in the existing Matchmaker / MatchRules / auto-start test style; update docs/online.md, GDD (rules, controls, UI) and TDD (systems) per CLAUDE.md.
