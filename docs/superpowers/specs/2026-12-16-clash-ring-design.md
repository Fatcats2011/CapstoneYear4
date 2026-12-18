# Clash ring: design

Status: approved by Ryan in chat, 2026-12-16.

## Why

When two boosting players hit each other, they pass straight through and nobody steals. All that marks it is a bigger version of the ordinary bump sparks, in no one's colour. Both players went all in, so it should feel like a big clash. (The reason is Claude's reading, not corrected by Ryan. The "big clash" feeling is Ryan's choice.)

## What players see

- **The ring:** a flat shockwave races out along the road from where the two met. Half is in one ghost's colour and half in the other's, with a thin white outer edge and a fainter ring inside.
- **Which half is whose:** each ghost's colour spreads the way that ghost is heading.
- **The flash:** a short white flash where they met.
- **The streaks:** bits of both colours fly outwards. They replace today's plain spark burst.
- **Who sees it:** everyone, including the two players, in split-screen and online. CPU rivals set it off too.
- **Starting values, to tune by eye:**

| Value | Amount |
|---|---|
| Ring size at its widest | 38 m across (was 19 m: playtest, 2026-12-16) |
| Reaches full size in | 0.6 s |
| Starts to fade at | 0.4 s |
| Gone after | 1.2 s (was 0.95 s) |
| Flash | 0.22 s |

The size and timing come from the mockup Ryan picked. Tested there with the game's real camera, the ring is clear for about 0.6 s to the two players and 0.8 s to a rival driving past. From 45 m away it is a thin line, and Ryan chose to keep it flat knowing that.

## The ground

- **Kerbs and slopes:** the ring bends to follow them. At 400 random spots on the map, about 4 in 10 had more than 12 cm of height change under a ring this size.
- **Edges:** it stops where the ground drops away, such as the side of a dock, and doesn't hang over the water.
- **Houses:** it stops at the walls and never climbs them.
- **Scooters and props:** it passes under them and isn't painted onto them.

## Other cases

- **In the air:** if the ground is more than 3 m below the clash, only the flash and streaks play.
- **Inside a building:** the same ring plays on the ground there. Players outside don't see it through the walls.
- **Both going the same way:** the halves split along the line where they pushed into each other.
- **Two ghosts of the same colour** (Infection): the whole ring is that colour.
- **Once per clash:** the game already counts a clash once per pair, and the ring follows that.
- **Several clashes at once:** each gets its own ring, reused rather than made fresh, so there's no hitch.
- **Reduce motion on:** no white flash. The ring and streaks still play.

## Approaches

1. **Draped ring (picked):** the game checks the ground around the spot once and shapes the ring to fit. The most work, but right on every street.
2. **Decal:** projected onto whatever is below. It follows the ground by itself, but would also paint scooters, carts and walls nearby.
3. **Flat sheet:** the quickest, but it would sink into the ground or float above it at too many spots.

## How it fits the game

- It takes the place of `PeterSparker.CreateClashBurst`, which already runs once per clash on every machine (`OrderHandler.Hit` in local play, `OnlineSteals` online). The call now also says which two players clashed, for their colours and headings.
- No new network message.
- The ground is read once, when the clash happens, by casting down at points around the spot.
- One new unlit shader draws the ring. It must work on Windows, Mac and Linux.
- Colours come from the ghosts' bodies, as the wall tears do, so colourblind colours carry over.

## Not included

- Sound. A clash has none today. If Ryan wants one, it will be picked from free sources with Ryan's OK.
- Any change to the rumble, stealing, passing through each other, or the rules.

## Done when

- Tests cover the two colours and headings, kerbs, slopes, drops, walls, mid-air clashes, one ring per clash and Reduce motion.
- Captured pictures show the ring on a level street, over a kerb, at a dock's edge and beside a house, from a clashing player's camera and a rival's.
- A test match with two boosting players shows one ring, seen by both players' cameras.
- The GDD and TDD describe it, and a playtest item is added to the editor to-do list.

## Left to the builder

How many points are checked on the ground, how rings are reused, and exact brightness and streak counts.
