# Build report

29 December 2026. Every number here was measured on the PC below.

## PC

| Part | |
|---|---|
| Processor | AMD Ryzen 7 9800X3D |
| Memory | 61.4 GB usable |
| Graphics card | NVIDIA GeForce RTX 5090, 32 GB, driver 621.47 |
| System | Windows 11 Pro, build 26320 |
| Engine | Unity 7000.0.0b2, HDRP 17.7, DirectX 12 |
| Modelling | Blender 5.2.3 |

## Build

| Check | Result |
|---|---|
| Compile errors | 0 |
| Player build | Succeeded, 6,684 MB |
| Scene and prefab check | 13,466 objects in 7 scenes: no missing scripts, prefabs, meshes or materials, and no broken shaders |
| EditMode tests | 64 of 64 passed. One of them needed its wait corrected and was run again by itself |
| PlayMode tests, two clients and a server | 4 of 4 passed |
| Menu test, real keys and clicks | 50 of 50 passed |

## Measured in the simulation

| What | Result |
|---|---|
| Hooked 2.4 kg summer flounder, 150 s of fighting | Fastest tail beat 3.0 per second, was 7.0. Hardest jolt 0.7 g, was 5.6 g on heavier tackle. Resting 27% of the time, was 2% |
| Boat in a storm sea, 18 m/s of wind | Hardest kick 0.17 g, was 2.36 g |
| Jersey Shore reef | Wrecks in 77 to 78 ft, deepest point 120 ft |
| Drift rig, 6 oz | On the bottom in 81 ft after 11 s, and it stayed there while the boat drifted 27 m |

## Motion as drawn on screen

How much the speed of a thing jumps from one picture to the next, at about 98 frames per second. Zero is perfectly smooth.

| What | Before | After |
|---|---|---|
| Rig sinking to 73 ft | 4.84 m/s | 0.00 m/s |
| Place of a hooked flounder | 1.96 m/s | 0.01 m/s |
| Heading of a hooked flounder | 92 degrees/s | 1.9 degrees/s |

The game drew things 85 ms in the past but kept only the last two updates, which covered about 33 ms, so everything in the water and on it moved in steps.

## Frame rates at 2560 x 1440

Ray tracing was on, and each view was measured after it settled. Repeat runs differ by a few frames per second.

| View | DLSS off, now | DLSS off, night build | DLSS on, night build |
|---|---|---|---|
| Alpine lake | 60 | 46 | 58 |
| First-person casting | 59 | 47 | 61 |
| Underwater bite | 70 | 53 | 63 |
| Marina | 49 | 38 | 44 |
| Tackle bench | 76 | 64 | not measured |
| Storm at sea | 70 | 54 | 72 |
| Trophy catch on the river | 27 | 28 | 36 |
| Lake with gauges | 72 | 57 | 72 |
| Jersey Shore, on deck | 69 | 57 | 64 |
| Subway car reef | 73 | 54 | 66 |
| Jersey drift rod in hand | 74 | not measured | not measured |

The gain comes from refreshing the sun's shadow maps in turns. DLSS has not been measured again since.

At 3840 x 2160 without DLSS, most views run at 30 to 47 fps, and the trophy view at 10 fps.

## What takes the time

GPU time per frame on the river, the slowest place, before those changes:

| Work | Milliseconds |
|---|---|
| Compute: denoising, fog, clouds, depth of field | 15 to 18 |
| Drawing objects | 14 to 16 |
| Shadow maps | 7.5 |
| Tracing rays | 7 |
| Ray-tracing structures | 2.4 |

## Known problems

- The river trophy view runs at 27 fps and the marina at 49 fps at 1440p without DLSS.
- The pictures do not reach the target of 8.5 out of 10 against the references. They score 5.6 to 6.4; see [VISUAL_AUDIT.md](VISUAL_AUDIT.md).
- Ripples close to the camera can break into a jagged zigzag.
- A little sea foam can show on the deck in the fjord storm.
- The sound mix is not finished, so the game starts muted.
- The boats' motion passes its tests, but nobody has confirmed yet that it feels right.
- Only the rainbow trout and the summer flounder have moving eyes, jaws and gills.
- Only this PC has been tested.
