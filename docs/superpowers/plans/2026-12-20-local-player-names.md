# Local Player Names Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Local players spell a name of up to 5 letters in player select. It is remembered per player number and shown on every scoreboard layout and on the results.

**Architecture:** Pure rules plus file storage in `LocalNames` (like `BindingStore`). A code-built `NameRow` sits in each player's lobby panel and is driven by `MenuInteractions`. `Scoreboard.NameIn` reads `LocalNames` offline, and compact rows gain a name column.

**Tech Stack:** Unity 2022.3 C#, TextMesh Pro, Input System; NUnit edit-mode tests run with `tools/run-tests.sh`.

**Spec:** `docs/superpowers/specs/2026-12-20-local-player-names-design.md`

## Global Constraints

- Up to 5 characters: space, A–Z and 0–9 from a pad; any letter or digit typed on a keyboard, upper case.
- Offline only: online keeps Steam names, and X keeps opening Dispatch.
- Saved in `names.cfg`, one `seatN=NAME` line per player number (1–4).
- Shown name offline: own name, else Steam name for player 1, else "Player N" (full rows) or "PN" (compact rows).
- Starting colours offline by player number: Purple 0, Red 1, Green 2, Blue 4 (indexes into the colour list).
- Commits only when Ryan says so.

## Review Focus

- A damaged `names.cfg`, or a line holding markup or hidden characters: it loads what it can, and the shown name is plain text (`LocalNames.Clean`).
- A name of only spaces counts as no name.
- A keyboard player's W/A/S/D while typing: it types letters and doesn't move the cursor.
- A long Steam or bot name on a compact row shrinks to fit (TMP auto-size) and doesn't spill.
- Rejoining after leaving: the player's colour and name come back for their number.

---

### Task 1: LocalNames rules and storage

**Files:** Create `Assets/Scripts/Player/LocalNames.cs`, `Assets/Tests/Editor/LocalNamesTests.cs`

**Produces:** `static class LocalNames`
- `const int MAX = 5`, `const string LETTERS = " ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"`
- `string Clean(string raw)`: upper-case, keep letters, digits and inner spaces, trim, cut to MAX
- `char Step(char c, int by)`: next or previous in LETTERS, wrapping
- `string Get(int seat)` (0-based; "" for none), `void Set(int seat, string name)` (cleans and saves)
- `string Short(int seat)`: "P" + (seat + 1)
- `string ToText()`, `void Parse(string text)`, `void UseNoneSaved()` (tests)

- [ ] Tests: `Clean("  ryan!x ") == "RYANX"`, `Clean("abcdefg") == "ABCDE"`, `Clean("   ") == ""`, `Clean("<b>a") == "BA"`; `Step('Z',1)=='0'`, `Step(' ',-1)=='9'`; Parse of `"seat2=BOB\nbad\nseat9=X"` gives `Get(1)=="BOB"`, `Get(0)==""`; ToText round trips.
- [ ] Implement, run `LocalNamesTests`, all pass.

### Task 2: Name row in the lobby

**Files:** Create `Assets/Scripts/Menu/Customization/NameRow.cs`; Modify `MenuInteractions.cs`, `CustomizationSelector.cs`; Test `Assets/Tests/Editor/LocalNamesTests.cs`

**Produces:** `class NameRow : MonoBehaviour`
- `static NameRow Build(Transform selector, int seat)`: a purple card above the colour row
- `bool Editing`, `void Begin()`, `void Finish()`, `void Move(int by)`, `void Change(int by)`, `void Type(char c)`, `void Delete()`
- `string Shown`: what the row reads now

MenuInteractions offline: X begins or finishes editing. While editing, the d-pad goes to Move and Change, and A or B finish without readying or leaving. A keyboard player types through `Keyboard.onTextInput`, and Backspace deletes. CustomizationSelector gains `StartColour(int seat)`.

- [ ] Tests: a NameRow with no saved name shows "NAME" and a blank; Begin, Change(+1) ×2, Finish saves "B"; Type 'r','y' then Delete gives "R"; six Types keep 5; Finish with only spaces clears the name.
- [ ] Implement and wire, run the tests, then film the lobby (tour) and check the row is clear of the stamp and the sliders.

### Task 3: Names on the board and colours

**Files:** Modify `Assets/Scripts/UI/Scoreboard.cs`, `PlayerInstantiate.cs`; Test `ScoreboardTests.cs`

- `Scoreboard.NameIn`: offline, `LocalNames.Get(seat)` first.
- Compact row: a name column `COMPACT_NAME_WIDTH` after the picture, auto-sized. A fallback name shows `LocalNames.Short`.
- Offline join: `customizationSelector.StartColour(seat)`.

- [ ] Tests: the strip still clears the compass with the wider rows (existing tests); `ShortName_ForAFallback` ("Player 2" → "P2" on a compact row, a chosen name unchanged).
- [ ] Implement, run Scoreboard|LocalNames|Lobby tests, film 2 and 4 players.

### Task 4: Docs

GDD (lobby, scoreboard), TDD (LocalNames, NameRow, names.cfg), docs/controls.md (X/Q in local player select), EDITOR-TODO 16zh, memory.
