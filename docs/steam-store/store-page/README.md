# Steam store page overhaul

Built from the 2026-12-16 handoff and its design canvas. Nothing here is on Steam yet. Open `preview.html` to see it all together.

| Path | What it is |
|---|---|
| `header/header_capsule_920x430.png` | The header capsule to upload (`_1840x860` is the same at double size) |
| `cards/card_N_*.mp4`, `.webm` | The seven About cards, 1170 x 380, 8.6 MB of MP4 in all. Upload the MP4 or the WebM, not both |
| `cards/frames/` | Each card's frame and title with a clear gameplay window |
| `text/` | Short description, About text and tag order, ready to paste |

## Rebuild

- Header: `python tools/store-page/header.py`. The building outlines in `tools/store-page/masks` come from the game's prefabs (`building_masks.py`, run in Blender).
- Cards: edit `tools/store-page/cards.json`, then `python tools/store-page/cards.py [card numbers]`. A card has one `clip` or several `cuts`, each with `start`, `seconds` (12 at most in all) and, to reframe, `focus` and `zoom`.
- Footage: filmed for the cards on 2026-12-16 into `../StoreCards/footage`, none of it from the trailer. To film a shot again, set `DOA_TRAILER_OUT` to that folder and run `python tools/trailer/stage.py <full path to tools/store-page/stages/<file>.json> [shot names]`, then `cards.py`.

## Changed from the handoff, to match the game

- Card 2 is titled "Couch or online.": couch players online are switched off (`OnlineRules.OnePlayerPerMachine`).
- Bots fill seats on the couch and in friend lobbies, never in matchmaking (`BotFill.On`).
- Boosting into a rival spins them out; you don't pass through them.
- Ghosts emote by themselves in a match; no button sends one.
- The purple flame burns on the scoreboard only. In the world a stolen package grows and wears a stamp (x2, x4), so the text says so and card 5 shows the stamp going from x2 to x4.
- The highlight reel plays after the last wave, before the Golden Order.

## Still to do

- Screenshots: Ryan is making the new ones. Until then the seven on the live page stay as placeholders, in this order: street race, four-player split-screen, two couriers chasing a package, town square, courier close-up, graveyard, boardwalk. The new wall boost, flame steal and Golden Order shots go in slots 1, 2 and 5. The flame shows only if the scoreboard is in the picture.
- Clear the commercial licence for Jack's Candlestick.
