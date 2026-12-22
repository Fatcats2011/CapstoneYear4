# Editor to-do (master list)

Things only you can do in the Unity editor (and on two PCs), top to bottom. Updated 2026-12-01 (finished steps removed).

## 1. Title screen ghost sprites (2 minutes, main editor)

- **Selector Ghost Sprites** (MainMenu) still holds 4, so from Local down each entry shows the next one's ghost. Add one at the top (element 0) so it holds 5, one per entry in the same order: Multiplayer, Local, Options, Credits, Quit. With no Multiplayer ghost art yet, `Play.png` for both Multiplayer and Local is fine.

## 1e. Button prompts follow the device (2 minutes, main editor)

- **Art is made:** `Assets/Sprites/UI/Buttons` (PlayStation ✕ ○ □ △ L1 R1, keyboard Space Backspace Q Tab F R), drawn by `tools/button-art.py`.
- **Dispatch:** Build Board In Menu Scene → Replace gives its prompts the switching art.
- **Everywhere else:** open each scene with button prompts (the menu scene, the game scenes), run **Tools → Dead on Arrival → Add Button Glyphs To Open Scenes**, and save. Every Image showing an Xbox A, B, X, Y, LB or RB gets its PlayStation and keyboard art.
- **Check:** press a key: the prompts show keys. Press a DualShock / DualSense button: PlayStation buttons. An Xbox pad: Xbox buttons.
- **With Steam Input on** (Steam's per-game controller setting), Steam hands the game a virtual Xbox pad for every controller, so a PlayStation pad shows Xbox buttons. Turn Steam Input off for the game to see PlayStation buttons.

## 1c. Dispatch lobby: leftovers

- **Materials:** if the room still looks untextured, set the model's materials to the menu's toon shader, or extract them (Materials → Extract Materials). The cork, wood, wall and floor textures (`Assets/Textures/Dispatch`) are already linked.
- **Optional:** a short celebration animation on the ghost when a player clocks in.

## 4. Measure the frame rate, then the editor changes (30–60 minutes)

- **A first number:** play a 4-player match (F1 three times in player select), press F6, drive for a minute, and note the FPS and 1% low at High, then at Medium (F4). In a build, the same numbers are in `Player.log` as `Perf:` lines every 30 s.
- **Then the editor list in `docs/performance.md`, one change at a time,** measuring after each:
  - Player N - Main Renderer: Deferred → Forward, Depth Priming off; URP Asset MSAA 4×. Check the outlines, phase effect and decals.
  - SSAO: Downsample, Low samples; remove it from the Phase renderers.
  - URP Asset shadows: 150 m, 2 cascades, 2048, extra-light shadows off.
  - HDR off if the bloom still looks right; keep one of Bloom and BenDayBloom.
  - Player Settings: Graphics Jobs on. (IL2CPP is done: the build menu uses it for Windows. Leave Player Settings on Mono.)
  - Prefabs: animator culling; the compass on its own Canvas; static scenery. No occlusion rebake: measured, it is slower.
- **For 120 FPS** you need a 120 Hz+ monitor, or `vsync=0` in `settings.cfg`.

## 13. Optional: tidy the game scene (2 minutes, main editor only)

- Not in Play Mode: open `Design Scene(Main)`, delete **Spawning Manager → Normal Positions** (the four city `Spawn 1-4` objects), and save the scene.
- Nothing refers to them any more: players start in their tutorial lanes.

## 15. The Steamworks dashboard

The App ID (5553880) and the 9 achievements with their icons are in. Left:
- Community → Rich Presence: upload `docs/steam/rich-presence-english.vdf`.
- Store page and tags: `docs/steam/store-page-draft.md`. Steam Deck: `docs/steam/steam-deck.md`.

## 15b. Steamworks "Your Game Build" checklist (checked 2026-11-17)

Done on the dashboard: Developer Comp and Beta Testing packages now hold the Mac and Linux depots (match the store package); "no redistributables needed" ticked (the build imports no VC++ runtime); Auto-Cloud syncs `settings.cfg` and `bindings.cfg`, and the Linux path is fixed to `unity3d/`.

Published 2026-11-17 (with the 16 Nov OS list and icons): every DEPOTS item is ticked. Left:

- **Files Saved to Steam Cloud (5 minutes):** launch the game from Steam, change one option, quit. The cloud icon on the game's library page should say it's synced.
- **Pricing (needs your decision):** store package 1915201 → Propose Pricing. Valve reviews it; "Published Pricing" ticks once approved.
- **Gameplay trailer on the store:** cut it from `../TrailerFootage` (`tools/trailer`), upload under Edit Store Page → Trailers.
- **Submit the build for review (3–5 business days):** the three ticks ("tested on a different PC", "review team can access all content", "all store-page features are in") are honest only after the last playtests (16s, 16c) and a fresh build on `default`.

## 16. Highlight reel: re-check (10 minutes)

Play a local round to time up with a few deliveries, steals and falls in the water, then watch the reel:
- a delivery clip shows the drop-off beacon (beam and customer) on the spot, in shot; other clips don't;
- every steal slows down just before the grab;
- at most one fell-in-the-water clip per reel.

## 16t. Bot driving and presence: playtest (15 minutes)

Solo with 3 bots, Standard, main map:
- **Driving:** bots follow smooth lines, drift through sharp corners and slip past each other instead of piling in.
- **Racing you:** head for a package. Sometimes one or two bots race you for it; often none. Never three.
- **Chased:** carry something. One bot comes after you, not all of them (unless they're far behind).
- **Catch-up:** pull well ahead. The bots drive a little sharper; fall behind and they ease off.
- **Water:** note how often bots fall in (the bench still sees about one fall per bot every two minutes, mostly on the river road). A bot that respawns facing the wrong way backs round instead of looping into the river.
- **Fair?** Note anything that feels unfair or too easy, and whether you still win most matches by a modest margin.
- **Two of you:** split-screen with 2 bots, both of you carrying something. Each of you gets one bot after you, not both on one. Pull one of you well ahead: the bots drive sharper, reading the better score of the two.

## 16u. Playtest fixes, 2026-12-01 (15 minutes)

- **First, in the editor:** Tools → Dead on Arrival → Localization → Reimport Strings (until then the banner still reads ALL ORDERS DISPATCHED in Play Mode). Optional: Dispatch → Build Board In Menu Scene → Replace.
- **Match Rules:** open it (Start / M) with a pad and with the keyboard. A paper sheet under a green ribbon; the picked row has a gold stroke and arrows; a hint line under the list; CHANGE / SELECT / DONE under the sheet. Check the small mode description at the bottom reads well on your screen.
- **Lobby:** all ready → the banner reads ALL DRIVERS READY. The bottom prompts sit side by side, never on top of each other, with the same gap between each and the same room either side, with an Xbox pad, a PlayStation pad and the keyboard. On an Xbox pad FIND PLAYERS shows a green LB pill (not the old curved bumper), and the empty podiums' big F shows LB too.
- **Boost prompt:** the ✕ / A / Space on a full ring lies on the ring's edge nearest your camera, behind the scooter. Swing the camera round (right stick): it slides round the ring and keeps facing you.
- **Kings Crown:** the worn crown is about 1.5× bigger and sits on the head, not in it.
- **Golden round, first jump:** fall short on purpose. You rise just before the ramp facing up it; driving straight takes the jump. Watch that bots get over too.
- **Gold Rush:** the Mother Lode spills lumps of gold, not little packages.
- **Packages in animations:** steal one (Cackle), carry the golden order (TreasureHold): the package stays its full size, held up or to the side, never through the face. Say if the overhead holds look too high.
- **Driving animations:** a lean in hard turns or drifts, a look back at someone following, a glance at someone alongside, a peek at the package on long carries, no hands or a wiggle on long fast straights, a squash on landing, a flinch when someone shaves past. Check they feel occasional, not spammy, in 4-way split too.

## 16v. Controller rumble, 2026-12-03 (20 minutes, real pads)

Nothing here has been felt yet. Use an Xbox pad, a PlayStation pad and a Switch Pro pad if you have one, with Steam Input on and off.

- **Options → Accessibility → Rumble:** OFF / LOW / NORMAL / STRONG. Each change gives a short pulse on your pad; OFF stops everything.
- **Driving:** scrape a wall slowly, then hit one hard. Bump a friend, then get bumped (the one hit should feel more). Both boost into each other (a hard clash). A small hop ticks; a big jump lands with a thump.
- **Drift:** a low hum that steps up with each spark colour. Say if the steps are too faint to notice. The release gives a pulse.
- **Boost:** a short punch (about a third of a second), not a long buzz.
- **River:** a heavy splash that fades, then a light tick when you're back.
- **Orders:** a tick on pickup, a double beat on delivery; the golden order is bigger. Steal: a spike for the thief, a long jolt for the one robbed.
- **Clock:** ticks on 3-2-1 that line up with the countdown, a firm GO, a soft heartbeat each second in the last 10 s.
- **Modes:** crown gained or lost, infected, catching someone, last one free, the potato landing on you, its fuse in the last 5 s, Mother Lode grabbed or delivered, nuggets (a few ticks, not a buzz).
- **Silence:** nothing keeps buzzing after pause, the results, the lobby or alt-tab. Keyboard players and CPU drivers never make a pad shake. Online, only your own moments shake your pad, and a bump from the other PC feels right (not doubled).

## 16w. Playtest fixes, 2026-12-11 (40 minutes, two PCs for the online part)

Nothing here has been played yet.

- **Matchmaking, two cities (most important):** both PCs on the same Steam build (restart Steam on both first). One presses F, the other presses F a few seconds later. If no match is found, close the game and send both `Player.log` files (`%USERPROFILE%\AppData\LocalLow\The Boo Crew\Dead on Arrival`). Their `Matchmaking:` lines say how many lobbies each saw and why each was skipped. "0 found" on a PC means Steam isn't listing the other lobby; "CouldNotEnter" means entering it failed; "JoinFailed" with "session ended" means Steam's relay didn't connect. If one PC is on an older build, the other should say "Found matches on another version".
- **Matchmaking with 3–4 PCs (if you can):** everyone presses F within a few seconds; all should end in one lobby. Two pairs of friends who each press F should merge ("Moving your party…", host last). In an open lobby, if the other player leaves during the 3 s ready countdown, the match must not start alone; a new arrival gets a fresh 60 s countdown.
- **Hold to find:** in the online lobby, tap F / LB: a ring starts round the button and drains, no search. Hold it: the ring fills white to gold over half a second, the button swells and shakes, then pops and the search starts. Check it on the bottom prompt and on the big F over an empty podium, with a pad and a keyboard. Same for A / Space on CLOCK IN and VOTE START (a tap does nothing; UNVOTE is still a tap). Press B, X, Y and Start: each prompt jumps. The prompts read HOLD [LB] FIND PLAYERS and HOLD [A] CLOCK IN / VOTE START (no HOLD on STOP LOOKING or UNVOTE); the podium buttons read HOLD FIND PLAYERS. During a lone host's search A does nothing and CLOCK IN doesn't jump. In a cutscene and the highlight reel, holding A fills the same ring round the skip prompt's A. F2 now holds A on test pads, so it readies online too.
- **Audit fixes (2026-12-12):** press boost while it charges, keep holding, let go once ready: no late boost. Bots boost less often (only when ready) and their falls give you no FELL IN WATER. Get robbed: same push as before. Finish the tutorial empty-handed: the ring recharges at normal speed. Kings Crown: nobody holds the crown before GO. Hot Potato alone with Bots off: it ends when you blow up. Online, a guest leaves while carrying an order: it respawns and can be picked up. Offline pause: hold d-pad down, it repeats. Results online as a guest: B reads LEAVE. Keyboard on the old player select or the resolution row: hints name Tab / Backspace / Space. Set French, open an online lobby: FIND PLAYERS, VOTE START and the status line are in French. Click menus with the mouse: they make the same sounds as the pad. Toggle Fullscreen then quit from Options: it's kept. The scoreboard no longer shows over the opening cutscene.
- **Polish pass (2026-12-12):** the scoreboard is now purple with gold money in the comic font: check it reads over every map spot, in 1–4 players. With 4 players it appears just after GO!. Options, Credits and player select fade in; Options' LB ... RB tabs sit right of the logo. Results: the vote countdown and prompts sit on a dark card.
- **Podium and GENERAL (2026-12-12):** results with 2, 3 and 4 players: the two black trees stand at the screen's sides, not across the podium, and each card sits under its own ghost (with 4, last place's card is right beside 3rd's). Options → GENERAL: FULLSCREEN looks like the rows on the other pages (one OFF / ON value, no diamonds); change it with the pad, the keyboard and a mouse click, quit and reopen: kept.
- **Joining from your own lobby:** sit alone in your Dispatch lobby and accept a friend's invite (or Join Game from the Steam friends list). You should move into theirs. With someone already in your lobby, you should get "Players are in your lobby. Leave it before joining another."
- **Starts online:** nobody spawns on top of anyone at the start of a match.
- **Results:** host picks Rematch while the client presses B (lobby). The client goes back to the title screen and the host's rematch carries on. Back in the lobby, the menu music plays, not the results music.
- **Lobby:** A to ready gives a short double tap on your pad. Your scooter stands level on its podium after a match. On the CUSTOMIZE card the ghost is in the middle.
- **Local bots:** Match Rules → BOTS ON with 1–3 players fills the empty seats with CPU drivers (named, own colours). BOTS OFF has none. Rematch keeps them; back to player select removes them. Split-screen only shows the people.
- **Hot Potato:** any bump passes the cursed package, boosting or not; no instant tag-backs. The holder has a pink pillar and a package icon on the compass.
- **Infection:** the infected turn white with a blue-white rim; easy to tell from the cursed package holder.
- **Gold Rush:** the Mother Lode appears and is delivered at different places each time, far apart.
- **Steal:** the steal reach is bigger (about a third more). Say if it now feels too easy.
- **Kicks:** a very faint tick when you knock over a bin or sign.
- **Boost prompt:** it stays up in the air. Not boosting for 20 seconds makes the button gently pulse; boosting stops it.
- **Package:** the held package, its arrow and the x2 badge bob together, smoothly.
- **Steam icons:** above the colour badge, not covered by it. None over ghosts on the victory podium.
- **Spectating:** the prompt shows your real button for NEXT PLAYER.
- **Highlights:** every ghost shows in the reel.
- **Match Rules:** the new D-pad and arrow-key icons read clearly; mode descriptions are short with no numbers.
- **Animations:** emotes ease back to rest instead of snapping; the ghost's lean and speed look smooth in game and in the lobby.

## 16x. Playtest fixes, 2026-12-12 night (40 minutes; a Linux friend for the last two)

Nothing here has been played yet.

- **Options:** GENERAL has Language, Units, Split-screen (moved from DISPLAY, which now has six rows), Button prompts, Player names and Pause on focus loss. Button prompts: XBOX / PLAYSTATION change every pad prompt on screen at once (pause, results, lobby, page header), KEYBOARD shows keys even with a pad in hand, AUTO goes back. Player names OFF: no Steam picture over remote ghosts online and no name tags in the highlight reel (scoreboard, results cards and colourblind badges stay). Pause on focus loss ON: alt-tab in an offline match opens the pause menu; not in menus, the countdown, the reel, results or online. DISPLAY starts with Fullscreen and Resolution: left / right only changes the shown value; A applies it and a "Keep these settings? 10" box appears. Let it run out: it goes back. Choose KEEP: kept after a restart. Mash A right after applying: nothing breaks. AUDIO has Music, Effects and In the background, no Master; an old save that had Master low is now full volume.
- **Lobby:** Main menu ↔ online lobby is one calm fade, no flash. The HOLD FIND PLAYERS text on empty podiums is smaller. The READY stamp has no inner ring. Vote to start, then press B / Circle: your vote comes off, you stay. Ready up: the LEAVE prompt reads UNREADY.
- **Spin:** in both lobbies and the Customize pop-up, the right stick or Q / E spins your scooter. Online, A / D and the left stick spin it too while the colour/hat pickers are closed (offline they still move the pickers; say if you want that changed). Check the spin direction.
- **Loading:** going into a match you never see the local lobby before the loading screen; the wipe is faster.
- **Ultrawide:** local lobby at 21:9 / 32:9: the four quarters reach the screen edges.
- **Seats:** go online as player 2, leave, then Local Play: the first pad to join is P1.
- **Boost:** when someone else boosts you see sparks fly off their scooter; your own boost doesn't show them to you. Say if they're too big or small.
- **Steal:** the reach is an oval: easy from the side, shorter from in front and behind. Nobody should rob you unseen.
- **Spawns online:** nobody on top of anyone. If they still stack, send both `Player.log` files: the `Spawn: seat N at start K` lines show where each seat went.
- **Big deliveries:** when another player delivers a package stolen twice or more, you hear a deeper echoing cash-in plus a chime. Check it isn't louder than normal deliveries.
- **Modifiers:** set some, play, go back to the lobby: they're still set. Gravity is LOW / NORMAL / HIGH, and Bounce LOW / NORMAL / HIGH: hit walls on each.
- **Off the map:** 200% speed + low gravity, fly off the map: you respawn. Say if the edge is too far or close.
- **Kings Crown:** fall off with the crown: it drops on the road nearby, and you can't grab it again for 10 s. Let the clock run out with the crown on someone who isn't leading: a red OVERTIME shows under 0:00 until they lose it, take the lead, or 30 s pass. Check where OVERTIME sits.
- **Results:** Kings Crown cards show crown time, Infection shows points, Hot Potato shows time; the mode name is under the title; no money breakdown outside Standard and Gold Rush. In the highlight reel packages look like real packages, not pink cubes.
- **Linux, joined player:** no white blob flashing over the screen.
- **Linux, cutscenes:** the opening and golden cutscenes show, not black.
- **Lobby entrance:** from the title screen pick Local Play, then Multiplayer (and back out and in again): your ghost plays its Materialise entrance once the screen has faded in or the Dispatch room is in view, and Dispatch's tickets light up then. Two local pads: they enter one after another. A friend joining later still gets theirs once; coming back to the Dispatch lobby after a match plays none.
- **Controls screen:** Options → CONTROLS → CHANGE CONTROLS, and Pause → CONTROLS. It should look like the Options pages: big white names on the left, the key or button on the right, a white arrow beside the picked row, the page header and B RETURN still showing over Options (a dimmed screen with its own title and B RETURN from the pause menu), and a short fade-in. A, B, X, Y, LB, RB show their button art (PlayStation art on a PlayStation pad); other buttons and keys show their names. Check all 12 keyboard rows fit and the arrow lines up with each row (if not: `CURSOR_OFFSET` / row spacing in `ControlsPanel`). Rebind, swap, reset and B still work.

## 16y. Boosting through players (5 minutes)

- **Through, not into:** boost at a rival. You go straight through at full speed, and they still lose their package and get thrown aside.
- **Both boosting:** boost head-on at someone who is boosting too. The clash ring (16za) and a shake, nobody steals, nobody stops.
- **Ends inside someone:** let the boost run out while you overlap them. Neither of you should be flung away.
- **No boost:** plain driving into someone still bumps.
- **Online:** the same three checks on two PCs.

## 16z. Spirit tears on walls (5 minutes, two players)

- **Going in:** watch someone boost into a house. The wall tears open in their colour, with sparks.
- **Coming out:** same on the far side, a little bigger. No warning before it.
- **Your own screen:** boost through a house yourself. You see no tear.
- **Small things:** boost through carts, stalls and fences. Nothing tears.
- **Joined houses:** one tear in, one tear out, none between.
- **Windows and lamps:** none poke through the tear.
- **Size and length:** say if it's too big, small, short or long.
- **Online:** the same on two PCs.

## 16za. Clash ring (5 minutes, two players)

- **The ring:** boost head-on at someone who is boosting too. A ring races out along the road, half in each colour, with a white flash.
- **Once:** one ring per clash, on both your screens.
- **Can you read it now:** as one of the two (in the purple boost view), and as a third player driving past. The first version couldn't be seen.
- **The ground:** try it on a slope, next to a house and at a dock's edge. It bends with the ground and stops at the wall and the edge.
- **Reduce motion on:** no white flash, the ring stays.
- **Size, length, brightness:** say what to change.
- **Online:** the same on two PCs.

## 16zb. Spirit wisps (5 minutes, two players)

- **Read it:** watch someone boost. Three lights in their colour spiral round the scooter, with the tail and the wheelie as before.
- **From anywhere:** coming at you, overtaking you, and far down a street.
- **The ghost stays clear:** you can still see its face, hat and package.
- **Corners:** the ribbons bend round them.
- **Your own boost:** you see no wisps on yourself.
- **Both boosting:** you still see the other one's wisps in the purple view.
- **Hot Potato:** you can tell the potato's pink flame from a boost.
- **Highlight reel:** ghosts have the wisps while boosting there too.
- **Size, speed and brightness:** say what to change.
- **Online:** the same on two PCs.

## 16zc. Local Play fixes from 16 December (10 minutes, one PC)

- **Tutorial on (local, 2+ players):** everyone starts in their own tutorial lane and stays there. Drive it through: the first wave starts once all of you are out.
- **CPU drivers:** while you do the tutorial they drive round the city. At the first wave they go for orders.
- **Tutorial off (MATCH RULES, new row):** no tutorial walls, arrows or cutouts anywhere, in the opening cutscene too. The match goes straight to the first wave.
- **Local player select:** turn your scooter (right stick, or Q / E). It turns on the spot and the light stays put. MATCH RULES now sits at the top under TONIGHT'S SHIFT, off the hat pickers.
- **Hold prompts:** hold A (Space) to skip the cutscene and on Dispatch. The ring stays on the button and covers no words.
- **Keyboard in 4-player split-screen:** the SPACE key under your scooter and the other keys read easily. If the size is off, tell me.
- **Highlight reel:** no purple boxes round the buildings.
- **Mac and Linux (needs a new build from main, uploaded to Steam: the 11 December upload has none of the Linux fixes):**
  - The opening and other cutscenes show, not black. Join someone else's game: no bright blob or broken lighting.
  - Options → DISPLAY: FULLSCREEN STYLE is dimmed. Switch to windowed with A: the window fits with its title bar showing. Go to a match and back: the window keeps its size.
  - Send the log. Mac: `~/Library/Logs/The Boo Crew/Dead on Arrival/Player.log`. Linux: `~/.config/unity3d/The Boo Crew/Dead on Arrival/Player.log`.

## 16zl. New fountain (5 minutes, one PC)

- **City square:** drive round the fountain. The big ghost holds the baby out and up, the four spouts run, and the pool ripples.
- **Up close:** the dark stone fits the town and the courtyard, the gold and the coins look right, and no stain stands out as a repeat.
- **Light:** a warm glow round the statue, and no bright slivers or patches on the stone. Both levels were baked again, so look round the rest of the city and the final area for anything lit differently.
- **Driving into it and boosting through it:** both feel the same as before (its collider hasn't changed).
- **While boosting:** the fountain looks right in the purple view.
- **Golden round:** the same fountain stands in the mansion courtyard.
- **Results in the city:** it looks right beside the stage.
- **Frame rate:** with 4 players near the square, compare F6 with your usual number.
- **To go back to the old one:** put `Foutain (Original)` (in `Assets/Prefabs`, nothing changed) in its place, then bake both levels.

## 16zk. Results on a stage (20 minutes in the editor, then 30 minutes of play, 1 to 4 players on one PC, then two PCs online)

- **Setup first (in the editor):** run `DoA/Setup/Results Stage` once, then save both scenes, `Design Scene(Main)` and `FinalAreaScene`. Until then a match without the golden order still loads the courtyard, and the city has no stage.
- **Local, 4 players, one match of each kind:** golden order off (results on a stage in the city, no loading screen), golden order on (the stage in the courtyard). Last place is shown first, the winner last. No score, place or winner shows before its turn.
- **Online:** one match on two PCs with the golden order off. Both show the same order and winner at the same time. Vote a rematch from the city results: it starts on both.
- **Hot Potato:** the cards show places (1ST, 2ND...), never money. Get knocked out before the end: your WATCHING label shows while you watch, and is gone before the wipe to the results.
- **Online, quit as the match ends:** on three PCs, have one player quit just as the results' wipe starts. The other two still show the real winner on the top step with their own score.
- **Main Menu under the wipe:** pause as the wipe to the results starts and pick Main Menu. You reach the menu; the results never show.
- **Close finish and tie:** if you can, finish with second place within a tenth of first (e.g. $500 and $455), then on the same money. TOO CLOSE TO CALL shows, the finalists' scores count up together as one number, and on a tie every tied winner's card goes gold.
- **Listen:** the drum roll and the crowd's murmur loop with no click or gap. The cheer as each player lands is not too loud. The drum roll hands over smoothly to the slow drum. Check every sound against the music.
- **Look:**
  - The winner's crown, held out to the side for about 2 seconds after the reveal: does it read as held, or floating?
  - Between the highlight reel and the wipe, the game shows for about half a second. Fine, or a glitch?
  - Pause during the reel or the wipe: the results wait until you unpause.
  - In the courtyard, the mayor and the first lady stand about 1.7 times a player's size. Right size?
  - The horns' glow is toned down on this screen only. Still looks right?
  - Under the wipe and on the stage, the live scoreboard and the button hints are gone.
  - In the stand-off, the finalists step forward out of the row to stand in front of the steps, and each card stands under its own ghost. Their cards look alike (plain frame, no gold) and, when it's close, every finalist's score counts up as one number, also in a three- or four-way tie. At the winner, any card whose player ends on another step slides across to it, and only then the frames take their colours. Does anything tell you the winner before that moment?
- **Czech and Hungarian:** the accents the fonts lack are drawn over the letters (Ě, Č, Ű). They used to float about half a letter too high on every screen and showed grey on the banner; they now sit on the letter's top and glow as the banner's letters do. Check them on screen (results banner, cards, the BACK TO LOBBY strip), and that `results.tooclose` reads right in each language (ask a native speaker if you can).
- **Was 16zi:** "With it off, a page titled RESULTS shows the leaderboard alone" in 16zi is now only seen when a scene has no stage. With the stage set up, a no-golden match shows its results on the city stage instead.

## 16zj. Frame rate fixes (10 minutes, 3 or 4 players on one PC)

- **Props:** drive into gravestones, barrels, benches and cans. They should fly without slowing you down, with no bounce off them, and come back later.
- **Icons:** the arrows over rivals, the packages over orders and their prices show in every view, through walls, and still while phasing.
- **Sounds:** the first pickup, delivery, steal and the golden round's music start without a freeze.
- **3 players:** the purple backdrop still shows beside the bottom view. Pause and unpause: no black or leftover picture.
- **Frame rate:** press F6, or read the `Perf:` lines in `Player.log`. VSync stops it at the monitor's refresh rate.

## 16zi. New loading screens (30 minutes, 1 to 4 players on one PC, then two PCs online)

- **Background:** every loading screen has a glowing striped purple backdrop with a wavy green slime edge. Is the colour right on your screen, and does any word touch the slime?
- **Rematch, Restart, back to menu:** the screen lifts 2 seconds after loading (it was 8). Too quick to read, or about right?
- **Local, 1 to 4 players, pads and the keyboard:** start a match. The page names the mode, says how to win, has three rule tiles, the controls picture, a card per player and a tip along the bottom.
- **Every mode:** Standard, Gold Rush, Kings Crown, Infection, Hot Potato. Each says its own rules and tips. Do the rules match what you play?
- **Match rules:** turn some on (short, hard CPU drivers, speed, gravity, bounce, waves, no steals). A badge shows for each, and only for what differs. With steals off, no tile or tip talks about stealing.
- **Ready press:** the ready button shows after about 2 seconds, never at once. Press it on each pad and on Space. It turns into a tick, and the match starts when everyone has pressed.
- **Controls picture:** with a pad and the keyboard together it changes every 8 seconds. All on pads shows only the pad. The keyboard shows a grid of your own keys next to each word. Can you read it in 2 seconds?
- **PlayStation pad:** plug one in. The PlayStation picture shows, and the words point at the right buttons. This picture has never been seen with a real pad.
- **Mixed devices:** a local game with an Xbox-style pad, a PlayStation pad and a keyboard cycles through all three pictures.
- **Rebind:** move Boost and Drift to other keys, then to other buttons. The picture follows. With two players on the same kind of pad it shows the default buttons.
- **Rebind on a pad:** put Boost on Y and Drift on X. One word shows a button symbol instead of a line. Check it still reads.
- **Golden order on, then off:** with it on, the page before the golden round shows a leaderboard (ghost, name, seat, money). It has no top value, no "who can win" and no gap. With it off, a page titled RESULTS shows the leaderboard alone and nobody has to press anything.
- **Online, host and client:** the screen stays at least 8 seconds, with a bar that drains. Each machine shows only its own device. The client shows the host's mode and rules, not the last match's. Is 8 seconds right, or too long?
- **Rematch:** no bar and no minimum wait. Then leave to the menu while a load is waiting: the match must not show afterwards.
- **Another language and large text:** German and Hungarian, then Options → ACCESSIBILITY → TEXT SIZE at the biggest. Nothing cut off or on top of anything. Is the keyboard grid still readable in another language at large text?
- **Back to the menu:** the plain screen shows the logo and nothing else.

⚠️ To watch:
- **Tips:** a few were written from the code, not tested in play ("the crown makes your boost recharge slower", "the ring glows when boost is ready", "boost recharges slower while you carry a package"). Tell me if one is wrong.
- **CPU cards:** a local pre-match page has no card for CPU drivers. They are only seated at the opening cutscene. Online and golden pages do show them.
- **Leaving after the others pressed ready:** the load keeps waiting. This was already so before the new screens.
- **Infection and Hot Potato:** Hot Potato rows show no number (score does not decide it); Infection shows points. Check both read right.
- **Keyboard grid:** it leaves out the arrow keys and reads a little left-heavy with short English words. Good enough?
- **Accent marks:** on letters like Ő and Ű the drawn marks float a little high. This is the whole game, not just these screens.
- **PLAYER n:** stays English in every language.
- **Translations:** not reviewed. A native check is wise for Hungarian, Romanian and Turkish.
- **The old loading pictures:** still in the project until you have played these.

## 16zh. Fixes from 19 December (20 minutes, 2 to 4 players on one PC)

- **4 players:** the clock sits top right for players 2 and 4, and the scoreboard covers nothing. In the golden round the order's value sits there too.
- **Names:** in player select press X (Q), spell a name, finish with A. It shows on the scoreboard (2 and 4 players too) and the results, and is still there after a restart of the game. Each player starts a different colour.
- **Scores in local split-screen:** each stays by its player's view all match (2, 3 and 4 players). Only the leader's grows, and nobody leads at $0.
- **2 players:** always one above the other. Boost a few times: no odd box. Options → GENERAL has no split-screen line.
- **Screen shapes:** play on a 16:10 or ultrawide screen (or a window that shape). Menus, lobby and HUD reach the edges and nothing is cut off.
- **Keyboard:** the loading screen says Space, not A. The tutorial says SPACE.
- **Tutorial:** no scoreboard until the round starts.
- **Pause:** the scoreboard goes while paused and comes back.
- **Lobby:** change six or more match rules. The stamps wrap onto rows and MATCH RULES stays under the card.
- **Results:** one prompt, BACK TO LOBBY. It lands in player select with looks and rules kept. Is losing the rematch crown in local play fine?
- **Carrying:** the slim white arrow (back since 12-22) reads at a diagonal, and the blue pin shows which drop-off is yours. With two packages, each pin shows its own package. Too big, too small?
- **Golden order:** it grows $5 every 1.25 s, twice as fast as before. Right, or still too slow?
- **CPU drivers:** MATCH RULES → CPU DRIVERS. Play a Standard match on NORMAL, then HARD, then one game mode on each. Can a new player beat Normal?
- **Languages:** German, Polish and Turkish. No letters in a different font, nothing on top of anything, mode names and PLAYER 1 in English.
- **Mac:** the build runs on Metal (Unity has no Vulkan on Mac).

## 16zg. Fixes from 18 December (5 minutes, one PC, CPU drivers on)

- **Hot Potato, go out while CPU drivers are still in:** the view follows the bot you watch and turns only as it steers. No spinning.
- **Infection, get caught (or catch someone):** the infected ghost is plain white, with no dots, and easy to pick out.
- **Lobby entrances:** go from the title screen to Local Play's player select with 3 or 4 players, then to Dispatch. Each ghost is hidden until its turn and never shows in its spot first. A new player joining in the lobby pops in the same way.

## 16ze. Pickup rings and happy poof (5 minutes, two players)

- **Pick up:** the beam shoots up, a ring bursts along the ground, the package tumbles onto your seat, and three rings rise round you as you drive off.
- **Drop off:** the package flies to the customer, hearts float up, and the customer goes in a puff of smoke.
- **At speed:** you can tell both happened without looking back.
- **Colour:** the light matches the package.
- **Mother Lode and golden order:** bigger.
- **While boosting:** you see the other player's in the purple view.
- **Smoke in the road:** it never hides your own ghost when you drive through it.
- **Steal a package:** neither effect plays.
- **Reduce motion on:** no ground ring, no sparks, no tumbling.
- **Online:** the same on two PCs.

## 16zf. Mode effects (10 minutes, two players, one match of each mode)

- **Hot Potato, the package goes off:** a pink and purple blast with smoke and a ring along the road. The player's own hat flies up. No ghost rises out of the smoke.
- **Infection, someone is caught:** their colour spirals out of them in wisps, then they turn white, with one pale ring on the road.
- **Kings Crown, the crown is taken:** a beam of light comes down on the new holder and the crown floats down onto their head, with gold rays behind it.
- **Kings Crown, your own beam:** it's faint enough that you can still see the road.
- **Gold Rush, a Mother Lode appears:** the pillar and the package slam down, the road cracks with gold light and nuggets bounce out.
- **From far away:** you can tell each one happened.
- **While boosting:** you see them in the purple view.
- **Highlight reel:** a blast, a catch and a crown taken each replay with their effect.
- **Reduce motion on:** no flash, no flying hat, no nuggets, and the rays don't turn.
- **Online:** the same on two PCs.

## 16zd. Smarter CPU drivers (15 minutes, one PC)

- **Solo against 3 bots, Standard:** they keep their speed through corners, over hills and after a pickup. Nobody stops for no reason.
- **Carry something valuable:** a bot comes at you from ahead or the side and hits at full speed. A swerve at the last moment still shakes it.
- **Steal from a bot:** it heads straight home with stolen packages and sometimes swerves or boosts back. Most of your steals should still work.
- **Two rounds in a row:** the thief, hunter and courier aren't the same bots each match.
- **Golden round:** bots take both jumps, the order changes hands, and you can still win it alone against three.
- **King's Crown, Infection, Hot Potato:** bots run away well. Check you can still catch them.
- **Too hard or too easy?** Tell me which mode, and whether it's their speed, their steals or how they run away. Each is a separate setting.

## 16s. Matchmaking queue: rebuild the Dispatch board (2 minutes, main editor)

- **Setup:** run **Tools → Dead on Arrival → Dispatch → Build Board In Menu Scene → Replace**. Save the scene.
  - It puts FIND PLAYERS (F / LB) in the bottom prompt row and removes the old RB "OPEN TO ANYONE" label.
  - Until you do, the game builds both itself when the board shows, so nothing is missing.
- **Check, on Dispatch as host:** the row reads CLOCK IN · CUSTOMIZE · INVITE · LEAVE · FIND PLAYERS · MATCH RULES, all the same size. On each empty podium, where a ghost would stand, sits a large F (LB on a pad) with FIND PLAYERS under it. If it sits too high or low, tell me: it's one number (`SEAT_FIND_RISE`).
- **Playtest** (two PCs on Steam, plus a third PC for the 4-seat and late-arrival steps; same build):
  - **Look:** A presses F (LB). A is alone, so it searches first: the line reads `LOOKING FOR A MATCH…` for up to about 10 s. With nothing found, A's lobby opens: the line reads `LOOKING FOR PLAYERS · 1/4`, the prompt reads STOP LOOKING, and the FIND PLAYERS on the empty podiums is gone. A pressing A (Space) during the search does nothing.
  - **Join:** wait until A reads `LOOKING FOR PLAYERS`, then B presses F. B reads `LOOKING FOR A MATCH…`, then lands in A's Dispatch. Both read `2/4`. (If B presses while A is still searching, both may open their own lobbies; they merge within about 15 s.)
  - **Vote:** both press A (Space). The ready line reads `2 / 2 VOTED`, tickets read WANTS TO START, the A prompt reads UNVOTE 2/2 and the line `STARTS IN 60`, counting down.
  - **Customize** during the count: X opens the sliders and a vote doesn't close them. The new look shows on the other PC.
  - **Unvote:** B presses A mid-count. The count stops (`LOOKING FOR PLAYERS · 2/4`). Vote again: it starts again at 60.
  - **Count end:** let it end. Both are made ready and the match starts. Back in Dispatch, no votes are set.
  - **Nudge:** wait 2 minutes with nobody new. The line reads `NOBODY NEW FOR A WHILE · VOTE TO START`. A new player joining puts it off again. A alone in an open lobby never sees it, and after a match it needs 2 minutes from the return to Dispatch.
  - **Back out, then clock in:** in a full lobby (or after a vote's count ends), the host presses B during the 3-2-1 all-ready countdown: the countdown stops and the A prompt reads CLOCK IN. Press A: the countdown runs again and the match starts.
  - **Stop looking clears votes:** A votes, then presses LB (STOP LOOKING): `FRIENDS ONLY`, and no ticket reads WANTS TO START. LB again: the lobby reopens with `0 / 2 VOTED` and no count.
  - **No CPU drivers:** a 2-of-2 vote start plays with just the two of you (no bots in the empty seats).
  - **4 seats:** a 3rd and 4th player join (a third PC, plus a fourth machine or two split-screen players if couch online is on). With 4 seats the count starts with no votes.
  - **Late arrival:** a vote count is running on 2 or 3 seats and another player joins. The count keeps its time.
  - **Friends lobby:** A hosts, a friend joins, A presses F. The lobby opens (no search) and the party queues together. F again: STOP LOOKING, `FRIENDS ONLY`.
  - **Client:** a client's F and the prompt row show nothing for FIND PLAYERS, and R does nothing for anyone.

## 16c. Accessibility: playtest

For Steam's store-page accessibility section. Colourblind mode, Rumble and Text size are built (Options → ACCESSIBILITY).

- **Colourblind mode:** with a colour-blindness filter (protanopia, deuteranopia, tritanopia), check you can still tell all four players apart (the P1–P4 shape badges, the safe ghost colours) and spot a stolen package (its "!" badge).
- **Rumble off:** no pad shakes on boosts, hits or water; check each player's pad.
- **Text size:** at the largest size, in 4-way split and on the Steam Deck (1280×800), check nothing overlaps or gets cut off.

## 17. Reference

- Frame rate: `docs/performance.md`.
- Online safety: `docs/online-safety.md`.
- How the keyboard and display settings work: `docs/controls.md`. Steam features: `docs/steam/in-game-features.md`.
- What's left before launch: `docs/launch-checklist.md`.
- What's next: `docs/superpowers/plans/2026-10-01-remaining-work-handoff.md`.
- Bots path on the **Scooter** NavMesh (agent type Scooter; a NavMesh Surface for it in `Design Scene(Main)` and `FinalAreaScene`). After moving roads, walls or buildings, select that surface and **Bake** again, then save the scene. Its NavMesh Modifiers keep rocks, walls, buildings and the pedestrians' road blockers out; kickables are left out of the bake.

## Localization: check

The Unity Localization tables are set up (`Assets/Localization`). The strings and translations are in `Assets/Resources/Localization/strings.csv`.
- After editing the CSV (`python tools/strings.py`): **Tools → Dead on Arrival → Localization → Reimport Strings.**
- **Look by eye, in French and Czech say:** the title screen's words and flag, the Options rows and the LANGUAGE row's flag, the pause menu, and a Czech word with accents (ČEŠTINA on the LANGUAGE row) to see the drawn marks sit well on their letters.
- **Before release:** a native speaker checks each language's column (add the code to `reviewed`).
