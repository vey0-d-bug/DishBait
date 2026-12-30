# Bottom sonar

Workstream 04 of ADR-001, Milestone 1: two pictures looking down from the player's boat, a cone (`Chirp2D`) and a thin fan (`DownScan`).

## How a ping works

1. `SonarModule` keeps the shapes near the beam, whatever they are, and reads the shared water at 64 depths.
2. `Sonar.compute` sends 8192 rays through the beam. They meet the depth map, wreck models, ellipsoids and boxes.
3. Small and soft bodies get 128 rays of their own. A gas bubble adds one clean echo.
4. Echoes are added up as waves by the time they took. Then come distance, loss in the water, the water's own echo and noise.
5. The unit finds the bottom from that sound, and the picture is coloured.

Arches, shadows, hard and soft bottom, speckle and the thermocline all follow from this. None is drawn.

It can't cheat: `IElectronicsContext` holds no fish, lure or trace, a proxy only says shape, material and bubble size, and the shader defines `LVN_ELECTRONICS`.

## What is real and what is an estimate

| Part | Source |
|---|---|
| Speed of sound | Mackenzie 1981 |
| Loss in sea water | Francois and Garrison 1982 |
| Beam width | Size of the transducer face: 11° cone at 200 kHz, 2° by 51° fan at 455 kHz |
| Echo of a hard ball or bubble | Radius squared over four; the tests hold this within 1 dB |
| Hardness of bottom types | Typical textbook values |
| Roughness of bottom types, echo of plankton, thermocline and bubbles | Our estimates, in `SeaSound.cs`, to be tuned by eye |

A 38 cm black sea bass comes out at about -36 dB and a 45 cm flounder at about -49 dB. **A flounder lying on the sand does not show**: its echo is inside the bottom's. That is also so on a real boat.

## Joining it to the game

1. `var sonar = new SonarModule(context, boats, sonarCompute)`. `context` is `IElectronicsContext`. `boats` is one small interface that answers a boat's `BoatState`. Dispose it at the end.
2. Register the models once: `sonar.Shapes.Register(ProxyShape.Locomotive, points, triangles)`, and the three cars. Give only the `ReefIron` or `ReefSteel` submesh, not the growth. The meshes must be readable. This runs in the background.
3. Call `sonar.Step(SimLoops.Sonar, time, dt)` 30 times a second, on the main thread, never on a server.
4. Water supplies `_LvnBedHeight`, `_LvnSubstrate` and the `LvnWater` buffer as global shader values. The sonar waits for the maps and says so once in the log.
5. Boat: `SonarScreen.AddTo(boat, id, sonar, material)`. The material is an `HDRP/Unlit` one with an emissive map set, emission about 220 like `ScreenGlow`, and mask class `ExcludeMfdHud`.
6. HUD: put a `SonarPanel` where `Hud.SonarView` is and call `Tick(sonar)`. The depth is in the picture.
7. Settings to start with: `AutoTune = 1`, `Stabilised = 1`, `FrequencyKHz = 200`, `RangeM = 0`. By hand: `Gain` 0.5, `ColorGain` 0.5, `TimeVaryingGain` 1, `NoiseRejection` 0.3.

It replaces `Sonar`, `SonarEcho` and `Ecosystem.QuerySonar` in `Core/Fish.cs`, the sonar block in `App.cs`, `Hud.SonarView` with its depth and thermocline labels, and the test `SonarFindsOnlyFishInsideTheSlice`.

## To check in Unity

- Everything compiles in Unity 7, and `Leviathan.Tests.Electronics` passes on the graphics card. So far it was compiled against the Unity 2021.3 libraries.
- Compute shaders see the global maps and the `LvnWater` buffer.
- GPU time per ping. The limit is 2.5 ms. **Not measured yet.**
- Both screens sit right on the console, are the right way up and readable by day and night, and the colours match the HUD.
- The path tracer shows the emissive picture.
- No Burst is used: the processor only sorts shapes, about 20 times a second.

## Not in Milestone 1

Live forward, side and perspective views, false echoes (`GhostReject` does nothing yet), Spot-Lock, charts, battery, and a key that zooms the boat screen. The bottom has no layers under the surface, and thin steel lets no sound through.
