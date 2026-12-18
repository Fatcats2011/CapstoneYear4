# Spirit wisps: design

Status: look picked by Ryan on 2026-12-16 (the wisp spiral), from six mockups on real game pictures. It replaces the spirit flame, which Ryan approved, saw in the game and didn't like. The rules for who sees it and when carry over from the flame.

## Why

Other players can't easily tell that someone is boosting. The tail is thin, and the old gold sparks were the same for everyone.

## What players see

- **The wisps:** while a ghost boosts, three lights in its own colour race round the scooter. Each leaves a ribbon that twists away behind and bends round corners.
- **The ghost stays clear:** the spiral is open. A ribbon crosses in front of the ghost for a moment when seen from the side.
- **Kept as they are:** the tail, the wheelie and the sparks where a ghost goes through a wall.
- **Replaced:** the gold boost sparks.
- **Who sees it:** everyone but the player boosting, in split-screen and online, including rivals in the purple view. CPU rivals have it too.

| Value | Amount |
|---|---|
| Across | 2.7 m at the lights, 3.4 m at the end |
| Ribbons | up to 7 m long |
| Spin | about 2.4 turns a second |
| Opens in | 0.12 s, with a short overshoot |
| Closes in | 0.25 s after the boost ends |
| Far away | grows from 25 m, to 1.6 times its size at 60 m |

## Other cases

- **Colourblind mode and Infection:** it takes the colour the ghost is showing at that moment.
- **Falling in, respawning, the round ending:** gone at once.
- **Reduce motion:** it stays, but spins slowly and doesn't overshoot.
- **Highlight reel:** the replayed ghosts have it while boosting too.
- **Hot Potato:** the potato's pink flame is a solid blob, so the two can't be mixed up. Checked in pictures.

## Approaches

1. **A small mesh wound round the way the scooter came, by a shader (picked):** cheap with four players, and it bends with the corners.
2. **Three trail renderers on spinning objects:** less code, but at boost speed a trail has too few points for a smooth spiral, and it can't grow with distance for each camera.
3. **Particles:** they leave dots, not ribbons.

## Not included

- New sounds, or any change to boosting, stealing or what the booster sees.
