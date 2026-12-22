# Frame rate (Phase 4D)

The goal is 120 FPS, or as high as the game can go, with 1 to 4 split-screen players.
- **Code:** changes that cost nothing visible are done.
- **Editor:** the biggest remaining gains are asset and settings changes in the Unity editor. They're listed below in the order to try them, each measured on its own.
- **Art:** after those, what's left is art.

## Measuring

- **The overlay:** F6 shows the frame rate, frame time, the 1% low, the player count and the number of cameras rendering, in a box at the top left. It works in the editor and development builds (`PerfOverlay`).
- **The log line:** every build logs a line every 30 s, for example `Perf: 4 players, 118 fps average, 92 fps 1% low, 13 cameras`.
  - It goes to `Player.log`: `%USERPROFILE%\AppData\LocalLow\The Boo Crew\Dead on Arrival\`.
  - With the `-sessionlog` launch option it also goes to the session log.
- **A fair test:** a 4-player match.
  - In the editor or a development build, press F1 three times in player select.
  - Drive for a minute in the first wave, then read the last `Perf:` line.
  - Do it at High and at Medium (F4 cycles the quality level).
- **VSync:** VSync is on by default, so the frame rate stops at the monitor's refresh rate. 120 FPS needs a 120 Hz or faster monitor, or `vsync=0` in `settings.cfg` (`docs/controls.md`). The `Perf:` line shows the real frame rate either way.
- **Editor vs build:** the editor itself costs frames, so measure a build for the real number.

**Hitches (long single frames):** `bash tools/run-tests.sh HitchProbe` plays one player through a match (load, cutscene, tutorial, open map, first boost, the golden round) and writes the biggest timing markers of every frame over 100 ms to `Logs/hitches.txt`. It measures the editor: on 2026-10-08 it found the first boost's freeze was the editor compiling shader variants (gone once its shader cache was warm), and the long loading-screen freezes were a script or animator touching an asset while the next scene loaded in the background. Check a Development Build (F6, the Profiler) before fixing editor-only costs.

## Where it stands (21 December 2026)

Release build, 1920×1080, High, VSync off, on the main PC. The **main CPU thread** is the limit, not the graphics card.

| Players on one PC | FPS | 1% low |
|---|---|---|
| 1 | 221 | 125 |
| 2 | 131 | 59 |
| 3 | 89 | 49 |
| 4 | 77 | 39 |
| 4, all driven by the CPU driver's planner | 65–71 | 27–30 |

- **Before the fixes below,** 4 views ran at 51–54 FPS (planner on) with a 1% low of 1–16, and froze for up to a second when music started.
- 90 FPS is 11.1 ms a frame; 4 views take about 12.9. What's left is mostly drawing the town four times, in Unity's own code.
- Single runs differ by about 1 ms, as each match plays out differently.

**Tried and not worth it:**
- **Occlusion culling:** freshly baked, 0.6 ms a frame *slower* with 4 views, and 100–320 MB of data a scene.
- **DirectX 12:** 14.7–18.9 ms a frame, against 12.2–12.8 for DirectX 11.
- **The icon and HUD cameras' settings** (decals, shadows, a plainer renderer): nothing.

**Saves time but changes the look** (4 views): hiding props under 4 m far away 1.9 ms, all renderer features off 1.4, no shadows from small things 1.3, extra lights off 0.9, grass hidden 0.6.

**IL2CPP, used for Windows builds since 2026-12-21:** 4 players with the bots planning averaged 70 fps against 63 on Mono, and 1% lows 38 against 31 (6 pairs of 15 s runs, 1080p High, VSync off). About 1.5 ms a frame. Other programs, Blender among them, were using the graphics card on and off, so treat it as roughly 10%. The frozen scene was too noisy to use.

**Still to try, same look:** joining the 2,886 grass and 506 fence pieces into larger meshes (a guess of 0.5–1 ms).

## What the code does now

- **Props that stay put until kicked** (`Kickable`, 159 in the town) are locked and put to sleep. Locked bodies never fall asleep by themselves, so each cost physics time every step: 2.9 ms a step before, 0.07 after. Not kinematic: that stopped a scooter dead when it hit one.
- **Sounds** are loaded before a match (Preload Audio Data on every shipped clip; music Compressed In Memory). Before, a clip was unpacked the first time it played: 992 ms for the golden round's music. A new clip needs the same settings: `SoundLoadingTests` checks.
- **World icons** (`WorldIcons`): the arrows over rivals, the order packages and their prices are drawn by each view's HUD camera. A whole icon camera a player drew them before: 0.8 ms a frame with 4 views.
- **The backdrop** (`Black Camera`) is off while the players' views fill the screen (1, 2 or 4 players).
- **The compass's distances** are rewritten at most five times a second.

- **Cameras:**
  - Each player's view stops rendering while a full-screen camera covers it: the opening and golden cutscenes, and the results. Before, all four views rendered under the cutscene.
  - The player-select preview camera renders only in player select. Before, it also ran during each match's first seconds and the results.
  - Rule and code: `CameraBudget`, applied in `PlayerCameraResizer.LateUpdate`.
- **Quality levels** (`GraphicsQuality`, picked in Options or with F4) scale with the number of players on this machine:

  | | High | Medium | Low |
  |---|---|---|---|
  | Shadow distance | 150 m | 100 m | 60 m |
  | Shadow cascades | as authored (4) | 2 | 1 |
  | Main shadow map | as authored (4096); 2048 with 3–4 players | 2048 | 2048 |
  | Extra-light shadows | off (those lights are baked) | off | off |
  | SSAO | on | on with 1–2 players, off with 3–4 | off |
  | MSAA | as authored | up to 4× | off |
  | Render scale | 1 | 1 | 0.8 |

  Nothing goes above what the URP asset was authored with. In the editor, the asset and its renderers are put back when Play Mode ends.
- **Per-frame scripts:**
  - **Boosting** no longer starts a coroutine every frame (`FovHold`).
  - **The compass** sorts in place, moves an icon only when its order changes, and rewrites a distance only when it changes.
  - **Boost pads** stop allocating a materials array per pad per player per frame.
  - **Physics triggers:**
    - cutouts no longer throw and catch exceptions every physics step;
    - beacons no longer read object names every step.
  - **HUD writes:**
    - the timer and horn glow are written only when they change;
    - the scooter's drag and speed lines likewise.
  - **Pedestrians'** animators stop animating off-screen.
  - **Online:** other players' scooters are looked up once, not every frame.

- **Highlight reel recorder** (`HighlightDirector`, `ReelRecording`):
  - It samples each seat during the main round (from state `Begin`). The budget is a 12000-sample ring per seat (about 3 MB in all), and nothing is allocated per sample.
  - Checked by `HighlightDirectorTests.Sample_AllocatesNothing`.
  - Still to measure on the Steam Deck and in 4-player split-screen: see `EDITOR-TODO.md`.

## Editor changes, in order

Make one change, then measure again (a 4-player match, then the `Perf:` line). Each change is an asset or Player Settings edit. Check the look after each.

1. **Forward rendering for the players' views.**
   - In each of `Assets/Rendering/Player 1 - Main Renderer` to `Player 4 - Main Renderer`:
     - Rendering Path: Deferred → Forward;
     - Depth Priming Mode: Disabled.
   - In `Assets/Rendering/URP Asset`: Anti-aliasing (MSAA) 8× → 4×. Deferred never used MSAA; Forward does.
   - **Expected gain:** the largest single one, since each view now skips a G-buffer pass and a forced depth pass.
   - **Check:** the toon outlines, the phase effect and decals.
2. **SSAO's own cost.**
   - In each Main renderer's Screen Space Ambient Occlusion feature: Downsample on, Sample Count Low, Blur Quality Medium.
   - Remove the feature from the four `Player N - Phase Renderer` assets, where it only shows for a moment.
3. **Shadows in the URP asset:**
   - Max Distance 150;
   - Cascade Count 2;
   - Main Light Shadow Resolution 2048;
   - Additional Lights → Cast Shadows off.

   The code already does this at runtime; changing the asset makes it the authored look too.
4. **HDR.** In the URP asset, HDR off, if the bloom still looks right.
5. **One bloom.** The `Main Volume` profile has both Bloom and BenDayBloom. Keep the one the art wants, and turn the other off.
6. **Player Settings → Other Settings:**
   - **Scripting Backend:** IL2CPP, done for Windows (`PlatformBuilds`; leave Player Settings on Mono). Measured at about 10% more fps with 4 players (see above). The Windows module is installed on the main PC; a build from scratch took 14 minutes. The setting is shared by Windows, Mac and Linux, and Mac IL2CPP can only be built on a Mac, so `PlatformBuilds` picks it per platform. Still to try: Linux, once someone can play a build there. Never ship the `_BackUpThisFolder_ButDontShipItWithYourGame` folder.
   - **Graphics Jobs:** on. Test both settings; with 4 split-screen views it usually helps.
7. **Animator culling on the prefabs.** `Civilian` prefabs and `PlayerAvatar`: Culling Mode → Cull Update Transforms. The code sets this at runtime for pedestrians already.
8. **The `Driving Canvas` prefab:**
   - put the compass under its own nested Canvas, so its moving icons don't rebuild the whole HUD;
   - turn off Raycast Target on images and text nobody clicks.
9. **Static scenery.** Mark buildings and props that never move as Static, for batching. Leave occlusion culling alone: it was measured and it is slower (above).

## Art, after that

- LOD groups on heavy props: there are none today.
- The toon shader's options (halftone, hatching, rim): each adds per-pixel work on every view.
- `Models/Modular Kit/Market01.fbx` (15 MB): check its polygon count.
