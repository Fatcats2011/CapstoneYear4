# Spirit tear: design

Status: approved by Ryan in chat, 2026-12-16.

## Why

When a ghost boosts through a building, rivals see it vanish into a solid wall and pop out somewhere else. The wall should react, so rivals can follow the ghost and phasing looks as good from outside as it does to the player doing it.

## What players see

- **Going in:** blobs of the spirit world tear open in the wall where the ghost hits it, then close up.
- **Coming out:** a second, slightly bigger tear opens as the ghost bursts out. There is no warning beforehand, so ambushes stay a surprise.
- **Who sees it:** everyone except the player boosting, in split-screen and online. CPU rivals make tears too, and every player sees those.
- **Look:** mockup A, the same blobby shape with a bright edge as the boosting player's own screen change, plus a few sparks.
- **Colour:** the ghost's own colour with a lighter edge. Proposed by Claude and approved with the design.
- **Starting values, to tune by eye:**

| Value | Going in | Coming out |
|---|---|---|
| Size | 1.5 x the ghost's height | 1.8 x the ghost's height |
| Opens in | 0.12 s | 0.12 s |
| Total time | 1.15 s | 1.15 s |

## Which walls count

- **Yes:** proper buildings, such as the houses, the clock tower, the mansion and the large stilt houses.
- **No:** smaller buildings and props, such as market stalls, carts, tombs, trees, fences and low walls.
- **Bouncing off:** a ghost that bumps a wall without getting in opens it once, not again for each bump within 4 m.
- **The rule:** the solid box that was hit must be at least 7 m tall and at least 6 m on its shorter side. Measured in both match scenes on 2026-12-16: real buildings are at least 7.5 m tall and 6.3 m on the shorter side. Market carts reach 7.1 m tall and 6.4 m wide but are under 4 m deep, so they fail. (The first draft said 4 m by 5 m, which the carts would have passed.)
- **Also excluded:** trees, by name (some tree boxes are 10 m by 6 m), and the fountain, which is round.

## Small objects

- **On the wall** (windows, pipes, vines, lamps, plant baskets): the tear covers anything that sticks out up to about 1 m, so nothing pokes through it. Ghosts and objects further out still pass in front of it as normal.
- **In front of the wall** (barrels, pots, stalls): these are skipped, and the tear goes on the building behind them. Driving through a stall and then a house gives one tear, on the house.
- **Beside the hit:** near a corner, the tear slides along to stay on the wall, so it never hangs in the air. It also stops at the ground.

## Other cases

- **Joined houses:** one tear in and one out. No tears on the hidden walls between them. Houses less than 2 m apart count as joined.
- **Boost runs out inside:** the game already keeps the ghost moving until it's clear, and the exit tear plays then.
- **Falling, respawning or the round ending while inside:** no exit tear.
- **Grazing a corner:** no tear unless the middle of the ghost goes through the wall.
- **Four ghosts at once:** each has its own tears, reused rather than made fresh each time, so there's no hitch.

## Approaches

1. **Glowing sheet (picked):** a flat animated sheet in front of the wall. It uses the proven way the boost sparks are hidden from the booster. Parts that stick out could poke through, which the small-object rule above handles.
2. **Projected onto the wall:** wraps over every detail, but can also paint the ground and passing ghosts, and hiding it from one player is unproven here.
3. **Real holes in the buildings:** ruled out. Every building material would change, and the models are empty inside.

## How it fits the game

- A new per-scooter component, added the same way as `BoostFlare` and sharing its owner-camera check.
- It watches the ghost's path each physics step while boosting or phasing, and finds the wall by casting along that path on the `IsPhaseable` layer. The existing `phasing` flag comes on too late for this, because both ends of the scooter must already be inside.
- The exit point is found by casting back from outside.
- Each machine works this out for every scooter it shows, including remote ones, so there is no new network message.
- One new unlit shader draws the tear. It must work on Windows, Mac and Linux.

## Not included

- New sounds. Phasing already has one.
- Any change to boosting, stealing or collisions.
- Any change to what the boosting player sees.

## Done when

- Tests cover the size rule, tree exclusion, skipping small objects, joined houses, corners and hiding from the owner.
- Captured pictures show the tear on a plain wall, over a window and a lamp, near a corner, and from the booster's own view (nothing there).
- The GDD and TDD describe it, and a playtest item is added to the editor to-do list.

## Left to the builder

Exact noise and spark values, how tears are reused, and how trees are told apart from buildings.
