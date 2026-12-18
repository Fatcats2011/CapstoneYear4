# Pickup and Drop-off Effects Implementation Plan

**Goal:** A pickup and a drop-off each read as a moment instead of a package disappearing.

**Spec:** `docs/superpowers/specs/2026-12-17-handover-effects-design.md`

**Architecture:** `Handovers` keeps a small pool of shows between scenes, like `ClashRings`. Each has a stand-in package that it moves, and one mesh that `Handover.shader` shapes from its age. `OrderHandler.AddOrder` and `DeliverOrder` start them, which every machine runs, online included. `Order.HideFor` keeps the real package unseen meanwhile.

## Constraints

- Layer 28 (RenderInPhase). Plain HLSL, no depth texture. No network message, no sound, no change to an order's timing.
- Other sessions are editing this folder: touch only these files, and test against the last commit plus them.

- [x] `Order.HideFor(float seconds)`, ended by the next `InitOrder`, `Pickup` or `Drop`
- [x] `Handovers.PickedUp(Order, OrderHandler, Vector3 from, Vector3 foot)` and `Handovers.DroppedOff(Order, Vector3 from)`
- [x] Tests: the package flies and lands, the real one is hidden and back, size, Reduce motion, layer, the order's own timing is unchanged
- [x] Play test with pictures: both moments from the player's camera, one nearby and a boosting rival's
- [x] Full tests, GDD, TDD, `EDITOR-TODO.md`
