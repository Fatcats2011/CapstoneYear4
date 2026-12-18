# Steam store page overhaul

Built from the 2026-12-16 handoff and its design canvas. On 2026-12-17 the header, short description, About text and cards (as MP4) were saved in Steamworks as an unpublished draft. Still to do there: publish it, then the tags, which the Tag Wizard publishes on its own. `text/live_before_2026-12-17.txt` and `header/header_live_before_2026-12-17.jpg` are what the live page had. Open `preview.html` to see it all together.

| Path | What it is |
|---|---|
| `header/header_capsule_920x430.png` | The header capsule to upload (`_1840x860` is the same at double size) |
| `cards/card_N_*.mp4`, `.webm` | The seven About cards, 1170 x 380, 8.4 MB of MP4 in all. Upload the MP4 or the WebM, not both |
| `cards/frames/` | Each card's frame and title with a clear gameplay window |
| `text/` | Short description, About text and tag order, ready to paste |

## Rebuild

- Header: `python tools/store-page/header.py`. The building outlines in `tools/store-page/masks` come from the game's prefabs (`building_masks.py`, run in Blender).
- Cards: edit `tools/store-page/cards.json`, then `python tools/store-page/cards.py [card numbers]`. A card has one `clip` or several `cuts`, each with `start`, `seconds` (12 at most in all) and, to reframe, `focus` and `zoom`; `speed` 0.5 plays a cut at half speed, and `loop` 0.3 dissolves its end into the 0.3 s before its start. Card 6 is one exact lap (3.9 s) of a steady drift circle, so it loops.
- Footage: filmed for the cards on 2026-12-16 on commit be3d4f29 (spirit wisps, wall tears, clash ring) into `../StoreCards/footage`, none of it from the trailer. After a change to how the game looks, run `python tools/trailer/build.py` first. To film a shot again, set `DOA_TRAILER_OUT` to that folder and run `python tools/trailer/stage.py <full path to tools/store-page/stages/<file>.json> [shot names]`, then `cards.py`.

## Changed from the handoff, to match the game

- Card 2 is titled "Couch or online.": couch players online are switched off (`OnlineRules.OnePlayerPerMachine`).
- Bots fill seats on the couch and in friend lobbies, never in matchmaking (`BotFill.On`).
- Boosting into a rival steals from them and spins them out.
- Ghosts emote by themselves in a match; no button sends one.
- The purple flame burns on the scoreboard only. In the world a stolen package grows and wears a stamp (x2, x4), so the text says so and card 5 shows the stamp going from x2 to x4.
- The highlight reel plays after the last wave, before the Golden Order.

## Still to do

- Screenshots: the 12 in `screenshots/` were added to the page on 2026-12-17 after the 9 old ones (21 in all); order and pruning are Ryan's. Until then the seven on the live page stay as placeholders, in this order: street race, four-player split-screen, two couriers chasing a package, town square, courier close-up, graveyard, boardwalk. The new wall boost, flame steal and Golden Order shots go in slots 1, 2 and 5. The flame shows only if the scoreboard is in the picture.
- Clear the commercial licence for Jack's Candlestick.

**2026-12-17, later:** release date saved as Mar 31, 2027, 1:00 PM EDT (shows Q1 2027). It only takes effect when the store page is published; the old live date, Jan 1, locks about Dec 18, 11 PM EST. Card 5 refilmed as one side-on shot (`c5_chase`): the old front view showed the scooter's open underside in the wheelie and cut harshly between two cameras. The new clip is in the draft.

**Follow-camera shake:** scooters move at 50 physics steps a second with no smoothing, so a `follow` shot judders in a 30 fps card unless one card frame is a whole number of steps. Film these at `slow` 0.6 (one step a frame) or 1.2 (two). Cards 1 and 5 use 0.6, card 6 uses 1.2 (a lap is 4.05 s).

**2026-12-17, evening:** the store page is public, published from Ryan's account with the original About wording. Ryan's edited English text was lost from the draft and is kept in `text/localized/store_page.txt` (block `english`).

## Languages

The page is translated into the 15 other languages the game has. **Live since 2026-12-17:** uploaded to the draft (text files, 105 card clips, 12 new screenshots, 21 in all) and published by Ryan the same evening. Ryan's edited English went live the same night, so all 16 languages match `store_page.txt`. Claude wrote the translations and an AI proofreader checked them; no native speaker has.

- Words: `text/localized/store_page.txt`, one block per language. The seven card titles are the last seven lines of a block.
- `python tools/store-page/localize.py text` writes the files for Steam's Localization tab into `text/localized/upload`. `storepage_1421499_english.json` replaces the English text too.
- `python tools/store-page/localize.py cards [language...]` writes the translated card clips to `../StoreCards/localized/<language>/`. Each belongs in the same image group as its English card, set to its language.
- The card font lacks many Polish, Turkish, Czech, Romanian and Hungarian letters; `localize.py` builds them from the plain letter and a mark in a temporary copy of the font.
