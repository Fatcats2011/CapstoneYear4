# Results stage: two areas, one ceremony, a dramatic reveal (design)

**Date:** 2026-12-20
**Branch:** `steam-phase1a`
**Status:** approved by Ryan 2026-12-20; plan in `docs/superpowers/plans/2026-12-20-results-stage.md`
**Size:** a project (new stage art, a new results area in the city, a new end-of-match path, a new reveal)

Items marked **(my call)** were decided by Claude, not by Ryan. Everything else is as Ryan said it.

## Why

The results are the last thing players see of a match, and the picture they screenshot. Today the podium is plain purple blocks dropped in front of the golden round's fountain, under flat blue light, and every match loads that courtyard to show it, even a match that never went there. Ryan (2026-12-20): keep it in the game world, keep a podium and the cards, but "the area and presentation could be so much better"; each player should be "dramatically revealed" in their podium spot "like in Mario Party", with extra drama when the match was so close nobody knows who won.

## What is in the game today (checked in the code and the 2026-12-12 screenshots)

- **One results area:** the mansion courtyard in the golden round's level. Every match loads that level at the end. With no golden round it shows the results the moment it opens.
- **Who gets a golden round:** only Standard with the golden package switched on. Every other mode, and Standard with it off, never visits the mansion before the results.
- **The podium:** three purple blocks on a grass patch, fountain statue directly behind the winner. Fourth place stands on the paving to the right.
- **The show:** a wipe, a 5 second camera move, then the title and all the cards arrive together. Ghosts then play their podium acts until the vote ends.
- **The cards:** picture, name, score, where the money came from, and an award. Built in code, along the bottom.
- **Rematch prompt:** a dark box top-left, over the mansion's bright windows.
- **Ties** are possible: tied players share a place.
- **Up to 4 players** stand at the results.

## Goals

1. The results happen where the match ended: the **mansion courtyard** after a golden round, the **city centre** otherwise.
2. Both areas hold the same purpose-built **stage**, lit like a show, so it reads as one ceremony in two places.
3. Players are **revealed one at a time**, last place first, each arriving on its podium spot.
4. A **close finish gets more drama**: a longer stand-off between the top two before the winner is shown.
5. The **podium and the cards stay**. The cards keep what they show today.

**Not in this project:**
- Changes to the awards, the card contents (beyond Hot Potato losing its number), the vote's rules, the podium acts or the highlight reel.
- Hiding scores during the match. The live scoreboard still shows who leads; the reveal's suspense comes from the last moments and from close scores. (Hiding the scoreboard near the end would add suspense, but it is a rules change for another day.)

**Would make it a failure:**
- A card that can't be matched to its ghost at a glance.
- A score, place or winner visible before its reveal.
- Two machines in an online match showing a different order or winner.
- A reveal that feels slow on the fifth rematch.
- The stage, crowd or lights getting in the way of driving during a match.
- Text that breaks in any of the 16 languages or on wide, 16:10 or 4:3 screens.

## The stage (the same in both areas)

- **Podium:** an awards stage: dark polished wood with gold trim and purple carpet on each step's top, modelled as a real model (not blocks). No stone brick: there is already a lot of it in both areas (Ryan, 2026-12-21: "I dont love the stone brick texture cause there is already alot of it on screen"; he picked the awards stage from three looks). Four steps in a row, left to right: second, first, third, fourth. First is tallest; fourth is a low step, so nobody stands on the floor. Each step has its number on a plaque on the front. The first step is wide enough for two ghosts (ties). **(my call)**
- **Banner:** a cloth banner on two posts behind and above the podium carries the title, "EMPLOYEE OF THE MONTH", with the mode's name small beneath it, written in the world in the current language. They replace the title and mode name that sit on the screen today; nothing is left at the top of the screen except during a close finish (below). **(my call)**
- **Light:** when the results start, the surroundings drop darker and the stage is lit warm. One spotlight per step with a visible beam, plus a soft wash on the crowd. The winner's light is the brightest thing in the picture.
- **Crowd:** 10 to 14 ghosts stand in two groups either side of the stage, facing it. They are the same ghost model the players use, without scooters, in mixed colours and hats (Ryan, 2026-12-21: "the same ghosts model as the player uses no scooter"); not the city's pedestrians. They murmur and sway while waiting, lean in during the stand-off, hop and cheer at each arrival, loudest for the winner. The pedestrians that wander the level are hidden during the results. **(my call)**
- **Confetti** falls from above the stage when the winner arrives, and keeps drifting lightly afterwards.
- **Only there for the results:** the stage, banner, crowd and lights are hidden during play and appear behind the wipe.

## The reveal

All timings are starting values to tune by eye.

### Order of events (four players, an ordinary finish)

| Time | What happens |
|---|---|
| 0.0 s | The wipe clears on a wide shot. The stage is dark, the podium empty. The players' ghosts wait in a row in front of it, dim. A drum roll starts under the crowd's murmur. The match music is out. |
| 1.5 s | The camera settles on the reveal shot: podium across the middle, room for the cards underneath. |
| 2.0 s | **Fourth place.** A spotlight roams along the waiting row, stops on one ghost, and it vanishes in a poof and rises up through its step in the step's own light. Its card pops up beneath it. The crowd cheers. |
| 3.5 s | **Third place**, the same way. |
| 5.0 s | **The stand-off.** Two ghosts are left. Two spotlights swing between them, the drum roll tightens. Their cards are up, with the scores hidden. |
| 6.5 s | **The winner.** The lights snap to one ghost. It bursts onto the top step: a cymbal hit, confetti, the crowd jumps, the results music starts, the camera pushes in on the winner for a moment. The runner-up rises onto the second step. Both scores show. |
| 8.0 s | The camera eases back to the group shot, which holds. The awards fill in on the cards, one after another. The rematch prompt appears and the ghosts start their podium acts. |

### A close finish

- **Close means:** first and second are tied, or the gap between them is 10% of the winner's score or less. **(my call; one number to tune)**
- **Only in Standard, Gold Rush and Kings Crown.** Hot Potato has no score to be close on, and Infection's free thieves always finish level, so neither plays the long stand-off (see "Modes without a score" below). **(my call)**
- The stand-off runs about 4 seconds longer:
  - **"TOO CLOSE TO CALL"** flashes large on the screen, top centre, for the stand-off only (new text, all 16 languages). **(my call)**
  - Both finalists' scores count up side by side on their cards, neck and neck, and stall just short of the end.
  - The crowd goes quiet and leans in. The drum roll drops to a single slow beat.
  - The spotlights slow, settle on both, hold for a beat, then the winner's score ticks past and the winner goes up as above.
- No fake-out that names the wrong player. **(my call: it reads as a bug, and it is unkind to the runner-up)**

### Fewer players, and ties

- **Three players:** third place is revealed, then the stand-off.
- **Two players:** straight to the stand-off.
- **One player:** a single spotlight reveal on the top step.
- **Who is in the stand-off (my call):** everyone tied for first, plus, when there is a lone winner, everyone tied for second. It is always the last beat and always has at least two ghosts when two or more played, so the winner is never named by elimination. Each ghost in it has its own spotlight and its card up with the score hidden.
  - **A lone winner and two tied for second:** a three-ghost stand-off. The winner goes up; the two seconds rise together onto the second and third steps, both cards showing second.
  - **Tie for first:** the stand-off ends with every light staying on and all the tied ghosts going up together: two on the top step, any others on the next steps, every card showing first place. With two tied, the second step stays empty.
- **Ties lower down** (not in the stand-off): the tied players are revealed together in one beat, on neighbouring steps, their cards showing the same place.

### Modes without a score

Ryan (2026-12-20): a mode where the score does not decide the winner should have no score.

- **Hot Potato** is that mode: it is won by being the last player left.
  - **Places:** the last player left is first. Everyone else places in the reverse of the order they went out: the last to explode is second, the first to explode is last.
  - **No score anywhere:** the per-second points for staying in are removed. Its cards show no number; where the score would be, the card shows the player's place. **(my call for what fills the gap)**
  - **Its reveal:** the ordinary order, last place first, ending on the last player left. No close finish, since there is nothing to be close on.
  - **Joint first** only if the 10 minute safety limit ends the round with several players still in: they tie, and are revealed as a tie for first.
  - **A player who left mid-match** counts as out at the moment they left.
- **Every other mode keeps its score**, because the score is what wins it: money in Standard and Gold Rush, time holding the crown in Kings Crown, points in Infection ("earn the most points to win"). **(my reading of which modes Ryan means; Infection is the one to correct if wrong)**
- **Infection's ties:** every thief still free at the end has the same points, so they are joint winners, as today. They are revealed together as a tie for first, with the ordinary short stand-off, never the long one.

### Rules that hold throughout

- **No spoilers:** the in-match scoreboard and score displays are hidden from the wipe onwards. A card shows no score until its player is revealed (the finalists' appear with the winner).
- **Not skippable.** Everyone in the match sees the whole reveal; it is short. **(my call)**
- **Length:** about 8 seconds for an ordinary four-player finish, about 12 when close, shorter with fewer players. Today it is 5.
- **Online:** each machine plays the reveal itself from the final scores, as the results do today, and places every ghost itself, its own and the other players'. The order and the winner come from the scores, so they are the same everywhere; only the roaming of the spotlights differs.
- **The rematch prompt** cannot be answered until the reveal has finished.

## The cards

- **Contents unchanged:** picture, name, score, money breakdown, award, vote mark. Kept sparse.
- **Arrival:** each card pops up as its player is revealed, instead of all sliding in together. The award part fills in after the winner is up.
- **Place:** each card sits directly under its own ghost's step, in a strip along the bottom that the camera keeps clear of the podium.
  - **In the stand-off (added 2026-12-21 after the first films; my call):** the finalists glide forward to stand in front of the steps they will share, in the order they waited in, and their cards stand under them there. Which of them gets which step is not shown: at the winner's beat the ghosts rise through their true steps and a card slides across if its step is the other one. Without this the cards' places named the winner as soon as they popped up.
- **Winner's card** keeps its gold frame and slightly larger size.
- **Rematch prompt:** one slim line along the bottom edge, under the cards ("A Rematch", "B Back to lobby", and the wait count online). It leaves the top-left corner. **(my call)**

## The two areas

### Mansion courtyard (a golden round was played)

- The purple blocks and their grass patch are removed; the stage takes their place in front of the fountain.
- The camera is turned so the fountain and its statue sit to one side and the mansion's front frames the winner.
- The mansion's green windows dim when the results start, so they stop competing with the stage.
- The ghosts' purple horn glow is toned down while the results are on (players and the guests in the crowd), so it does not flare over their faces; it goes back to normal when the results end. (Ryan, 2026-12-20: the glow is that bright in a match, "but that could be toned down for this screen".)
- The two dead trees stay at the picture's edges as a frame.

### City centre (no golden round)

- The stage stands in the open paving by the city-centre fountain, placed and angled so the **clocktower rises behind the winner** and the fountain sits to one side.
- The match ends where it was played: the slow-motion finish and the highlight reel as today, then the wipe, then the results in the city. **No loading screen and no trip to the mansion.**
- Everything from the match is cleared behind the wipe: orders and their markers, pick-up and drop-off effects, the driving HUD, wandering pedestrians.
- The street lamps and floating lanterns nearby stay lit as background, dimmed with the rest.

## Sound

- New sounds needed: drum roll (loopable, with a slow single-beat version), cymbal hit, crowd murmur, crowd cheer (small and big), spotlight clunk, score tick.
- All from CC0 sources, each approved by Ryan before it goes in; none made by hand. Balanced against the results music.
- The results music starts on the winner's arrival, not at the wipe.

## Approaches

**Where the city results are held**

| Approach | Trade-off | |
|---|---|---|
| In the city level itself | The real place, no loading screen. Changes how a match ends, locally and online. | **Picked** (Ryan handed the how to Claude; Claude's pick) |
| A copy of the city centre inside the mansion level | Match flow untouched, but a loading screen stays, the level grows, and the copy drifts from the real city | |
| A third small level with only the city centre | As the copy, plus another level to light and ship | |

**How the stage is made:** one stage (podium, banner, lights, crowd spots, camera marks) made once and placed in both levels, so the two can't drift apart. Building each area's stage by hand was rejected for that reason.

**How the reveal is driven:** by a timed sequence in code, with pure rules for the order, the close-finish test and the timings (testable without the game running), replacing the camera's 5 second animation clip. A hand-animated timeline was rejected: the sequence changes with player count, ties and closeness.

## How it is built (for the builder; checked in the code 2026-12-20)

All of this section is Claude's call. Ryan decided what the player sees, not how it is made.

### What exists and where

- `ResultsMenu` sits on `Assets/Prefabs/UI/Results Canvas.prefab`, instanced only in `FinalAreaScene` (not in `Design Scene(Main)`). Its camera ("ResutsCamera", depth 100, an Animator with `ResultsCam.controller`) and `ResultsMovementController` (spots P1 to P4, `EnableThisForResults`, `DisableThisForResults`) are objects of that scene.
- The players at the results are their real scooters: `ResultsMovementController` moves each ball to its spot, `PodiumPerformer` then moves the scooter's model. The "ghost" in the reveal is the ghost on its scooter.
- The players' split-screen views are not switched off for the results. They are hidden because the results camera covers them (`CameraBudget`: depth 10 or more, full screen, no target texture). The city's results camera must meet the same test.
- `Constants.MAX_PLAYERS` is 4, locally and online.
- Everything else the results need is persistent or on the player and reacts to `OnSwapResults` in any scene: music, scoreboard hiding, placements, awards, frozen balls, bots stopping, input swap.

### The shared stage

- One prefab: podium model, banner, step lights and beams, crowd spots, confetti, the waiting-row spots, the four step spots, and named camera marks (wide, reveal, winner, group). Placed in both scenes, inactive until the results.
- The podium, banner and beam are real models (Blender, headless, as the art passes have used). The plaques' numbers are part of the model or a texture; digits need no translation.
- The banner's title is world-space text driven by the same localisation and fonts as the screen title, shrinking to fit.
- Spotlights are realtime lights; the pipeline allows 4 to 8 extra lights per object and no extra-light shadows, so beams are meshes, not shadows. The darkening of the surroundings (and the mansion windows) is the builder's choice of method, as long as it reverses when the results end.
- The crowd uses the players' own ghost model (the ghost from the player's scooter, on its own: no scooter, no game scripts), dressed in mixed colours and hats, with the ghost's own cheer and clap animations where they read without a scooter.
- The stage replaces `Podium`, `Podium Grass` and the P1 to P4 spots in `FinalAreaScene`; the mayor and first lady already under `EnableThisForResults` join the crowd.

### Results in the city (no golden round)

- **Ending the match:** in `OrderManager.PostGameClarity(false)`, when `HouseRules.Playing.GoldenOn` is false, the reel's callback wipes the screen and then sets `GameState.Results` instead of calling `LoadFinalOrderScene()`. The wipe is the one `ResultsMenu.HideGame` plays today for the golden order.
- **Online:** nothing new is sent. The host's state change reaches clients as it does now, and with no scene load in progress the clients apply it at once. Clients play the reel the host shares (`HighlightDirector.OnReelArrived`), and today only the scene load ends it: on this path a client's reel is ended, and the wipe shown, when Results arrives.
- **In the city scene:** a `Results Canvas` instance, a results camera that passes the `CameraBudget` test, and the stage prefab, at the city-centre fountain (about x 36, z 8; the clocktower is about 50 m south on the same line).
- **Online rematch from the city would hang today:** `OnlineSceneFlow.Rematch` reaches `SceneManager.StartGameLoad(true)` without `reload`, and its guard skips the load when the game scene is already the active one, so `HeldSceneReady` never fires. A held reload of the game scene has to work, on host and clients. The local rematch already reloads.
- **To quiet in the city while the results show** (none of these know about results today): wandering civilians (`CivilianManager`), moving platforms (they carry scooters), boost pads, order beacons, first-time hints (`HintRules.ShowsIn`). The water trigger still respawns a ball that touches water and frozen balls can still fall, so the stage stands on solid ground clear of the fountain's and canal's water.
- **No longer happens on this path:** the `Loading` state, the loading screen and its leaderboard (which would also have spoiled the reveal). `PlaytestLog` and `CutsceneManager.EndForState` assume a load here and need a look.
- **The golden path is unchanged** up to Results: the load, the golden round, then the results in `FinalAreaScene`.

### The reveal

- A pure rules class decides, from the final scores and places: the reveal order and groups (ties), whether the finish is close, and each beat's time. A sequencer on the results runs it: lights, camera marks, moving each scooter from the waiting row to its step, card pop, crowd and sound cues.
- `ResultsMenu.UpdateResults` no longer shows everything after `timeBeforeUI`; the sequencer calls for each card. `ResultsAwardsView` gains "show this card now", "show its score now" and "count these two scores up"; its packing keeps each card under its step.
- `PodiumPerformer` starts for each scooter when it has arrived, not before. The card pictures are still taken before anything moves.
- **Remote ghosts online:** a remote scooter's ball and model pose are overwritten each frame with its owner's (`OnlineDriving.Show`, `OnlineScooter`). Left alone, a remote ghost would move on its owner's reveal clock and could give the order away early. During the results each machine stops following the owners' positions and places every scooter from its own sequencer; following resumes when the results end.
- The rules class takes the mode: the close-finish test is off in Hot Potato and Infection.

### Hot Potato without a score

- Today the survivors are paid `SURVIVOR_POINTS_PER_SECOND` each frame and the places come from those points, so the last player left and the last to explode finish level or a point apart. `ResultsScoreRules.ScoreText` shows the points as time stayed in. The in-match scoreboard already shows nothing for this mode.
- The places must come from the order players went out, on every machine. `ModeMatch` knows who is out but not in what order, drops its state as Results begins, and clients are not sent the order.
- Suggested, not required: keep the hidden points as the carrier, since placements, the scoreboard's ranking and the network already run on them. Drop the per-second pay; at each explosion (and each leaving) pay one hidden point to every player still in. First out ends on 0, the last player left on the most, with no ties except under the safety limit, and nothing new is sent. The points are never shown.
- Check everything that reads a Hot Potato score before changing it: the awards and the money tally's "Mode" source (`MatchAwards`, `MoneyTally`), Steam feats (`SteamFeatures`), the highlight reel's moments, `PlaytestLog`, bots' targeting, and the lead call (`GainFeedbackRules.LeadCalled`).
- `ResultsScoreRules.ScoreText` returns the place for Hot Potato (the game already has place endings in all 16 languages: `hud.ordinal.*`).
- The vote (online) or the return prompt (local) opens when the sequencer finishes; `canQuit` stays false until then.
- `RematchCrown`, the awards' late arrival online (`Follow`) and the vote marks on the cards work as today.

### Left to the builder

- Exact stage size, step heights, positions and camera marks in each area, checked on film.
- How the surroundings are darkened, and the look of the beams and confetti.
- The crowd's exact number, placement and movements.
- All timings and the close-finish threshold, within the lengths given above.
- Whether the old `ResultsCam` animation and `ResultsMovementController` are removed or reduced.

## Testing

- **Pure rules:** reveal order for 1 to 4 players; ties at every position, including who is in the stand-off; close or not at the threshold, at zero scores, at a tie, and never in Hot Potato or Infection; total length within the stated limits. Hot Potato: places follow the reverse order out for 2 to 4 players, with a leaver, and under the safety limit; no card shows a number.
- **Play tests:** a golden-off match ends in the city with no scene load and shows the results; a golden-on match still ends in the courtyard; an online rematch from the city results starts a new match on host and client; return to lobby works from both.
- **Existing tests that pin today's behaviour and must change:** `SceneFlowTests.EndOfTheLastWave_LoadsTheGoldenOrderSceneThroughTheSceneFlow`, `MatchRulesPlayTests.NoGoldenOrder_TheLastWaveEndsInTheResults`, `ModesPlayTests` (Infection, Hot Potato), and `ResultsScreenTests` (it reads `playerSpawns` by reflection).
- **On film:** `ResultsScreenCapture` extended to both areas, at 2, 3 and 4 players, ordinary, close and tied, in 16:9, ultrawide and 4:3, and in English, one long language and one heavily accented one (all 16 languages use Latin script). Frames are checked for: every card under its ghost, nothing covering the podium, no score showing early.
- **By a person:** a local four-player match of each kind, and one online match with a rematch from the city results.

## Documents

- **GDD:** the results section (two areas, the stage, the reveal, close finishes, ties, the prompt's new place), the match flow for modes without a golden round, and Hot Potato: no score, places by the order players went out (its per-second points removed from the rules and values).
- **TDD:** the end-of-match path without a scene load, the stage prefab, the reveal's rules and sequencer, the online rematch reload.
- Both get a Revision History line and a minor version bump, in the same piece of work.
