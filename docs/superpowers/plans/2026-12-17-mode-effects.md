# Mode effects implementation plan

**Goal:** one effect for each timed mode's deciding moment, seen by everyone, online and in the highlight reel.

**Spec:** `docs/superpowers/specs/2026-12-17-mode-effects-design.md`

**Architecture:** `ModeEffects` (new, `Assets/Scripts/Management/ModeEffects.cs`) keeps a small pool of shows, as `Handovers` does, drawn by `Resources/Effects/ModeEffect.shader` on layer 28 from each show's age. `ModeVisuals` starts them from the state every machine already has (new out bits, new infected bits, a new crown seat, a new `Order.CurrentLode`), so nothing new is sent. The reel starts them from each clip's key moment.

## Global constraints

- Layer 28 (RenderInPhase), no depth write, no new network message, no new sounds.
- Nothing plays for state that was already there when this machine first saw the match.
- Reduce motion (`Comfort.ReduceMotion`): no hat, no nuggets, no turning rays, no flash.
- Tests only in the test mirror; `ModeVisuals.cs` and `HighlightReel.cs` carry another session's uncommitted edits, so edit the live files in place.

## Tasks

- [x] **1. Shared system.** `ModeEffects.Ready()`, `Step(float)`, `Clear()`, pool of 6; `ModeEffect.shader` + `.mat`; parts: ground rings, star, smoke with ink, sparks, wisps, body rings, glow, beam, rays, disc, motes, cracks, nuggets. Tests `ModeEffectsTests`: pool reuse, each show ends by its life, Reduce motion flags.
- [x] **2. Hot Potato.** `ModeEffects.Blast(Vector3 at, Color colour, SkinnedMeshRenderer ghost, Renderer hat)`: `BLAST_LIFE 1.45`; the hat's own mesh thrown (9.5 m/s up, falls at 11 m/s²), the ghost baked from its skinned mesh, rising and shrinking away. Called from `ModeVisuals.ShowOut` before `TakeOut`.
- [x] **3. Infection.** `ModeEffects.Drain(Transform follow, Color colour)`: `DRAINS 0.27`, `DRAIN_LIFE 0.85`. `ModeVisuals.ShowInfected` dresses the ghost `DRAINS` later (at once when no effect plays).
- [x] **4. Kings Crown.** `ModeEffects.Crowned(Transform follow, int seat)`, `CrownDrop(int seat)` (3.4 m to 0 in `CROWN_FALLS 0.33`), `CROWN_LIFE 1.3`; `ModeVisuals.WearCrown` adds the drop; the holder's own cameras draw it faint (`ModeVisuals.CarriesBeacon`).
- [x] **5. Gold Rush.** `ModeEffects.Strike(Order lode)`, `PillarDrop()` (40 m to 0 in `STRIKES 0.2`), `STRIKE_LIFE 1.3`; `ModeVisuals.LateUpdate` starts it on a new lode nobody holds and lifts the pillar by `PillarDrop`; a stand-in package falls while the order's own is unseen (`Order.HideFor`).
- [x] **6. Highlight reel.** `Clip.KeySeat`; `ReelClip.Effect` (`ReelEffect { None, Blast, Drain, Crown }`) and `EffectSeat`, serialised last; `HighlightReel` plays it as the clock passes `KeyTime`, clears on a cut, and shows the stand-in's state before and after.
- [x] **7. Play tests with pictures.** `ModeEffectsPlayTests`: a real match per mode; the effect starts, nothing plays for a late look, the infected colour arrives after the drain, the crown lands, pictures from the player's, a rival's and a boosting rival's camera.
- [ ] **8. Full tests, GDD, TDD, EDITOR-TODO.md 16zf, memory.**
