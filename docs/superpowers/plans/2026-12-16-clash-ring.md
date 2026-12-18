# Clash ring implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** two boosting players who hit each other set off a flat two-colour shockwave that follows the ground, with a white flash and streaks.

**Architecture:** `ClashGround` (plain C#) reads the ground around a spot once and fills a round mesh that follows it. `ClashRings` (one object, a pool) shows that mesh and a burst mesh at each clash. `ClashRing.shader` draws the ring on it, `ClashBurst.shader` moves the flash and streaks. `OrderHandler.Hit` and `OnlineSteals.Show` call it where they called `PeterSparker.CreateClashBurst`.

**Tech stack:** Unity 2022.3.62f3, URP 14, NUnit EditMode tests in a mirror copy.

**Spec:** `docs/superpowers/specs/2026-12-16-clash-ring-design.md`

## Global constraints

- 19 m across at its widest, full size at 0.6 s, fades from 0.4 s, gone at 0.95 s, flash 0.22 s.
- Ground more than 3 m below: no ring, only flash and streaks. Reduce motion: no flash.
- Stops at drops and building walls, passes under props and scooters.
- No network message, no sound, no change to rumble, steals or passing through. Plain HLSL.
- Commits are left to Ryan.

## Review focus

- Two remote players (no velocity here): the halves still follow their headings.
- Both heading the same way: no zero-length axis.
- A clash on a dock or next to a house: no ring in the air or up the wall.
- Four players clashing at once: the pool reuses the oldest, no errors.
- The scene changes mid-ring: the next clash still works.

## Task 1: `ClashGround`

**Files:** create `Assets/Scripts/Player/ClashGround.cs`, `Assets/Tests/Editor/ClashGroundTests.cs`

**Produces:** `static bool Drape(Vector3 spot, Vector3[] points, float[] open)`: points in polar order (spokes x rings, then the middle), relative to the ground under the spot; `open` 1 where the ring may show, 0 past an edge or wall; false with no ground within 3 m.

- [x] Tests: level ground is flat and all open; a kerb is climbed; a slope is followed; a drop closes it beyond; a building wall closes it beyond; a cart or table doesn't lift or stop it; 4 m up gives false
- [x] Run and see them fail, implement, run and see them pass

## Task 2: `ClashRings` and its shaders

**Files:** create `Assets/Scripts/Player/ClashRings.cs`, `Assets/Resources/Effects/ClashRing.shader|.mat`, `ClashBurst.shader|.mat`, `Assets/Tests/Editor/ClashRingsTests.cs`; modify `SpiritTears.cs` (share its colour lookup)

**Consumes:** `ClashGround.Drape`. **Produces:** `static void Ready()`, `static void Show(BallDriving a, BallDriving b)`, `static Vector3 Axis(forwardA, forwardB, spotA, spotB)`.

- [x] Tests: axis head-on, side-on and same way; colours from both ghosts; ends by itself; pool reuse; no ring in the air; no flash with Reduce motion; works again after its parts are destroyed
- [x] Implement, run

## Task 3: hook it up

**Files:** modify `OrderHandler.cs`, `OnlineSteals.cs`, `TrailHandler.cs` (`Ready`), `PeterSparker.cs` (the old burst goes), `ClashBurstTests.cs`

- [x] Play test: two boosting players in a real match give one ring, drawn by both cameras

## Task 4: look, full tests, documents

- [x] Pictures: level street, kerb, dock edge, beside a house, from a clashing player's camera and a rival's
- [ ] Full test run
- [x] GDD, TDD, `EDITOR-TODO.md`
