# Gameplay trailer: plan

**Goal:** the trailer in `docs/superpowers/specs/2026-12-16-gameplay-trailer-design.md`.
**How:** extend `tools/trailer` (private capture copy only; the game project doesn't change). Built in one session, no hand-offs.

1. **Stage** (`tools/trailer/TrailerStage.cs`, hooked into `TrailerDirector.cs` by `-stage file.json`). Scripted drivers feed the game's own `IDriveInput`; the game decides every steal, delivery, fall and mode event. Shots come from JSON, so most changes need no rebuild. Fixed 60 fps stepping, sound through `AudioRenderer`, music muted, HUD parts hidden by name, player's camera or a free one.
   Check: a test shot plays with no lost frames, sound the same length as the picture, right way up.
2. **Survey:** a top-down map with orders, buildings, ramps, water and the HUD's object names. Check: positions match a driven test shot.
3. **Shots:** stage files in `tools/trailer/stages/`, recorded to `../GameplayTrailer/footage`. Check: each shot's event log shows the thing the shot is for, then look at frames.
4. **Edit:** `tools/trailer/edit.py` builds the cut with ffmpeg: picks, cards, music, game sound. Output in `../GameplayTrailer`.
5. **Check:** every shot watched as frames, cuts against the beat, loudness, black or repeated frames, 1920x1080 60 fps H.264 above 5,000 Kbps.
6. **Docs:** TDD entry for the capture tool and its revision line (the GDD doesn't change).
