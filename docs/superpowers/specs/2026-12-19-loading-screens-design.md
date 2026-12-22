# Loading screens overhaul: design

Date: 2026-12-19. Branch: steam-phase1a. Status: approved by Ryan 2026-12-19.

Mockups (layout only, stand-in art): `.superpowers/brainstorm/1060-1797712046/content/loading-screens-v3.html` (English) and `loading-screens-lang.html` (German, Hungarian, awkward names).

## Why

The two loading screens are still pictures with English words painted in. They show the same controls every time and say nothing about the match being loaded. The game now has five modes and a set of modifiers, 16 languages, rebinding, and a leaderboard that names players by company, which most players don't recognise as themselves.

Ryan wants screens that move and that tell players what they need quickly. By the time the match starts a player should know:

1. which mode they are playing
2. that mode's rules
3. the controls
4. which modifiers are on
5. before the golden round: who is who on the leaderboard

## Goals

- One pre-match screen that changes with the mode, the modifiers, the players and their devices.
- One golden round screen with a leaderboard that identifies players by ghost, colour and name.
- Every word is live text from the strings table, readable in all 16 languages.
- Mode-specific tips along the bottom, a new one every 4 seconds.
- Online, the screen stays long enough to read.

## Non-goals

- The splash screen, cutscenes, results and lobby are untouched.
- No per-player control display in couch play (see Controls picture).
- No new sounds. (Sounds only come from CC0 sources with Ryan's OK.)
- No "first time you meet a mode" extra hold.

## Anti-goals (these would make it a failure)

- **Discouraging players.** The golden screen must not show the golden order's top value, who can or cannot still win, or gap-to-first figures. Ryan: "players might just quit".
- **Cut-off or unreadable text** in any language, including accented capitals and long words.
- **Controls as a word list.** Ryan: "visuals help people more than words". Controls are a picture of the device with labels pointing at buttons.
- **Slow online starts.** No more waiting online than the 8-second minimum.

## Screen 1: before a match

Layout as in the mockup, top to bottom:

- **Mode name** (top left, large) and one **win line** under it.
- **Modifier badges** (top right): only what differs from normal, icon plus name, the same list the lobby card shows (`HouseRules.Modifiers`). They wrap to a second row when they don't fit. Standard with no changes shows no badges.
- **Rule tiles** (left column): three numbered tiles, each an icon and a short line.
- **Controls picture** (right, the largest thing on the screen): see below.
- **Player strip** (bottom): one slim card per player in seat order: ghost, player colour, name, seat label, and a ready mark. A keyboard player's card says so; a CPU driver's card says CPU and is always ready.
- **Tip line** (very bottom).

### Mode content (English drafts)

The builder checks each line against the code and the GDD before it ships; a line that is not true gets reworded, not shipped.

| Mode | Win line | Tile 1 | Tile 2 | Tile 3 |
|---|---|---|---|---|
| Standard | EARN THE MOST MONEY TO WIN | PICK UP A PACKAGE | DELIVER IT TO EARN MONEY | BOOST INTO A RIVAL TO STEAL THEIR PACKAGE |
| Gold Rush | EARN THE MOST MONEY TO WIN | CARRY THE MOTHER LODE HOME | COLLECT THE GOLD IT DROPS | A STEAL IS WORTH DOUBLE IN THE LAST {0} SECONDS |
| Kings Crown | HOLD THE CROWN THE LONGEST TO WIN | PICK UP THE CROWN | YOU EARN POINTS WHILE YOU HOLD IT | BOOST INTO THE CROWN HOLDER TO TAKE IT |
| Infection | EARN THE MOST POINTS TO WIN | ONE PLAYER STARTS INFECTED | INFECTED: BOOST INTO OTHER PLAYERS TO INFECT THEM | FREE PLAYERS EARN POINTS WHILE THEY STAY FREE |
| Hot Potato | BE THE LAST PLAYER LEFT | ONE CURSED PACKAGE WITH A HIDDEN TIMER | BUMP INTO A RIVAL TO PASS IT ON | WHEN THE TIMER ENDS, THE HOLDER IS OUT |

These drafts were corrected on 2026-12-19 against the game's own mode descriptions (`rules.desc.*` and `mode.start.*` in `tools/strings_en.py`) and the numbers in `GoldRushRules` and `TimedModeRules`. Those existing lines are the reference for what each mode really does.

With STEALS off in Standard, tile 3 becomes a line about harder orders paying more.

### Controls picture

- One shared picture, drawn by the game: a clean device picture with no words in it, live text labels outside it, and lines from each label to its button.
- Labels: Brake, Steer, Accelerate, Drift, Boost, Camera.
- **Which picture (Ryan's decision):** the picture only ever shows devices in use on this machine.
  - Everyone here on controllers: the controller picture.
  - Everyone here on the keyboard: the keyboard picture.
  - Controllers and the keyboard together on this machine: the picture switches between controller and keyboard every 8 seconds, starting with the controller, with a short fade. There is no corner key box.
  - Online, each machine shows only its own player's device, never another machine's.
- A machine with both devices that is playing online may only have the 8-second minimum on screen, so there it switches every 4 seconds so both pictures are seen (Claude's call).
- **Rebinds (Claude's call):** only one player can ever be on the keyboard (`docs/controls.md`), so the keyboard picture always shows that player's own keys. The controller picture shows a player's own buttons when they are the only controller player on this machine, and the default buttons when several controller players share it.
- Button names inside labels and prompts follow the existing button-prompt setting (Xbox, PlayStation, keyboard).
- The clean device pictures are new art made from the existing loading art (the keyboard picture was already produced by `tools/loading-keyboard-art.py`). No new painted artwork is commissioned.

### Player strip details

- Name: the same name the in-match scoreboard shows for that seat (Steam name, bot name, or "Player N").
- Ghost: the player's own ghost with their colour and hat, as on the in-match scoreboard (Claude's call: always the ghost here, never the Steam picture, because the ghost is what players look for in the match).
- Ready mark, local: the player's ready button, turning into a tick when they press it.
- Online, every machine already has each seat's name, colour and hat before the load, because the lobby and the in-match scoreboard show them; the builder confirms this and no new host broadcast is expected.
- Ready mark, online: a tick when that machine has loaded, if the host already knows it; otherwise no mark online (Claude's call).

## Screen 2: before the golden round

- **Title:** GOLDEN ORDER.
- **Left:** three picture tiles: ONE GOLDEN PACKAGE / WORTH MORE THE LONGER IT'S HELD / BOOST INTO THE HOLDER TO STEAL IT.
- **Right: leaderboard,** one row per player in placement order: place, ghost, colour, name, seat label, money. No company name. Nothing else.
- **Bottom:** the ready prompt with its count, or online the countdown bar; then the tip line.
- Only Standard has a golden round (ModeRules: GOLDEN ORDER is a Standard rule; Gold Rush's big moments are its Mother Lodes), and only with GOLDEN ORDER on. Every other load through this screen (Gold Rush, Kings Crown, Infection, Hot Potato, or Standard with it off) is the RESULTS page below.
- When the match has no golden round (GOLDEN ORDER off, or a timed mode passing through this load on its way to the results), this load shows the leaderboard only, titled RESULTS, with no tiles and no ready press. Online it still takes the 8-second minimum and shows the countdown bar, as every non-rematch online load does (see Timing). The figure in each row is that seat's score exactly as the in-match scoreboard shows it (Claude's call).

## Tips

- Each mode has its own list; only the list of the mode being loaded shows. The golden screen has its own list. (Ryan's decision.)
- A new tip every **4 seconds** (Ryan's decision). Random start; no repeat until the list has been through once.
- A tip about something switched off in this match is skipped.
- A draft line that turns out untrue is reworded to be true; if it can't be, it is dropped. No list ships with fewer than three tips: top a short list up with true general driving tips (Claude's call).
- Draft lists (to be checked for truth like the tiles):
  - **Standard:** a stolen package is worth double, each time it is stolen · a steal pays a small bonus at once · harder orders pay more · a bigger package has been stolen more often · hold a drift through a corner for extra speed · the ring under your scooter fills when boost is ready.
  - **Gold Rush:** the mother lode slows whoever carries it · collect the gold it drops · a steal is worth double in the last {0} seconds.
  - **Kings Crown:** you only earn points while you hold the crown · the crown slows your boost recharge · you can boost through buildings.
  - **Infection:** every infected player turns the same colour · an infected player earns points for each catch · you can boost through buildings.
  - **Hot Potato:** any bump passes the package, with or without boost · the package glows brighter when the timer is nearly over · falling in water does not stop the timer.
  - **Golden round:** the golden package keeps its value when stolen · the longer it is held, the more it is worth · boost comes back slower while you carry a package.

## Timing

| Load | Today | New |
|---|---|---|
| Local, first match | Ready prompt appears 5 s after loading finishes, then waits for every player | Ready prompt appears as soon as loading finishes, but never sooner than 2 s after the screen has covered the lobby, so a press carried over from the lobby can't skip it (the 2 s is Claude's call). Then it waits for every player; the press is what gives players time to read |
| Online, any match load | Shows as soon as every machine has loaded | Shows when every machine has loaded **and** the screen has been up 8 seconds, with a small countdown bar (Ryan's decision). The 8 s is a floor counted from when the screen has finished covering, never added on top of a slow load: the match shows at whichever comes later. The host decides, so every machine leaves together |
| Golden round, local / online | As the two rows above | As the two rows above |
| Rematch and Restart | Shows by itself 8 s after loading finishes (the scene's `loadingScreenDelay`), no ready press | Shows by itself 2 s after loading finishes (Ryan, 2026-12-22: shortened from 8 s), and no extra online minimum on top. The golden round load later in a rematch is a normal golden load, not a rematch load |
| Back to the menu | Controls picture, shows by itself 8 s after loading finishes | The frame and the game logo only (Claude's call); shows by itself 2 s after loading finishes (Ryan, 2026-12-22) |

## Movement

"Dynamic" means the screen is alive, not that it is busy:

- Tiles and player cards arrive one after another; ready ticks pop; the tip line changes with a short fade; the countdown bar drains.
- Ghosts on the cards idle if that is cheap; a still ghost is acceptable.
- With **Reduce motion** on, everything appears in place with fades only.
- Nothing on the screen may slow the load itself.

## Languages and readability (Ryan's requirement)

- Every word comes from the strings table (`tools/strings_en.py`, `tools/strings_tr.py`, then `python tools/strings.py`). Roughly 40 to 50 new lines, translated into the 15 other languages by Claude and marked unreviewed like the rest.
- **Wording that translates (Ryan's requirement).** The English lines are written to be translated, and every line is checked against these before it goes in the table:
  - **Plain words, no idioms or slang.** The first drafts had "tick up", "last ghost standing", "goes off", "grab", "drains" and "puts you out"; all were replaced above. No puns, no rhymes, no jokes that depend on English.
  - **The game's existing terms.** Use the words already in the strings table and their existing translations: steal, boost, drift, golden order, crown, infected, caught, free, cursed package, out, bots. Infection lines say "infected" and "free", not "hunter" and "survivor", to match the in-match lines.
  - **One whole sentence per line.** Never build a sentence in code from pieces: word order differs by language. A coloured word is marked inside its line so the translator can move it.
  - **Numbers and buttons are slots.** A number from the game's tuning ("the last {0} seconds") and any button name are filled in by the game, never typed into the line, and each line with a number is checked in the languages with several plural forms (Polish, Czech, Romanian).
  - **No gendered player words where a verb will do.** "Player" and "you" over "hunter", "holder", "winner" where the language would need a gender; translators may rephrase.
  - **Capitals are stored, not made.** Lines are written in capitals in the table. The game does not upper-case them itself, because that breaks Turkish (i / İ) and German (ß).
  - **Short.** A tile line aims for eight English words or fewer, so the longer languages still fit two lines.
  - **Flag, don't force.** A line that has no natural translation in some language is reworded in English first; if it still fails, that language gets its own wording that means the same thing.
- **Wrap before shrinking:** every text box has room for two lines. Text shrinks only after that.
- **A smallest size:** text never goes below a floor the builder sets by eye at 1080p. A line that still doesn't fit is reworded in that language. Game text is never cut off.
- **Accents:** line spacing leaves room for capitals with marks above (Ő, Ř, Ş), using the game's existing accent handling.
- **Player names** are the one exception: they shrink to the floor, then end in "…". They never push or cover the money figure. Names use the same cleaning the scoreboard already applies.
- **Text size:** both screens hold at the 150% text size setting.
- **Checked automatically:** a test puts every new line, in every language, into its box at 100% and 150% and fails if any is cut off or under the floor.
- **Checked by eye:** both screens are filmed in English and in the longest language for Ryan.

## Approaches considered

Ryan left the how to Claude.

1. **Build the screens live on the existing loading canvas (picked).** One layout filled from the match rules, the players and the strings table. Keeps the current wipe, the ready press and the online hold. Any new mode or modifier needs only new lines, not new art.
2. **One hand-built screen per mode in the editor.** Easier to art-direct each mode, but five screens to keep in step, every one needing manual editor work from Ryan, and still needing live text for languages.
3. **New painted pictures per mode.** Ruled out: five modes times 16 languages, and it could never show modifiers, players or rebinds.

## Left to the builder

- How the pieces are split into classes. Follow the project's pattern: pure rules (which picture, which tips, when the screen may close, text fit) separate from the screen, with tests in the test mirror.
- How the live screen sits on the current loading canvas and its wipe. Note the 2026-12-12 audit: captures of the loading screen came out mirrored, so check how it is rendered before building on it.
- Where an online client gets the rules at load time. `HouseRules.Playing` is only set as the match starts; the lobby card already reads the host's shared rules (`ModeLobbyCard`).
- Whether a live ghost can be shown during a load, and the fallback if not (a colour swatch with the hat).
- Icons for tiles and modifier badges: reuse existing game icons where they exist; simple drawn shapes otherwise.
- The exact floor size, fade times and bar look.

## Documents

- GDD: the loading screens, tips, timing and the golden leaderboard. TDD: the new classes and tests. Both get a revision line and a minor version bump.
- `docs/controls.md`: the "Stays English" line and the "doesn't change with a rebind" line both become untrue and are corrected.
- A playtest entry in EDITOR-TODO.

## As built

Deliberate differences found while building (2026-12-20):

- **Controller pictures:** the pad is cut out of the last loading painting (`DOA_LoadingScreenNEW.png`) with its lines and words taken out, and there is a matching PlayStation pad. A player on a PlayStation pad (by the same button-art rule the button prompts use) sees the PlayStation picture, every other pad the Xbox-style one. The words, lines and a small button symbol beside a word are drawn by the game, so they translate and follow rebinds. If a rebind leaves no clean line for a word, it loses its line and shows its button beside it.
- **Keyboard picture:** a grid of six cells in two columns of three, each the player's own key cap(s) and the word, with no lines. The arrow keys are not shown.
- **Switching:** one picture area changes between the kinds of device in use (Xbox-style pad, PlayStation pad, keyboard) every 8 seconds, 4 online, with a short fade. There is no corner keyboard box.
- **Leaderboard-only title:** a load with no golden round is titled RESULTS (the game's existing line), not GOLDEN ORDER.
- **Infection and Hot Potato figures:** Infection is won on points, so its rows show them as a bare number (its in-match board rows show none). Hot Potato is won by being the last one in, not on points ("no score where score doesn't decide", Ryan, 2026-12-20), so its rows have no figure and the name takes the room; the place is the same placement the results use (who went out when).
- **Online minimum:** the host counts the 8 seconds from the start of the round's load, using an injected clock, about 0.4 s before the wipe finishes. The countdown bar counts from the wipe. Leaving or returning to the menu cancels a round still waiting out its minimum.
- **Local pre-match page:** it never shows a CPU card, because local CPU drivers are seated only at the opening cutscene.
- **"PLAYER n":** the seat label stays English in every language (no translated key exists).
