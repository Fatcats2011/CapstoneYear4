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
  block faces, and a 1024 gold, slightly aged and hand-beaten. Colour and normal map for each.
- **Stone (Ryan, 2026-12-22: "out of place with the rest of the area around it"):** dark charcoal, painted flat with a
  second tone, crisp dark joints and a thin worn edge, a little green low down. The first stone was pale, soft and mossy,
  nearly twice as light as the walls and kerbs around it. Ryan picked this one ("C") from four in both levels; the others
  were mid-grey street stone, red-brown town brick, and this stone with a bronze ghost.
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
- `tools/fountain/build_fountain.py` builds `Assets/Models/City Center Models/Source~/Ghost_Fountain.blend` (Unity
  ignores `Source~`) and exports `Ghost_Fountain.fbx`: two meshes, the fountain and its water. The faces are sorted by
  material, because Unity numbers a model's materials in the order its faces first use them.
- **Checks:** bounds against `Fountain.fbx`, triangle count, renders from every side.

## In the game (21 December 2026)

- Approved, with "put it in but keep the original in the file structure".
- **Model, textures, materials, water shader:** `Assets/Models/City Center Models/Ghost Fountain`.
- **Prefab:** `Foutain.prefab` keeps its name and id, so the city and the final area both picked it up. Only its mesh,
  its materials and its water changed. The collider and the boost glow are as they were.
- **Light leaks (22 December 2026):** the lamps over the pool shone down through the rim's open joints and left bright
  slivers on the wall's blocks. The rim now has mortar inside it, the wall's mortar is nearly flush, and the wall runs into
  the corner posts. The levels and their lamps were not touched.
- **Original:** `Assets/Prefabs/Foutain (Original).prefab`, with its model, textures and materials untouched.
- **Light:** the levels keep baked light by object, so the new model has a child object of its own ("Ghost Fountain");
  on the root it took the old model's lightmap and showed as a checkerboard. The lamps round the fountain are baked only,
  so both levels are baked with it (last on 22 December 2026) to give it its warm glow. A new mesh, or new lightmap settings on
  its import, needs another bake of both. The gold has a little light of its own, or its night side goes nearly black.
