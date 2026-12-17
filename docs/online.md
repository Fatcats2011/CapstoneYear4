# Online play

Online multiplayer is being built in steps (roadmap Phase 3: `docs/superpowers/plans/2026-09-22-steam-split-screen-and-online.md`). Local split-screen doesn't touch any of it: nothing online runs unless a player picks Online Play on the title screen or accepts a Steam friend's invite (Local Play and Online Play, below).

## What's there so far

### Phase 3A: the session

- Packages:
  - Netcode for GameObjects **1.15.1**, with Unity Transport 1.5.0. 1.15 is the newest line for Unity 2022.3; 2.x needs Unity 6.
  - The community **SteamNetworkingSockets** transport, pinned to commit `d862504b`. Its newer commit targets Unity 6's transport.
  - **ParrelSync 1.5.3** (editor only).
- `OnlineSession` (`Assets/Scripts/Online/OnlineSession.cs`) hosts or joins a match. Its role is Host or Client while a session runs, Offline otherwise.
  - Direct, by IP address (Unity Transport): `HostDirect` / `JoinDirect`. For the editor and LAN.
  - Steam, peer to peer through Steam's relay: `HostSteam` / `JoinSteam(hostSteamId)`. For builds with Steam running. The Steam lobby that hands out the host's Steam ID is roadmap Task 3.2.
  - `Leave` ends a session.
  - `Ended` says why a session ended by itself: "The host left the match.", "Couldn't reach the host.", the host's reason for turning a player away, or (on the host) "The connection was lost."
- `JoinRules` (`Assets/Scripts/Online/JoinRules.cs`): the host lets a player in only if all three hold:
  - They're on the same build (`Application.version`).
  - There's a free seat (4 players).
  - The host is still on the title screen, in options or credits, or in player select.

### Phase 3B: online player select

- **Seats.** The host takes the first seat (P1) and each joiner the lowest free one. A seat is the player's slot on every machine: their company, podium, spawn point and name (P1–P4). In code, seats count from 0.
- **This machine's player moves into its seat**, taking their controller with them. Since Phase 3J several players can share one machine: see Phase 3J below.
- **Player select is the online lobby, called Dispatch** (`DispatchMenu`, `DispatchBoard`; Local Play's player select is unchanged).
  - Every other player's scooter stands on its podium, in its company's colours, with their ghost colour and hat, which update as they change them. Their ghost shows a new look off only once, as their customize pop-up closes with DONE (`OnlinePlayer.Customizing`, `RestyleWatch.Closed`), not on every scroll.
  - **The room.**
    - Online, the scooters stand in the Dispatch room's seats (`PlayerInstantiate.dispatchSeats`, the `SeatN_Spawn` points of `Dispatch_Room.fbx`), all four in one view.
    - Offline they stand in the menu's own booths (`menuSpawnPositions`), as before.
    - Players are re-placed whenever player select opens, and when this machine first gets a seat.
    - Without all four room seats wired, online uses the booths too (`DispatchRules.Podium`).
    - **The room is its own scene,** `Multiplayerlobby`.
      - The board loads it alongside the menu as it comes up, and unloads it as it goes (`DispatchRoomLoader`, one load or unload at a time).
      - A match's own scene load takes it along.
      - Nothing is unloaded while the game is leaving Play Mode or quitting (`UnityRoomScenes.Leaving`). Stopping Play online ends the session first, which hides the board for one last frame, and unloading a scene during that teardown crashed the editor.
      - The game's `SceneManager` ignores additive loads, so the room is never taken for a match scene.
      - Its `DispatchRoom` gives:
        - the seats (`DispatchRules.RoomSeats`: those wired on `PlayerInstantiate` win when all four are);
        - the ticket anchors (`SeatN_Ticket`: each ticket sits over its anchor as the room camera sees it);
        - the camera (depth 10, so `CameraBudget` turns the players' own views off behind it).
      - It colours each `PodiumN_Rim` in its seat's company colour.
      - On arriving, it moves the scooters onto its seats.
      - **Tools → Dead on Arrival → Dispatch** sets the scene up and builds the board (`DispatchLobbyBuilder`).
    - Picking Multiplayer shows the board at once, while the lobby is still being made (`OnlinePlay.GettingOnline`), and the board re-checks after every Update (`LateUpdate`), so Local Play's player select never flashes up first. Until the room's scene is up, a dark backdrop covers the screen (`DispatchBoard.backdrop`).
    - **Customize (X)** pops up over the board (`CustomizeCard`, built by `DispatchBoard` at runtime in the game's card style): the room dimmed, CUSTOMIZE, the player's ghost from their preview (`PlayerSelectCanvas.ViewPicture`, cropped to the ghost by `DispatchRules.CustomizeCrop`, the same for every seat) in a dark rounded inset, a COLOUR and a HAT row (`< icon NAME >`, the row the d-pad changes in gold) and DONE. The sliders never show on Dispatch (`CustomizationSelector.SetSlidersShown`); the old builder-made pop-up (`DispatchBoard.customizePanel`) stays hidden. B (or X again) closes it with DONE, and the ghost shows its new look off once if it changed (`DispatchMenu`, `RestyleWatch`); A readies from it (the ghost cheers instead). The quarter-screen preview panels stay hidden on Dispatch: the board would cover them.
    - **Profile pictures.** Each player's Steam ID travels with their name (`OnlinePlayer.SteamId`, written by its owner). Every machine loads each player's large Steam avatar itself (`SteamAvatars`: asked of Steam until it's there, made into a texture once, none without Steam) and the board hangs it under that player's podium (`DispatchBoard.avatarFrames`, at the room's `SeatN_Avatar` anchors). A free seat, a player without Steam or a picture still loading shows none.
    - **The wall clock** tells the computer's time (`RoomClock`). Its hands were modelled at ten to two: it works out twelve and three from them, so a mirrored import still reads right.
    - The "ALL ORDERS DISPATCHED" banner sits over the tickets, clear of player select's 3-2-1 at the screen's centre.
    - The room's camera is the closest, lowest one (looking at most `MAX_PITCH` up or down) that still shows each podium with its ghost and hat above the prompts, and each ticket between the top row and the prompts (`DispatchLobbyBuilder.Frame`).
    - The board hides the player-select preview panels (`PlayerSelectCanvas.playerViews`), except a local player's while their sliders are open.
    - It also hides what would cover the room: the old lobby's look (`PlayerSelectCanvas.dispatchHides`) and the title screen's canvas, which only stops drawing (`dispatchHideCanvases`).
    - The tickets sit over the board's anchors, each sized to `DispatchBoard.TICKET_FILL` of the gap between them. The room dims its backdrop (`DispatchRoom.BACKDROP`); the builder adds a spotlight per podium and scales the model (`ROOM_SCALE`).
    - The board switches the room's camera (`DispatchBoard.roomCamera`) on and off with itself, for a room built into the menu scene instead.
  - **Tickets.** A corkboard over the podiums has one ticket per seat (`TicketView`): the player's name, their company, and the state. Empty is `HIRING…`, seated but not ready is `GETTING READY…`, ready is stamped `DISPATCHED`. The counter on the top right reads `{ready} / {seated} READY`.
  - **A clocks in** (readies up, the stamp). **X customizes:** the colour and hat sliders are hidden until X shows them, and the ticket follows the choices. B or A hides them again. **Y invites** (Steam's window). **B leaves.**
  - When everyone's ready, the banner says `ALL ORDERS DISPATCHED`, the 3-2-1 runs, and the match starts. After the results the players are back on Dispatch, unstamped.
  - The join prompts are hidden the whole time Dispatch shows.
  - Who's ready counts on every machine.
- **Clients follow the host's menus:** title screen and player select. The host's options and credits show as the title screen.
- **When everyone's ready, the match starts on every machine** (Phase 3C, below).
- How it works:
  - **Network objects.** The host spawns two kinds of small network objects: `OnlineMatch` (its game state, sent one state at a time and in order) and an `OnlinePlayer` per machine (seat, colour, hat, ready, customizing).
    - The prefabs are in `Assets/Prefabs/Online/`, listed in `Assets/Resources/Online/OnlinePrefabs.asset`.
    - Netcode also lists them in `Assets/DefaultNetworkPrefabs.asset`.
    - Each prefab file saves its Netcode id, and a build uses the saved one. After a script builds or changes an online prefab, use **Tools → Dead on Arrival → Online → Save Network Prefab IDs** (`NetworkPrefabIds`). `OnlinePrefabsTests` checks the saved ids.
  - **`OnlineGame`** is the game's side of a session:
    - It sets `GameAuthority.Role` and the scene flow (`OnlineSceneFlow`).
    - It seats this machine's player, and shows other machines' players.
    - It shares choices and relays the host's states.
    - Whatever starts a session for the game adds one: the Online menu now, the Steam lobby later.
  - **Names.** Each machine's player shares its name as `OnlinePlayer.displayName` (a network variable the owner writes; read it as `OnlinePlayer.Name`, shared with `ShareName`).
    - The name is the Steam name (`SteamNames`), cleaned by `PlayerNames.Clean` (control, format and line-separator characters out, a length cap) once per session and cached in `OnlineGame`.
    - A ticket shows `PlayerNames.Shown`: the synced name, or `Player {seat+1}` while it's empty or not here yet.
    - The ticket's colour and hat text come from `displayName` on the colour and hat assets (`PlayerColorInformationSO`, `PlayerHatInformationSO`).
  - **Another machine's scooter** is `PlayerAvatar.prefab` alone (`RemoteAvatar`).
    - Its controls, physics, water respawns and horn gauge are off.
    - It's dressed by `ScooterLook` (see `docs/player-prefab.md`).

### Phase 3C: driving together

- **Starting the match.** When everyone's ready, the host starts the load on every machine:
  - Each machine loads the game behind its loading screen and tells the host when it's done. Online there's no "press A".
  - Once every machine has it (or has left), the host shows it everywhere, and the match starts together.
  - The golden round's scene loads the same way.
- **Each machine drives its own scooter.** Every other machine shows it where its owner has it, with its boost trail, skid marks, drift sparks and rider.
  - A scooter that spawns far away appears there at once. It doesn't slide across the map.
  - A scooter that falls in the water disappears on other machines, and bumps nobody there, until it rises from its grave where its machine shows it.
  - Until its machine sends a first position, it stays where it was (its podium).
- **The host runs the match:** its states (cutscenes, waves, results) and its match clock reach every machine.
  - There is no tutorial online: players start in the city (`TutorialManager.Skipping`). Phase 3F's online tutorial is switched off.
- **Back to the menu:**
  - The host takes everyone back, from its pause menu, or from the results when the rematch vote ends that way (Rematch, below).
  - Online, the menu opens on player select, the lobby, not the title screen (`MainMenu.Start`). Everyone can ready up again, and Y and B work there.
  - A client picking "main menu" on its own leaves the session.
- **A machine that leaves mid-match:** its scooter goes on every other machine, and the match goes on. One that leaves on the loading screen: the match starts without it.
- How it works:
  - **Scene loads:**
    - `OnlineSceneFlow` and `LoadRound`: the host starts every load, counts who's ready and shows the scene.
    - `SceneManager`'s held loads (`IMatchLoader`) do the loading.
    - A state that reaches a client while its new scene is still coming up waits for it (`OnlineGame`).
    - Netcode's own scene management stays off.
  - **`OnlineScooter`:** one per machine, beside its `OnlinePlayer`.
    - Two proxies carry its pose, each moved by its owner through an `OwnerNetworkTransform`: the ball, and the model's world pose (slope, lean, drift, hop and wheelie).
    - `DriveFlags` say what it's doing, including a rider hidden for a respawn (`Respawn.RiderHidden`). While it's hidden, every move jumps.
    - The proxies wait parked 10 km below the map until the first pose.
  - **`OnlineDriving`** (added by `OnlineGame`) runs every frame: it sends this machine's scooter out, and shows the others on their `RemoteAvatar` (`ScooterPose`, `BallDriving.ShowRemote`).
  - **The match clock** is the host's end time, in Netcode's server time (`MatchClock`, on `OnlineMatch`). With no waves running (the menu, after a match) the host shares a stopped clock.
  - **Another machine's scooter doesn't act on this machine** (`RemoteAvatar.IsRemote`): no water, steals, clashes or end-of-game freeze here. Its own machine does those. (Its orders: Phase 3E.)

### Phase 3D: playing over Steam

- **Y (triangle) in player select plays online** with Steam friends:
  - It makes a friends-only Steam lobby (four seats, a Steam member cap of 16), and hosts the match in it. Online Play doesn't open Steam's invite dialog by itself (players found it annoying); the old title screen's Y still does.
  - Once online, Y opens the invite dialog. Without Steam's overlay (the editor has none), a message says to invite from the Steam friends list.
  - A line along the top of player select says what Y and B do.
- **Friends join through Steam:** they accept the invite, or pick "Join Game" on the host in their friends list. With the game's own App ID that works whether their game is running or not (Steam starts it with `+connect_lobby`). With the test App ID, start the game first (Known limits).
  - The game answers once its title screen is up, and lands in the host's player select.
  - A lobby from another game or another build is left, with a message. So is one that answers after the player moved on.
  - A player in the middle of a local match is told to finish it first.
- **B (not ready) in player select leaves.** The host's B ends the match for everyone: the others see "The host left the match." and stay in their player select, offline.
- **Why a session ended** shows in the controller hint bar for 5 seconds (`OnlineGame.NOTICE_SECONDS`).
- How it works:
  - **`OnlineLobby`** is the lobby flow, in plain C# over `ILobbyService` (Steam's lobbies: `SteamLobbyService`) and `ISessionControl` (the game's session), so it's tested with fakes.
    - The lobby is tagged `game=doa` and `build=<version>` (`LobbyRules`).
    - It's left whenever the session stops. The host's lobby takes friends only while the host is in the menus.
  - **`OnlinePlay`** (made at launch) owns the lobby flow and the Steam session, which `OnlineGame` plays. It answers invites, keeps the lobby in step with the game's state, and shows the line along the top (`LobbyPrompt`).
  - **Y** is the UI map's "North Face" action, wired in code (`PlayerUIHandler.NORTH_ACTION`).
  - `OnlineGame.LeaveOnline` leaves whichever session this machine plays, so B works for the Steam one and the editor's.

### Phase 3E: orders online

- **Every machine sees the same orders.** The host runs them as a local match does:
  - Its waves spawn them.
  - Its beacons decide every pickup and delivery, for every scooter, another machine's too: that scooter counts where the host sees it.
- **Each change to an order reaches every machine, in order with the host's states** (spawn, pickup, delivery, drop, erase). Each client replays it through the same game code, so everything a pickup does happens everywhere:
  - The order rides on the right scooter. Its beacon, compass marker and arrow show.
  - Its dropoff glows for the holder's camera only, as in split-screen.
  - The rider slows down with the golden order and their boost recharges as in a local match.
- **Falling in the water holding orders:** the host drops them on the spots of the player's respawn point (since Phase 3G the host picks that point too). It picks how high each one flies and drops them for everyone. A machine can only drop its own player's orders.
- **Scores are the host's.** Each delivery scores on the host, and each player's score reaches every machine, with the placings. The golden order's growing value comes from the host too. The results match everywhere.
- **A machine that leaves mid-match:** its player's orders go back to the pool, instead of going with their scooter.
- How it works:
  - **Order keys** (`OrderBook`): every machine knows an order by its scene, value, pickup point and dropoff point, hashed the same way everywhere.
    - `OrderBookSceneTests` checks that no two orders in a match scene share a key.
    - There's no Netcode object per order: orders ride on scooters, and live in scenes Netcode doesn't manage.
  - **`OrderChange`** is one change as it travels, on `OnlineMatch` (`SendOrder`). Scores travel on each `OnlinePlayer` (`Score`), the golden value on `OnlineMatch` (`GoldenValue`), and a client's drop request as `AskDrop`.
  - **`OrderSync` says who may change orders:** the host, and offline as always. A client only changes them while it replays one of the host's changes, so its own spawner, beacons and respawns wait for the host. On the host only the outermost change goes out: what it does on the way (a delivery erasing the golden order) replays with it.
  - **`OnlineOrders`** (added by `OnlineGame`) sends the host's changes, replays them on clients, sends a client's drop requests, and shares the scores and the golden value.
  - **A client's host messages wait while its scene changes** (`HostQueue`): states and order changes stay in the host's order, and the golden order shows once the golden round's scene is up.
  - A client ends an order's fall, throw or pickup cooldown before it replays the next change to it (`Order.FinishMoves`), so late messages don't trip over its animations.
  - The orders a client's player holds when the host takes everyone back go back to their own scene (`Order.ReturnHome`): none rides into the menu.

### Phase 3F: the tutorial online (switched off)

**Online matches now skip the tutorial:** `TutorialManager.Skipping` is true whenever `GameAuthority.IsOnline` is, so the opening cutscene hands over to the first wave and everyone starts in the city (see Rematch, No tutorial). The code below is still in the project but doesn't run in a match. This section records how it worked:

- **Online matches started with the tutorial, as local ones do.**
  - Each player starts at the start of their seat's lane, with its instructions, tutorial order and cardboard cutout.
  - The tutorial orders are the host's, like every order (Phase 3E).
- **Stealing from the cutout:** boosting into it opens your lane's barrier at once. The host hands you the cutout's order, and every machine shows it on your scooter. Every machine shows the other lanes' steals too.
- **The first wave begins once every player has finished the tutorial**, by driving out of it into the city.
  - Each machine tells the host when its own player has finished.
  - A player who leaves mid-tutorial doesn't hold the others up.
  - If the host leaves, everyone goes back to the title screen (Phase 3I).
- How it works:
  - **`TutorialManager` counts seats:**
    - It records each finished seat (`SeatLearnt`).
    - It checks whether every seat still in the match has finished (`RecheckAlumni`), and checks again after a player leaves.
    - Each match starts the count over. Only the host, or a local match, ends the tutorial.
  - **A client's messages** leave the game code through `TutorialSync` and travel on `OnlineMatch` (`ReportLearnt`, `AskCutout`). The host only takes them for the sender's own seat.
  - **`OnlineTutorial`** (added by `OnlineGame`) is the glue.
  - **`CutoutHandler`** knows its seat's lane (`InSeat`):
    - On the host, or offline, a boost into it steals (`StealFor`).
    - On a client, its own player opens the barrier and asks the host.
    - Every machine opens a cutout once its order is taken.

### Phase 3G: steals, clashes and respawns

- **Steals and clashes work between machines, as in a local match.** Boosting into another player's scooter steals their best order if they aren't boosting, and clashes if they are. Every machine sees the same result:
  - A steal: the order moves to the thief's scooter, and the robbed player drops the rest, spins out and bounces away from the thief.
  - A clash: nobody steals, and both players go through each other (`BoostThrough`), with a shockwave in both their colours between them (`ClashRings`).
- **Two players trying to steal from each other at the same moment make one steal**, the same on every machine.
- **The golden order can be stolen online.** A player robbed of it isn't slowed any more (a 2024 bug, fixed in local play too).
- **Two players who fall in the water never rise on the same point**, and each one's orders land on their own point.
- How it works:
  - **The machine that drives the boosting scooter sees the bump and asks the host.** Its request leaves the game code through `StealSync` and travels on `OnlineMatch` (`AskSteal`). The host judges its own player's bumps at once, and takes a request only for the sender's own seat.
  - **`StealRules` is the host's judge.** It checks its own view of the two players:
    - Both are there, and neither is respawning.
    - Their balls are within 50 m (a request takes a moment to arrive).
    - That pair hasn't been hit in the last 2 s, either way round: when both machines ask about one bump, the first request wins.
    - It's a steal if the host sees the victim not boosting, a clash if it sees them boosting. The asker's own boost isn't checked: its flags can arrive after its request.
  - **A steal's effect on orders** travels as Phase 3E order changes: the stolen order moving (`OrderChange.Steal`), then the victim's drop.
  - **Bounces:** `PlayerHit` tells every machine about a steal or clash (`SendHit`), and each machine bounces only its own player. A steal's hit also carries what the bump did (`BumpOutcome`: stolen, slots full, nothing to steal, steals off, a mode's hit) and what the thief was paid; each machine announces it (`StealFeedback`) so its players' callouts match the host's. An outcome a build doesn't know shows nothing.
  - **`OnlineSteals`** (added by `OnlineGame`) is the glue for steals and clashes.
  - **Respawns:**
    - A client whose player falls in the water asks the host where they rise (`RespawnSync`, `AskRespawn`), and waits, hidden, for up to 2 s. With no answer, it picks its own point as before.
    - The host picks the nearest point nobody is rising from, and holds it for the respawn (`RespawnPoint.HoldFor`). It drops the player's orders there, then answers (`SendRespawn`).
    - **`OnlineRespawns`** is the glue.
  - On a client, hits and respawn points wait with the host's other messages (`HostQueue`).

### Phase 3H: one-shots, cutscenes and pause

- **Other players' scooters are heard here:** a boost, a drift boost, a full horn (their horns flash too), phasing through a building, falling in the water, pickups, deliveries and a steal's whoosh. They fade with distance from this machine's player: full within 10 m, silent from 60 m.
- **A player who falls in the water shows their wisp on every machine,** then their gravestone where they rise, and the reborn sparkle as they lift out of it.
- **The host's cutscenes end everywhere when the host's do.** Only the host's skip counts (the developer key L).
- **The wave bells and the whistle sound everywhere,** and at the whistle every scooter stops, not just the host's.
- **Pausing online doesn't stop the match.** The pause menu is this machine's own:
  - It closes when a cutscene, the results, loading or the lobby comes up.
  - A hint says what "Main Menu" does: the host's ends the match for everyone, a client's leaves it.
  - A controller lost while paused doesn't pause again.
- **Pedestrians, cans and slipstream react to other players' scooters too,** at the speed they're going. Each machine has its own pedestrians and cans.
- How it works:
  - **One-shots travel as cues** (`ScooterCue`). The calls that play a scooter's one-shots on its own machine also send a cue, through `CueSync`: `SoundPool` for the sounds, `Respawn` for a rise. A client reports its cues to the host (`ReportCue`). The host takes a cue only for the sender's own seat, shows it, and sends it to every client (`SendCue`). The host's own player's go straight to every client.
  - **Order sounds aren't cues:** every machine replays the host's order changes on every scooter (Phases 3E and 3G), so another player's scooter plays its pickups, deliveries and whoosh here too.
  - **Another machine's scooter plays one-shots only,** through its sound pool, which stays off (no engine hum): `SoundPool.PlayRemote`. `RemoteSound` sets the volume by distance, because the game's sounds are all 2D.
  - **Ghost emotes** (`PlayerEmotes`) mostly need no traffic: each machine plays them from events it already sees. Two travel as cues. A player's d-pad emote (`EmoteHandler` → `PlayerEmotes.Pad`) is sent as `CueKind.Emote0`..`Emote3` (up, right, down, left); other machines play the matching action on that player's ghost (`PlayerEmotes.ShowPad`) and its emote sound by distance (`SoundPool.PlayRemote`). A hard bump (`PlayerEmoteRules.HardBump`) is judged only on the host (`FeatSync.Bumped`), so the host sends `CueKind.Dizzy` for the victim's seat, and every client plays SeeingStars on that ghost, its own player's too. The host's ghosts heard the bump itself. Bots have no d-pad emotes.
  - **Cue kinds are checked:** a client gets only kinds its game knows (`NetChecks.Defined` in `CueClientRpc`), so an older game drops a newer kind. The host refuses a client's report of an unknown kind or of `Dizzy`, which only the host sends (`ScooterCue.HostOnly`). New kinds go on the end of `CueKind`.
  - **Respawns:** the wisp shows while the rider is hidden (the flags byte). The owner sends `ScooterCue.Rise` with its point, whoever picked it, and other machines put up the gravestone and play the sparkle there (`Respawn.ShowRise`).
  - **The clock:** the host's `OrderManager` rings its bells and time up (`ClockCue`), and every client plays them (`RingClock`, `OrderManager.FollowHostClockCue`). At time up a client stops its own player, as the host does.
  - **`OnlineCues`** (added by `OnlineGame`) is the glue. One-shots don't wait with the host's states (`HostQueue`): a one-shot is about the moment it happens.
  - **Cutscenes:** a client's cutscene ends when the state it hands over to arrives from the host (the tutorial after the opening, the golden round after its cutscene). `CutsceneManager.Skip` works only where states are decided.
  - **Pause:** `PausePolicy` says when the pause menu closes and what it says online. `PlayerInstantiate.IsPaused` says whether it's open; `ControllerDisconnectPolicy` uses that, not `Time.timeScale`.
  - **Another machine's scooter's speed:** `BallDriving.ShowRemote` sets its `CurrentVelocity`, which pedestrians (`BallCollision`), cans (`CanKicker`) and slipstream read. Bumping something here doesn't drop its drift: its own machine does that.

### Phase 3I: disconnects and versions

- **When the host leaves, or its game stops answering, everyone else goes back to the title screen** and sees "The host left the match.", from anywhere in a match: a cutscene, a paused game, or a loading screen.
  - A load that's under way finishes behind the loading screen first, and nothing in it starts.
  - The message shows at once, and again when the title screen is up.
  - A host whose own connection fails goes back too, with "The connection was lost."
- **A player who leaves holding the golden order** puts it back at its start, at its starting value, and the golden round goes on for everyone else.
- **A player who leaves while their delivery is in the air:** it lands as usual, and the order goes back to the pool.
- **A friend whose game is another build is told before joining**, even with the same version number: "That match is on another build of version …". The lobby's build tag carries the build's Netcode setup.
- **In the editor, a machine that stops answering is dropped after 90 s**: a cold load of the game scene can stall for over 30 s. Over Steam, Steam's own timeouts apply.
- **Every machine logs each match load:** "Online: the Game scene was ready here after … s; its longest frame took … s". In a build it's in `Player.log`.
- How it works:
  - **`OnlineGame.ShowEnd`:** a session that ends by itself away from the menus takes the game back through the local loader (`SceneFlow.Current.ReturnToMenu()`), and says why again once the menus are up.
  - **A held load can't be called off:** Unity keeps every later load waiting behind it. So `SceneManager.LoadMenuScene` shows the held scene as soon as it's loaded, and loads the menu as soon as that scene is up, before its scripts start. `ISceneFlow.LeavingForMenu` tells the scene's `SpawnManager` to start nothing. A second trip to the menu while one is on its way does nothing.
  - **A cutscene stops when a load starts** (`CutsceneManager`). Offline by then, it would otherwise ask for the tutorial during the trip to the menu.
  - **The golden order** goes back through `EraseGoldWithoutDelivering`, then `InitOrder` (`OrderHandler.ReleaseOrders`): two order changes clients already replay (`EraseGold`, `Spawn`).
    - `EraseGoldWithoutDelivering` puts its beacon out without erasing the order through it (`OrderBeacon.PutOut`). Erasing it there would deliver it, which ends the golden round.
    - Putting the golden order out turns the golden round back on (`OrderManager.AddOrder`), so its value grows again for the next holder.
  - **A delivery's throw leaves the scooter** (`Order.DeliverOrder`, `ReturnHome`): a scooter that goes mid-throw doesn't take the order with it.
  - **Builds:** `LobbyRules.BuildTag` is the version plus `OnlineSession.NetcodeSetup`: the hash Netcode compares when a player joins (its protocol, the network prefabs' ids and the session's settings). `LobbyRules.Refusal` names both versions when they differ, and says "another build" when only the setups do.
  - **Timeouts:** direct sessions wait `OnlineSession.DIRECT_DISCONNECT_MS` (90 s). Unity Transport reads it when a session starts.
  - **`LoadWatch`** times each match load on every machine: `OnlineSceneFlow.Tick`, from `OnlineGame.Update`.

### Phase 3J: several players on one machine online

- **Up to 4 players in all, any mix of machines:** two players on one PC and two on another, or three and one, each machine split-screening its own players.
  - Each of a machine's players has their own seat, scooter, company and view there, and every other machine sees them as separate players.
  - Hosting or joining with several players here: the first sits down as the session starts; the others a round trip later (on the host, at once).
  - A controller pressing A in player select once online joins this machine's player select, and sits down the same way.
  - **B in player select:** this machine's menu player leaves the match, as before (the host's ends it for everyone). Any other player here leaves player select and gives their seat back.
  - **A full match:** a machine's players the host has no seat for are told "That match is full." and leave player select. A player still waiting for a seat when the match starts is told it has started.
  - Achievements a machine's players earn unlock for that machine's Steam account, as in local split-screen. Other machines' sounds fade with the distance to the nearest of this machine's players.
- **Off for now:** `OnlineRules.OnePlayerPerMachine` is `true`, so online there is one player per machine on Dispatch: a second controller can't join, and going online drops extra local players (`PlayerInstantiate.DropExtraLocalPlayers`). Couch seats online are switched off, not removed: everything in Phase 3J is kept, and setting the flag to `false` turns it back on. Tests that seat two local players online set it to `false` themselves.
- How it works:
  - **Seats belong to machines, several each** (`SeatTable`). The host spawns one `OnlinePlayer` and `OnlineScooter` per seat, owned by that seat's machine, with the seat (`OnlineSession.SpawningSeat`). Every host check that a request names the sender's own seat is `OnlineSession.Owns(machine, seat)`.
  - **A machine joins with one seat and asks for each further one:** `OnlineSession.AskSeat` (a client's goes as `OnlineMatch.AskSeat`, rate-limited as `RpcKind.Seat`). The host applies the join rules (full, started), then seats and spawns, or refuses (`SeatRefused`). `FreeSeat` gives one back; the host ignores another machine's seat or a machine's last.
  - **This machine's players move into the seats it holds** (`PlayerInstantiate.GiveSeat`, `CouchSeats.Plan`): a player already in one stays, the menu player takes the first free one, and a move is a leave and rejoin next frame with the same device (as one player's move always was). A player without a seat waits where they joined (`UnseatedLocalCount`), and `OnlineGame` asks the host for one per waiting player (`SeatAsker`).
  - **Rate limits** grow with the seats a machine holds (`RateGate.Allow`'s `players`): four players on one machine send four players' requests.
  - **A seat given back during a load isn't the machine leaving** (`OnlineGame.MachineGone`).

### Phase 5A: bumps, and the deferred fixes

- **Bumping another player's scooter pushes them, on their machine too.** Another machine's scooter is kinematic here, so before this only the bumper moved.
  - The machine whose player drives into another machine's scooter (not boosting: boosting into someone is a steal or a clash) reports the bump, with how fast they closed.
  - The host checks it (both there, within reach, neither respawning; one bump per pair per half second), then every machine hears it.
  - The bumped player's own machine pushes them away from the bumper: a quarter of a clash at 10 m/s, a whole clash at 40 m/s.
- **A host taking everyone back to the menu while a slow machine's match is still coming up:** that machine no longer shows the match starting on the way out.
- **Other machines' sounds play as on their own machine:** a death on the players' mixer group, and a phase takes over the boost's sound.
- **A double "Join Game" enters the lobby once**, and a lobby Steam refuses at once is reported at once (Y isn't left blocked).
- How it works:
  - **Bumps:** `BumpReporter` (added by `OnlineBumps` to each of this machine's players' balls) reports through `BumpSync`. `OnlineMatch.AskBump` takes it to the host (rate-limited as `RpcKind.Bump`), `BumpRules` decides, and `PlayerBump` (`SendBump`) reaches every machine. `BallDriving.PushFrom` pushes.
  - **The menu return:** `OnlineGame` drops the host messages still waiting for this machine's scene when the host's return reaches it (`OnlineMatch.ReturnRequested`).
  - **`OnlineSession.Ended`** calls each listener on its own: one that throws is logged and the rest still hear it (the Steam lobby's leave).

### Phase 5B: the last deferred fixes

- **A hard bump right after a weak one counts.** A parked player's machine reports a weak bump as another scooter rams it; within the pair's half second, one harder report still goes through (`BumpRules.TooSoon`; only one, so rising reports can't add pushes up). A push from the host is never shown harder than a clash (`BumpRules.Shown`).
- **No player is made mid-match** for Space on an unused keyboard or a fifth controller: `PlayerJoiner` asks `PlayerJoiner.Welcomes` before joining.
- **Seats:**
  - As the match starts, the host frees each machine's extra seats whose players aren't ready (`SeatTable.UnreadyExtras`, `OnlineSession.DropUnreadyExtras`, from `OnlineGame` as the host leaves the menus): a seat granted that moment no longer shows everywhere for a round trip.
  - The host ignores a seat ask from a machine that holds no seat (it left).
  - A controller joining while this machine's menu player moves seats isn't a second menu player, and a failed move leaves nothing behind for that controller's next join.
- **A machine the host takes back to the menu while its match scene is still coming up** gets there once the loading screen's delay (8 s) is over. Phase 5A thought it stayed in the game scene; its checks gave up before the delay ended (`DisconnectsNetworkTests.…ThisMachineReachesTheMenu`).

### Local Play and Online Play on the title screen

- **The title screen** has, top to bottom, MULTIPLAYER (Online Play), LOCAL (Local Play), Options, Credits and Quit. The scene's entries are images, so `TitleEntries` decides what each place does from how many `MainMenu` holds: with 4 (before the Online Play art), it's the old title screen.
- **Local Play** goes to player select as Play did: split screen, with nothing online. Y does nothing and there's no line along the top.
- **Online Play** (`MainMenu.SwapToOnline`) goes to player select, then `OnlinePlay.StartOnline` hosts a lobby (`OnlineLobby.Host(invite: false)`), without opening Steam's invite window: Y on Dispatch opens it. Player select comes first: a lobby still being made is kept only there.
- **Failure:** no Steam, no lobby, or a session that won't start. `OnlineLobby.HostFailed` fires; the reason shows in the hint bar, and for a host attempt from Online Play, OnlinePlay unreadies this machine's players and goes back to the title screen while the game is still in offline player select (`OnlinePlay.BackToTitle`). A player who moved on is left alone, and Y on the old title screen only says why, as before.
- **Y** (`OnlinePlay.YAction`):
  - online: reopens the invite window;
  - offline: nothing, or, on the old 4-entry title screen, it goes online.
- **B** is unchanged.
- **Accepting a friend's invite** works as before, from Local Play's player select too.

### Matchmaking

Playing with strangers is opt-in: a lobby is created friends only, exactly as before. Only Find (F / LB, the host) makes it public. The lobby then is a queue: players take its seats, vote to start, and a countdown starts the match. The code is `MatchRules` (constants, rules, copy), `Matchmaker` (Find), `OnlineLobby.SetFill` (opening and closing the lobby), `AutoStartClock` (the countdown) and `OnlineGame` (votes, the nudge, the start).
- **Find** (left shoulder / F, the host only; a client's press does nothing, with no sound):
  - **A lone host** searches Steam's public lobbies of this build for a free seat (`MAX_RESULTS` = 50, one search every `SEARCH_GAP` = 5 s) and moves into the fullest, trying up to `MAX_TRIES` = 3. A host turning it away for want of a seat doesn't count as a try, but no more than `MAX_ATTEMPTS` = 10 lobbies are moved into in all. A search Steam doesn't answer within `SEARCH_TIMEOUT` = 10 s counts as none found, and a found lobby it doesn't answer within that as one that couldn't be entered. Each search has its own id (`ILobbyService.Search`, carried by `Found`): a search timed out or cancelled that answers late, even during a newer one, is ignored.
  - **With friends in the lobby** (another machine seated, or a Steam lobby member still connecting: `OnlineLobby.HasCompany` reads `ILobbyService.MemberCount`) it doesn't search: `Matchmaker.Find` calls `SetFill(true)` and the party queues together in its own lobby. Pressed again while the lobby is already open, it returns false.
  - Pressed within `SEARCH_GAP` of the last search it waits for the gap and searches then (shown as searching meanwhile; Stop Looking drops it). It does nothing while an invite is being answered by a switch (`OnlineLobby.AnsweringBySwitch`), and a switch that completes for anything else cancels a running Find.
  - **Stop looking** (F / LB again, the host only, while searching or in an open lobby, and not while the host's player is ready: `DispatchMenu` returns None then, so an all-ready countdown runs on): `Match.Cancel()` and `SetFill(false)`: the lobby is friends only again. B also cancels a search, and so does a friend's invite accepted. A host leaving its lobby (B, or the session ending) sets an open one back to friends only first.
  - With none, the host's own lobby opens to anyone (hosted again if the last try left it) and says so: `No open matches right now. Your lobby is open to anyone.` When it can't (the old session hasn't stopped yet), it says only `No open matches right now.`
  - The status line shows `LOOKING FOR A MATCH…` meanwhile. B cancels, and so does a friend's invite accepted.
  - Between sessions (its own session left, the new host not reached yet: 1-3 s over Steam, up to about 10 s for a host that's gone), the machine is offline but Dispatch stays up (`Matchmaker.Switching`). A, X, Y, the d-pad and the shoulders do nothing then. B cancels the switch (`Matchmaker.BackBetweenSessions`) and lands the player back in their own lobby: it's hosted again, friends only or open to anyone as it was before the switch, without the invite window. Dispatch stays up (and A waits) until it hosts; B again meanwhile does nothing. A lobby not hosted within `SEARCH_TIMEOUT` = 10 s (Steam never answers) is given up: the player hears `Steam couldn't open a lobby. Try again.` and goes back to the title screen, as a failed Online Play does (`Matchmaker.RehostFailed`). Nothing falls through to Local Play. A friend's invite accepted then still joins the friend, and leaving the menus stops the switch quietly.
  - A lone host with its lobby open searches again every `RESEARCH` = 15 s, quietly: the status line doesn't show it, B doesn't cancel it (B leaves the lobby, as it always does), and it never opens the lobby (its own is left as it is; one it had to leave is hosted again open to anyone). Between sessions, B is that leave: the switch is dropped and the player goes to the title screen. The smaller side moves (`MatchRules.ShouldMove`: seats taken from the `open` tag or Steam's member count, whichever is more, `MatchRules.SeatsTaken`); only between two lone hosts (or two parties of the same size) does the Steam ID decide, the higher one moving, so two such hosts never both leave. A search reads each lobby's owner from the `owner` tag its host sets to its own Steam ID (`MatchRules.OWNER_KEY`; Steam only tells a lobby's members who owns it), and a lobby with no readable tag is never yielded to by an equal.
  - **Open parties merge** (playtest, 2026-12-12). An open host with friends whose party fits half the seats (`MatchRules.PartyMaySearch`: party seats * 2 <= 4, every Steam member connected) searches quietly too, for its party's seats. When it should move (`ShouldMove`), the host leads: `OnlineLobby.Lead` enters the found lobby while keeping its own lobby and session, and checks it live (`Unfit`: no `move` tag of its own, `mm` on, `MatchRules.FreeSeatsNow` >= the party's seats). Then it writes `move` = the found lobby's id on its own lobby and clears `mm` (`Scouted`; every player hears `Moving your party into another open lobby…`). Each client's `Matchmaker.Tick` reads `OnlineLobby.MoveTarget` once and `Follow`s: it enters the found lobby, then leaves its old lobby and session and joins the found lobby's host. The leading host finishes (`FinishLead`: leaves and joins too) once no other machine is connected and its own Steam lobby has no other member; if they haven't all gone within `SEARCH_TIMEOUT` it aborts (`AbortLead`: leaves the found lobby, clears `move`, `mm` back on) and stays with whoever is left. A friend whose join fails after leaving hosts a lobby again, open, and is told none was found; Stop Looking or B while leading aborts. A party of three never merges with anyone (three can't be the smaller side of four seats); two plus two, two plus one and lone hosts do.
  - **Lobbies that failed** are skipped by later searches (`Matchmaker.Remember`): `FORGET_FAILED_ONCE` = 30 s after one failure, `FORGET_FAILED` = 120 s after more, and for the rest of the session once banned (`LobbyRefusal.Banned`). A lobby turned away for want of a seat isn't remembered. `Found matches on another version…` is said only when no lobby of this build was found at all.
  - **Checks once entered** (`OnlineLobby.SwitchEntered`): a Find or a lead that finds the lobby has stopped looking (`mm` off) is refused, one that has filled up (`FreeSeatsNow`) is turned away for want of a seat; either keeps its own lobby. A full open lobby clears `mm` (out of searches) and sets it back when a seat frees (`ShowOpenSeats`). While not open, `LetsIn` lets in only Steam friends (`ILobbyService.IsFriend`) and machines it let in before in this hosting session.
  - **Waits that end**: a switch's join of the found host not answered within `SEARCH_TIMEOUT` is given up (`OnlineLobby.GiveUpJoining`) and the lobby is hosted again. A host that drops within `SEARCH_TIMEOUT` of the player arriving (`Switched`) has its lobby hosted again, open. A lobby made again after a failed move that fails, or isn't made within `SEARCH_TIMEOUT`, raises `RehostFailed` (title screen, `Steam couldn't open a lobby. Try again.`). Online Play pressed while the last session is still stopping (`ISessionControl.Stopping`) makes the lobby once it has stopped (`OnlineLobby.Tick`). B pressed offline while an invite is being answered drops the join (`OnlineLobby.Abandon`). An invite into a lobby closed for its match says `That match has already started.` (`ILobbyService.WhyNotEntered`, `OnlineLobby.EnterFailure`).
  - Logs: every step starts `Matchmaking:` (found / this build / failed lately / other build / to try counts, the reason a move failed, the party's lead and follow), with no Steam IDs.
- **Right shoulder / R (Fill)** is gone: nothing is bound to it.
- **Vote** (A / Space, in an open lobby): `DispatchAction.Vote` / `Unvote` toggles `MenuInteractions.Voted`, which `OnlineGame` shares as `OnlinePlayer.Voted` (owner-written). It is separate from Ready and leaves the customize sliders as they are, so customizing works while voting, searching or counting down (X opens them whatever the vote; only Ready blocks it). In a friends-only lobby A readies as before. During a lone host's search (searching, no open lobby yet) A does nothing.
  - **After the countdown** (`OnlineGame.StartPassed`: the shared start is set with no time left) A clocks in again (`DispatchAction.Ready` / `CloseAndReady`) and the prompt reads CLOCK IN (`OnlineGame.Voting` is false), so a player who pressed B during Dispatch's all-ready countdown can rejoin it and the match starts.
  - **The vote clears** when the player loses their seat, at match start, at session end, and whenever the lobby stops being a queue: each machine takes its own players' votes back in `OnlineGame.ShareLocalChoices` while `!InQueue && !Searching` (looking stopped, a search cancelled, Fill off), so reopening never counts old votes. Out of a queue `OnlineGame.Votes` counts none and a ticket never shows a vote (`DispatchBoard.Apply` drops `TicketState.Voted`).
- **The vote passes** (`MatchRules.VotePassed`) when at least 2 seats are taken and `votes * 2 > seats`. Seats are people's seats only (`OnlineGame.SeatsTaken`: CPU drivers don't count; two local players take two). `MatchRules.QueueCounting` is true with 4 seats (`Constants.MAX_PLAYERS`) or a passed vote.
- **The countdown** (`AutoStartClock.StartAt(open, seatsTaken, votes, now)`): while the lobby is open and `QueueCounting` holds, it counts `AUTO_START` = 60 s from the moment that first became true. The host shares the time (`OnlineMatch.AutoStartAt`, server time, and `OnlineMatch.Queue` for whether the lobby is open). A new arrival doesn't restart it, and it is dropped if `QueueCounting` stops holding (the vote falls, a seat leaves, the lobby closes): the next time it holds it runs from then. At the end every machine readies its own players directly (not through A, so it never touches a vote), and `FORCE_GRACE` = 5 s later the host readies any seat still not ready, so Dispatch's all-ready countdown runs. A seat taken after that (a 4th player, another seat asked for, a machine back in) sits down ready (`OnlineGame.SeatWaitingPlayers`), and the match starts.
  - A lone host never starts by itself (the vote needs 2 seats), and a friends-only lobby never does.
  - **No CPU drivers** in a match from a public lobby (`BotFill.On(sessionFills, rulesBots, queue)`, with `OrderManager.PublicLobby()`): a 2-of-2 vote plays with 2 people. Only the host adds bots, so this one check covers every machine. A friends-only lobby still fills its empty seats when the Bots rule is on.
- **The nudge** (`MatchRules.ShowNudge(lastArrivalAt, now, counting, seatsTaken)`, read through `OnlineGame.ShowNudge`): in a queue with 2 seats or more taken (a vote that could pass), `NUDGE_AFTER` = 120 s since the last arrival and no countdown running. `AutoStartClock.LastArrivalAt` (shared as `OnlineMatch.LastArrivalAt`, server time; `NaN` = nobody yet) moves on with a machine's first seat in the session, and also when the queue opens: Fill turning on, or the lobby coming back to player select after a match. The status line then reads `NOBODY NEW FOR A WHILE · VOTE TO START`. It unlocks nothing.
- **Joins** are rate-limited per Steam ID (`JoinChurn`): at most `CHURN_LIMIT` = 5 accepted connections within `CHURN_WINDOW` = 60 s.
- **The status line** (`DispatchBoard.ShowMatchmaking`, `MatchRules.StatusLine`), in this order: `LOOKING FOR A MATCH…` (this player's Find is searching), `FRIENDS ONLY` (not open), `STARTS IN {s}` (whole seconds rounded up, while counting), `NOBODY NEW FOR A WHILE · VOTE TO START` (the nudge), else `LOOKING FOR PLAYERS · {n}/4` (seats taken). A client sees whether the lobby is open through `OnlineMatch.Queue`. The line is rebuilt only when what it shows changes (open, searching, whole seconds, seats taken, the nudge), so a countdown frame allocates nothing.
- **Dispatch board:** the ready line reads `{v} / {s} VOTED` in a queue (`DispatchRules.ReadyLine(tickets, inQueue)`), otherwise `{r} / {s} READY`. The Clock In prompt reads `VOTE START v/s` or `UNVOTE v/s` in a queue until its start has passed (`MatchRules.VotePrompt`), then CLOCK IN. A voter's ticket reads `WANTS TO START` (`TicketState.Voted`). The host's prompt row has FIND PLAYERS, or STOP LOOKING while looking (`MatchRules.FindPrompt`). For the host while not looking, a large F / LB with FIND PLAYERS sits on each empty podium, where a ghost would stand (`DispatchBoard.ShowFindHints`, placed through the room camera by `PlaceSeatFinds`). `ButtonPrompt` builds the glyph-and-label prompts.

**Manual check over Steam** (two PCs, two Steam accounts, the same build on both; the accounts needn't be friends). The full playtest is EDITOR-TODO 16s:
- A: Online Play, then LB (F). A alone searches first: the line shows `LOOKING FOR A MATCH…` for up to about 10 s (`SEARCH_TIMEOUT`). With nothing found, A's lobby opens and the line shows `LOOKING FOR PLAYERS · 1/4`.
- B: Online Play, then LB (F) once A's line reads `LOOKING FOR PLAYERS`. B's line shows `LOOKING FOR A MATCH…`, then B lands in A's Dispatch. Both then read `LOOKING FOR PLAYERS · 2/4`. (Pressed while A is still searching, both may open their own lobbies; the quiet search again then merges them within about 15 s.)
- Both press A (Space). The ready line reads `2 / 2 VOTED`, the tickets `WANTS TO START`, and the line `STARTS IN 60` counting down. Open customize (X) during it: it works.
- B presses A again: the vote drops and the count stops (`LOOKING FOR PLAYERS · 2/4`). Vote again and let it end: both are made ready and the match starts.
- After the match both are back in Dispatch with no votes. Wait 2 minutes with nobody new: the line shows the nudge. A alone never sees it.
- During Dispatch's all-ready countdown after the vote's count, A (the host) presses B (unready), then A: CLOCK IN readies again and the match starts.
- A votes, then A presses LB (STOP LOOKING) and LB again: the lobby reopens with no votes (`0 / 2 VOTED`).
- A 2-of-2 vote start plays with no CPU drivers.
- Friends lobby: A hosts, a friend joins, A presses LB (F). The lobby opens to strangers (no search) and the party queues together. A presses it again: STOP LOOKING, `FRIENDS ONLY`.

### Notices in each player's language

- What a host tells a player it turns away or sends off (full, started, another version, too many messages, taken out of the rematch) goes in Netcode's reason as a key and its arguments: `#loc:online.version|1.2|1.1` (`HostNotice.Encode`). The player's machine reads it in its own language (`HostNotice.Shown`, through `OnlineSession.EndReason`).
- A reason without a key (Netcode's own, an older build's) shows as it came, and so does a "key" the game doesn't know: a host's words are never taken for a key or markup. Both sides are cleaned and cut as before (`LobbyRules.Shown`).

### Connection info

- Every 2 s the host measures each seated machine's round trip (`NetworkTransport.GetCurrentRtt`, only for connected machines; its own seats are 0) and shares them (`PingBoard`, `OnlinePings` → `OnlineMatch.SharePings`). Clients check the board (`NetChecks.Sane(PingBoard)`) and keep the last (`PingSync`), with each seat's player's name.
- The online pause menu lists every seat: `P2  ALEX   II I 96MS` (three bars under 80 ms, two to 150 ms, one above; `PingRules`). Not on the driving HUD, not on the Dispatch tickets yet.
- `OnlinePingsNetworkTests` (port 7834).

### Matchmaking by distance

- A host tags its lobby with its Steam ping location (`MatchRules.LOCATION_KEY`, `ILobbyService.MyLocation`: `SteamNetworkingUtils.GetLocalPingLocation`).
- A searcher estimates each found lobby's round trip (`ILobbyService.PingTo`: `EstimatePingTimeFromLocalHost`) and drops those over `MatchRules.MAX_PING` (200 ms), keeping the fullest-first order (`MatchRules.ByDistance`). A lobby with no tag (an older build) stays. When every lobby found is far (quiet hours), it takes them anyway, nearest first, so a search never finds nothing because of distance.

### End-of-match awards

- Each player gets an award card over their score at the results (`docs/superpowers/specs/2026-10-24-awards-design.md`). The host counts what the game raises (`FeatSync`: deliveries, steals, robberies, falls) and who holds the golden order in the golden round (`MatchAwards`, `MatchStats`), and picks the awards as the results start (`AwardRules`).
- A client's player's fall reaches the host when they ask where to rise (`OnlineRespawns`), so it counts there. A client counts nothing itself.
- The host sends the picked awards once (`AwardBoard`, `OnlineAwards` → `OnlineMatch.ShareAwards`); clients keep the last ones (`AwardSync.Last`) for their results screen.
- The same message carries where each seat's money came from (`MoneyTally` on the host, counted from `MoneySync`: deliveries, steals, golden, mode; four amounts a seat, each up to 65,535), which the results cards list. A client counts nothing.
- First-time hints (`Hints`) are each machine's own: nothing is sent. A client's bump hint comes from its own `BumpReporter`, since the host raises `FeatSync.Bumped` only on its own machine.
- `OnlineAwardsNetworkTests` (port 7833): the host's awards reach the other machine as picked.

### Highlight reel

- The host picks and films the main round's reel after its time is up, then shares the list once (`ReelList`, `HighlightSync` → `OnlineHighlights` → `OnlineMatch.ShareReel`) before playing it. A client keeps it only if `NetChecks.Sane(ReelList)` passes, and plays it while the main round (state `Begin`) is up, from where the list's `StartAt` (server time) puts it: `HighlightReel.StartClock`. A list that arrives after the reel is over plays nothing.
- A client's reel opens its own skip vote without deciding it: the votes go to the host over the cutscene skip's relay. The host waits only on its own reel; a client's reel ends with the scene when the host loads the next.
- The host does not wait for any client. Every machine plays its own recording of the round, so no frames travel: only the list does.
- `HighlightMessagesNetworkTests` (port 7835): the list reaches a client whole, a list with a NaN is dropped, a client never sends, and `OnlineHighlights` carries the host's shared list to a client's arrival.

### Cutscene skip

- Every player holds A to vote to skip a cutscene (`docs/controls.md`). The host holds the vote: `CutsceneSkip` runs `SkipVote` there and calls `CutsceneManager.Skip()` once everyone still in has voted. Its next state ends the cutscene on every client, as the developer skip always did.
- A client's player's vote goes to the host (`SkipSync` → `OnlineCutsceneSkip` → `OnlineMatch.SendSkipVote`) and counts only for the sender's own seat. The host shares the count (`SkipBoard`, `ShareSkipBoard`). A machine that leaves stops counting.
- `OnlineCutsceneSkipNetworkTests` (port 7832): a vote for another seat refused, a client's own counted and its count shown, and the host skipping once when everyone has voted.

### Rematch

- The results screen's rematch vote (`docs/controls.md`) is the host's: `ResultsVote` runs `RematchVote` there.
- **Votes:** a client's player's vote (or taking it back) goes to the host (`RematchSync` → `OnlineRematch` → `OnlineMatch.SendVote`). It counts only for the sender's own seat (`OnlineSession.Owns`).
- **The board:** the host shows every machine the seats still in, the votes, the seconds left and the outcome (`RematchBoard`, `OnlineMatch.ShareBoard`), on each change and every second.
- **Back to lobby:**
  - On a client: it leaves the session. The host drops it from the vote, as any machine that leaves.
  - On the host (or the host running out of time): everyone goes back to Dispatch. The host can't leave alone.
- **The rematch:** the host tells every client first (`RequestRematch`: the next match starts fresh and skips its tutorial, `MatchReset.ForRematch`), then the match loads on every machine as any other. A machine taken out (no vote when time ran out) is disconnected: "Taken out of the rematch." It isn't banned (`OnlineSession.SendAway`, not `Kick`): it can join the host's lobby again.
- **No tutorial:** the opening cutscene still hands over to the Tutorial state (it unfreezes the scooters and hands over the driving controls and engines), which goes straight on to the first wave (`GameManager`). The players start in the city, on the respawn point nearest their lane (`SpawnManager.PlacePlayersAtStart`).
- **The new-match reset** (`GameManager.OnNewMatch`) runs on the menus' Menu and PlayerSelect states and on a rematch. Online the menu opens on PlayerSelect, so scores, boost and the compass reset there too.
- `OnlineRematchNetworkTests` (port 7831): hosting, a client's vote for another seat refused, its own counted and shown back, the rematch reaching it and starting with no tutorial; the host's Back to lobby taking everyone back; a client that doesn't vote disconnected. Joining, this machine's vote reaching the host and the host's rematch skipping the tutorial here.

## Two editors on one computer (ParrelSync)

- **ParrelSync → Clones Manager → Create new clone** (once). The clone shares this project's Assets and ProjectSettings. Unity imports the project the first time the clone opens, which takes a while.
- **Open in New Editor**.
- Press Play in both editors (from `SplashScreen`, as usual). Press A on a controller in each: each editor needs its player 1.
  - A controller only drives the editor that has focus, so click into an editor before pressing buttons.
- Editor 1: **Tools → Dead on Arrival → Online → Host**. It goes into player select. The Console shows `Online: hosting version …`.
  - **Host** and **Join** stay greyed out until the title screen is up: the game joins a session through managers that load with it.
- Editor 2: **Tools → Dead on Arrival → Online → Join This Computer**.
  - Editor 2's player moves to the second podium, in the second company's colours.
  - Each editor shows the other's scooter.
  - Editor 1 shows `Online: player 1 joined (2 in)`.
- **Two players in one editor (Phase 3J, only with `OnlineRules.OnePlayerPerMachine` set to `false`):** in editor 2's player select, press A on a second controller (F1 adds a test pad). It joins, and a moment later sits in the third seat, with its own view; editor 1 shows its scooter on the third podium. B on that second player gives the seat back in both editors.
- Change colour or hat in one editor and watch the other.
- Ready up in both. After the countdown both show the loading screen, and the game appears in both at once: the host waits for the other editor.
  - The opening cutscene plays in each, then the first wave starts with both players in the city (no tutorial online).
  - Drive in one editor and watch the other: the scooter moves there, boosting and drifting.
  - Pick up and deliver orders in either editor: both show them on the scooter that holds them, with the same scores.
  - Boost into the other editor's scooter: steals and clashes show in both. Drive both into the water at one spot: they rise on different points.
  - Boost next to the other editor's scooter: it hears you. Drive one scooter into the water: the other editor sees its wisp, then its gravestone, and it rises from it.
  - Pause in one editor: the other drives on, and the paused one shows a hint about Main Menu.
- Pause in editor 1 and pick **Main Menu**: both go back to player select, still in the session. In editor 2 (a client), **Main Menu** leaves the session.
- Mid-match, stop Play in editor 1: editor 2 goes back to the title screen and says "The host left the match.". It does the same from the opening cutscene (paused or not) and from the loading screen.
- **Leave** ends a session. When the host leaves, editor 2 shows `Online: session ended: The host left the match.`
- Each editor's Console has an `Online: the Game scene was ready here after …` line for each match load.
- Only change files in the original editor: clones share them.

## Two PCs over Steam

- Two PCs, each running Steam, signed in to two accounts that are friends. An account can't join itself, so one PC can't test Steam.
- A build on each, with a copy of `steam_appid.txt` next to the `.exe`. Start the game on both before inviting (the test App ID: Known limits).
- PC 1: Online Play → Dispatch, then Y opens Steam's invite window: invite the friend. Before the Online Play entry is in the scene: Play → player select, then Y.
- PC 2: accept the invite (or pick "Join Game" on PC 1's player in the friends list). It lands in PC 1's player select, in the second seat.
- Ready up on both: the match starts. After it, both are back in player select.
- PC 1: B. PC 2 shows "The host left the match." and stays in player select.

## Bad connection

- **Tools → Dead on Arrival → Online → Bad Connection (150 ms, 1% Loss)**: while ticked, the next Host or Join in that editor adds 150 ms of delay and 1% packet loss (Unity Transport's own simulator; editor only). The tick lasts until the editor closes.
- For builds, use a tool like *clumsy* (Windows).

## Safety

What stops a modified game from harming other players (strangers connecting, IP addresses, floods, nonsense values) is in `docs/online-safety.md` (Phase 4C).

## Known limits

- **Direct joins only** (the editor and LAN tests): a player whose build has a different Netcode setup (tick rate, network prefabs…) is dropped by Netcode before the version check, and sees "Couldn't reach the host." Over Steam the lobby's build tag tells builds apart first: a lobby of another build is left, with a message.
- Hosting fails if another program uses port 7777.
- Direct joins give up after 10 seconds.
- On one computer, when one side closes (or both close at once), Unity Transport may log `All socket receive requests were marked as failed…` as an error in the other editor: Windows reporting the closed port. The session was ending anyway.
- **On a client, a steal or clash takes effect a round trip after the bump**, because the host decides it. If the victim started boosting less than a round trip before the bump, the host may call it a steal where a local match would call a clash.
- A client whose player falls in the water rises a round trip later than offline: it waits, for at most 2 s, for the host's respawn point.
- Another machine's scooter can be bumped during the last 0.7 s of its rise from its grave: its collider comes back when its rider shows.
- **A bump pushes the other player a round trip after it:** it goes through the host. The bumper bounces off at once, as before.
- **A machine the host takes back to the menu while its game scene is still coming up may stay in the game scene** (a slow PC; found in Phase 5A, older than it). The match states don't show there any more, but the menu load can stop. Leaving and joining again gets it back. See the handoff's deferred minors.
- **A pickup shows once the host has seen the scooter in the light:** on a client, about a round trip after it drove in.
- A cutout's order reaches a client's scooter about a round trip after its barrier opens.
- **Other machines' scooters play one-shots only:** no engine, brake or drift-spark sounds. Their horns don't glow with their boost gauge; they flash when it's full.
- Another player's one-shot plays here about a round trip after it played there: it goes through the host.
- The pause menu has no "End match" row (its rows are hand-lettered art). The host's "Main Menu" ends the match for everyone.
- A client whose own connection drops is told "The host left the match." too: Netcode gives no reason either way.
- A machine that crashes or loses its connection is noticed after the timeout: 90 s in the editor (direct sessions), Steam's own over Steam.
- An empty seat says "press A to join" on every machine: pressing A there joins this machine's player select, and they sit down a round trip later (on the host, at once).
- **Nobody joins mid-match.** A machine's extra players sit down only while the host is in the menus.
- **A machine with more players than seats left** gets in with the seats there are; its other players are told "That match is full." and leave player select.
- When the host leaves, clients see "The host left the match." and stay in player select with their own player, not ready: no countdown starts, and a running one stops. They ready up again to start one.
- **No cap on seats per machine:** a modified game could take every free seat with players who never ready, holding up the match. Lobbies are friends-only, so it's left as is.
- **Friends only:** no public lobbies or lobby list yet. Friends join through Steam's invites and "Join Game".
- A Steam account can't join itself, so two editors on one computer play over the Online menu (by IP address), not Steam.
- Until the game has its own App ID, it runs as Valve's test app (480): an invite accepted with the game closed starts Spacewar. Start the game first. A build also needs a copy of `steam_appid.txt` next to its `.exe`.
- Online Play on the title screen needs its art in the scene (`EDITOR-TODO.md` section 1). Until then the title screen has 4 entries, and Y in player select is the way in.
