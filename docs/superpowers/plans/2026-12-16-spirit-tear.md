# Spirit tear implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** a tear opens in a building's wall where a ghost boosts in and where it comes out, drawn for everyone but that player.

**Architecture:** `WallCrossing` (plain C#) follows one scooter's nose through the building boxes and reports each crossing. `SpiritTears` (one per scooter, added by `TrailHandler`) shows a pooled quad at each crossing and hides it from the owner's cameras. `SpiritTear.shader` draws the blobs.

**Tech stack:** Unity 2022.3.62f3, URP 14, NUnit EditMode tests through `tools/run-tests.sh`.

**Spec:** `docs/superpowers/specs/2026-12-16-spirit-tear-design.md`

## Global constraints

- Building = `BoxCollider` on layer 9, at least 7 m tall and 6 m on its shorter side, with no parent or self named `Tree...`.
- Size 3 m going in, 3.6 m coming out (the ghost is 2 m tall). Opens in 0.12 s, gone at 1.15 s.
- Covers things sticking out up to 1 m. Houses under 2 m apart count as joined.
- No new network message, no change to boosting, stealing or collisions. Plain HLSL (D3D11, Metal, Vulkan).
- Commits are left to Ryan.

## Review focus

- A respawn or teleport while inside: no exit tear, and the next boost works.
- Turning inside so the nose pokes out while the body is still in: no second pair of tears.
- The boost ends inside: the exit tear still plays.
- The menu loads between rounds and destroys the pooled quads: they are made again.
- A scooter with no view here (bot, remote player): hidden from no camera.

## Task 1: `WallCrossing`

**Files:** create `Assets/Scripts/Player/WallCrossing.cs`, `Assets/Tests/Editor/WallCrossingTests.cs`

**Produces:**
- `static bool WallCrossing.IsBuilding(Collider)`
- `bool Step(Vector3 middle, bool boosting, out WallHit hit)`, `void Reset()`
- `struct WallHit { Vector3 point, normal, up; bool leaving; BoxCollider wall; }`
- `static Vector3 WallCrossing.Centre(WallHit hit, float size)`: kept on the wall near corners

- [x] Tests: sizes of a house, cart, tree box, fountain; in and out once each; small object in front is skipped; joined houses; an alley over 2 m; not boosting; boost ending inside; teleport; nose poking out; corner slide; every building in both match scenes counts and nothing else does
- [x] Run and see them fail, implement, run and see them pass

## Task 2: `SpiritTears` and the shader

**Files:** create `Assets/Scripts/Player/SpiritTears.cs`, `Assets/Resources/Effects/SpiritTear.shader`, `SpiritTear.mat`, `Assets/Tests/Editor/SpiritTearsTests.cs`; modify `TrailHandler.cs`, `BoostFlare.cs` (a burst at a given place)

**Consumes:** Task 1, `BoostFlare.IsOwnCamera`

- [x] Tests: attaches once; off for the owner's two cameras and on again after; on for others; colours from the ghost's body; lost quads are remade; finished tears switch off
- [x] Implement, run

## Task 3: pictures, documents

- [x] Explicit capture `SpiritTearCapture`: a real house from the match scene, in and out, over a window, near a corner, and the owner's camera
- [x] Full test run
- [x] GDD, TDD, `EDITOR-TODO.md`
