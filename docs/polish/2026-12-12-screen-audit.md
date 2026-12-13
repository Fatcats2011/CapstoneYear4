# Screen audit, 2026-12-12

A local 4-player game played by test pads from the title screen to the results, filmed at 1920 x 1080 with
`ScreenTourCapture` (run it by name; the shots go to `Logs/screen-tour`, with `tour.txt` listing each one's game state,
cameras and canvases). The shots kept here are in `screen-tour-2026-12-12/`.

Ranked by how cheap the moment makes the game look. "Bigger" marks the items the planned bigger jobs already cover.

## 1. Pause screen (bigger: pause design)
- `040-pause-0.jpg`: RESUME / RESTART / CONTROLS / MENU float straight on the live scene. Nothing dims the scene and there is no panel.
- The other three views just say PAUSED and CONTROLS. They don't say who paused.
- The pause menu's "A SELECT" prompt lands on the centre scoreboard (`040-pause-scoreboard-crop.jpg`).

## 2. Scoreboard
- In split screen it is grey bars with money in a plain system-style font. Every other screen uses the comic font and purple
  panels, so it reads as placeholder (`040-pause-scoreboard-crop.jpg`).
- It shows over the opening cutscene (`028-cutscene-2.jpg`): the game is already in MainLoop under the cutscene, and
  `Scoreboard.ShowsIn` counts MainLoop as driving. **Fixed 2026-12-12:** the board now hides while a full-screen camera covers the views (`CameraBudget.CoveredNow`).
- In the centre layout the golden round's GO! lands on top of it (`049-golden-round.jpg`).

## 3. Results podium (bigger: podium redesign)
- `058-match-end-8.jpg`:
  - Tree branches cut across the podium.
  - Fourth place stands alone at the far right with a gap before its card.
  - Each card is hard to match to its ghost.
  - "WAITING FOR PLAYERS... 11" is crammed against "EMPLOYEE OF THE MONTH" and has no backing over the bright windows.

## 4. Options (bigger: options overhaul)
- The page tabs (LB GENERAL ... RB) sit on the very top edge, and the logo runs into them (`011-options-tabs-crop.jpg`).
- GENERAL looks different from the other pages: bigger labels, and OFF / ON as two choices with diamonds. The other pages show
  one smaller value per row (`011` vs `012`).
- The scooter-on-a-stand prop takes the right third of every page and says nothing about the settings.
- The menu snaps open: four shots across the first half second are identical.

## 5. Player select
- "MATCH RULES" at the bottom centre is in a plain font and overlaps player 4's customise box (`020-playerselect-4.jpg`).
- Each company logo (DOORDEATH...) is cut off by its customise box.
- The "TONIGHT'S SHIFT: STANDARD" tag sits across two players' quarters.

## 6. Credits
- `014-credits.jpg` caught the start of the roll. Filmed over 24 s it is a full roll ending on the Boo Crew logo, a QR code
  and the game's logo: fine as it is.

## 7. Transitions
- Title → Options and Options → Title are hard cuts. Title → Player Select has the ghosts pop in, but nothing moves the screen.
- The spawn-in animations (bigger) would cover the lobby side.

## What looks good
- Title screen with the riding ghosts, the cutscenes, the golden-round intro and the results cards all hold together.

## Not covered by this tour
- Online screens (Dispatch board, matchmaking), the highlight reel (this match had no moments), and the Controls page.
- Shots of the loading screen came out mirrored with menu text on top. That is the capture: the loading screen is a picture
  drawn by its own camera, which the tour moves. Don't trust those frames.
- After the tutorial is skipped by code, the players start in the tutorial lanes, so the driving shots show an empty plain.

## Done the same day
- 2: scoreboard restyled (purple card, comic font, gold money), hidden over cutscenes, and a centred board waits until GO! is gone.
- 3: the results vote sits on a dark card, kept clear of the title. The tree branches and podium framing are left for the podium redesign.
- 4: the page tabs moved right of the logo. Making GENERAL match the other pages needs its scene-drawn rows rebuilt in
  code, so that goes with the options overhaul.
- 7: Options, Credits, player select and the title screen fade in.
- 3, later: the two results trees moved to the screen's sides, and the cards close up beside the winner's, so last place's card
  sits under its ghost (`after-podium.jpg`).
- 4, later: GENERAL's FULLSCREEN is a built row like the other pages' (`after-options-general.jpg`). Still open for the options
  overhaul: the scooter-on-a-stand prop (the language flag sits on it).
