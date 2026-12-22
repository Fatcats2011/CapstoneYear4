# New ghost fountain

Approved by Ryan 2026-12-21: "Build it and open it in blender for me to see".

## Why

The fountain is the landmark of the city square and the backdrop of the golden round's courtyard. The current one is a
half-collapsed brick bowl with still water, and its statue is hard to read: the baby hides the big ghost's face, and the
statue is under half of the height.

## What

- **Size:** the current fountain's, 2.2 x 2.2 x 1.42 model units (17.4 m wide, 11.3 m tall in the city). Same origin,
  same ground level, so it drops into the same prefab.
- **Statue (about 60% of the height):** the big ghost leans back and holds the baby out in front of it and above its head, as
  the old statue did (Ryan, 2026-12-21). The baby faces its parent and reaches down to it, and is high enough that the big
  ghost's face still shows from the front. Both come from the player ghost's own model, floating hands included: the
  game's ghosts have no arms (Ryan, 2026-12-21, on the first version).
- **Basin:** whole eight-sided bowl, two steps, corner posts and a chunky rim, built from separate bevelled blocks. A few
  chipped corners; no collapsed side, and no painted cracks (they repeated too much). The wall is lower than today's, so the water shows.
- **Water:** four horned ghost faces round the pedestal, their horns set into their heads, each pouring a moving stream into the pool.
- **Colours:** the game's gold, stone tones and green water.
- **Textures (Ryan, 2026-12-21: "a slight details pass and some texture work"):** its own 2048 stone sheet of 24 painted
  block faces, with worn edges, moss low down, rain stains under the rim and a wet line at the pool; and a 1024 gold,
  slightly aged and hand-beaten. Every mark is soft, so nothing reads as a repeat. Colour and normal map for each.
- **Small details:** a round plinth with a gold band under the statue, coins in the pool and a few on the rim, foam where
  the water meets the stone.
- **Collision:** unchanged (one round collider).

## Not doing

New sounds, gameplay on the fountain, changes to the square or the courtyard round it.

## Approaches

1. **Scripted in Blender from the player ghost's model (picked).** On model, repeatable, easy to tune, no downloads.
2. An AI-generated 3D model: quick, but off model, messy geometry and one baked texture.
3. Repair the current mesh: cheapest, but keeps the pose and proportions that are the problem.

## How

- `tools/fountain/stone_sheet.py` paints the stone; run it first. The gold is baked during the build.
- `tools/fountain/build_fountain.py` builds `Assets/Models/City Center Models/Source~/Ghost_Fountain.blend`. Unity ignores
  `Source~`, so nothing in the game changes until the look is approved.
- **Checks:** bounds against `Fountain.fbx`, triangle count, renders from every side.
- **After approval:** export, move the textures out of `Source~`, make the fountain its own stone and gold materials (the
  game's `Fountain` and `GhostGold` materials are shared with other things), swap the mesh in the shared fountain prefab, refit the pool and the glow, scroll the
  streams, rebake the city's lighting, update the GDD and TDD.
