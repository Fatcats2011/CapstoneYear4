# Local player names (short design)

Approved by Ryan on 2026-12-20 ("Spell it"), from the proposal of 2026-12-19.

## Why

In Local Play, people can't tell each other apart on the scoreboard. With 2 or 4 players the board shows only a picture, and every player starts as the same purple ghost, so the pictures match too.

## Goals

- Each local player can spell a short name in player select, with a pad or the keyboard.
- The name shows on the scoreboard in every layout (2 and 4 players included), on the results, and anywhere else a player's name is shown.
- Names are remembered per player number across launches.
- Local players start as different colour ghosts.

## Non-goals

- Online names: online keeps Steam names, and X keeps opening Dispatch's customise pop-up.
- A full on-screen keyboard, accents typed on a pad, or a word filter (the names never leave the PC).

## Approaches considered

1. **Spell it, arcade style (picked):** up to 5 letters. Quick on a pad, can be your real name, and fits a compact scoreboard row.
2. Pick from a list of ready-made names: fastest, but not your own name.
3. Full on-screen keyboard: any name, but slow on a pad, and long names don't fit the board.

## The design

- **Lobby:** a NAME row sits above the colour and hat rows in each player's panel. It reads `NAME  RYAN`, with an X prompt (Q on a keyboard).
- **Editing on a pad:** X starts editing. The current letter is underlined. Up and down change it (space, A to Z, 0 to 9), left and right move between the 5 places, and X, A or B finish. While editing, the d-pad doesn't change colour or hat, and A doesn't ready.
- **Editing on a keyboard:** Q starts editing. Typed letters and digits go in, upper case, up to 5. Backspace deletes, and Enter or Q finishes.
- **Saving:** each player number's name is kept in `names.cfg`, next to `settings.cfg`. Spaces are trimmed, and an empty name is no name.
- **Shown names (offline):** a player's own name comes first. With none, player 1 shows their Steam name, and anyone else shows "Player N" on full rows and "PN" on compact rows.
- **Compact rows** gain a name column after the picture, so the 2 and 4 player boards name everyone. Long names (Steam names, bot names) shrink to fit.
- **Starting colours:** offline, a player who joins gets the ghost colour for their player number: purple, red, green, blue. They can still change it.

## Left to the builder

- Exact sizes, the font size and the underline's look, matching the lobby's purple cards.
- Keep the compass gap and the screen edges clear (ScoreboardTests already check those).
