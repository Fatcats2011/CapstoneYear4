# Gameplay trailer: design

Approved by Ryan in chat, 2026-12-16.

## Why

A Steam gameplay trailer that makes people buy the game. It sits beside the cinematic trailer and answers "what do you actually do?"

## Goals

- Phase boost within the first 5 seconds.
- Every important mechanic: pickup and delivery, drift, ramps, boost, stealing and doubling value, river falls, the Golden Order.
- All five modes (Standard, Gold Rush, Kings Crown, Infection, Hot Potato), plus a taste of low gravity and high speed.
- Split-screen, online and CPU rivals.
- Little skits and funny moments.

## Rules

- Every picture is real in-engine footage of the running game. No Blender shots, and nothing from the cinematic except the logo.
- All footage is recorded fresh from the current game. The November footage in `../TrailerFootage` is outdated and not used.
- Nothing is shown that the game can't do. Staging may place riders and steer them, but boosts, steals, deliveries, falls and mode events come from the game's own rules.
- The game project itself doesn't change. Staging lives in `tools/trailer` and goes only into the private capture copy.

## Shape: about 70 s, 1920x1080, 60 fps

| Time | Shot |
|---|---|
| 0-5 s | Cold open: chased towards a dead end, boost straight through the building. Logo hit |
| 5-18 s | The job: grab an order, drift, ramp, deliver, get paid |
| 18-32 s | Stealing: smug courier robbed by a rival bursting out of a wall; the package changes hands again and again, doubling; the last thief drives into the river |
| 32-50 s | Modes: Mother Lode, crown pile-on, Infection's white ghosts through walls, Hot Potato passed on at the last second. Quick low gravity and high speed shots |
| 50-58 s | Four-player split-screen, online, CPU rivals |
| 58-70 s | Golden Order fight, podium, end card |

- **Camera:** the player's view for driving, boosting and modes. Free cameras in the live game for the skits only.
- **UI:** hide the compass, boost gauge and most of the scoreboard. Keep money pop-ups, steal stamps and the Hot Potato fuse.
- **Text:** short cards in the game's font (Jack's Candlestick), e.g. "BOOST THROUGH WALLS", "STEAL EVERYTHING".
- **Sound:** `FINAL_MAINTHEME.wav`, then `FinalThemeApril11.wav` for the finale, with the game's own sounds on top.
- **Cast:** four different colours and hats, as in the cinematic: purple with no hat, orange with the cap, blue with the top hat, green with sunglasses.
- **End card:** logo and "WISHLIST ON STEAM". "BUY NOW ON STEAM" if the game is on sale when it goes up.

## Approaches considered

1. **Player's view plus free-camera skits (picked).** Honest about what buyers will play, and the jokes read.
2. Player's view throughout. The most literal gameplay, but faces and jokes are hard to read from behind.
3. Re-cut the November footage. Fastest, but out of date and unstaged.

## Left to the builder

Exact locations, camera angles, cut points, card wording and how the staging is coded.
