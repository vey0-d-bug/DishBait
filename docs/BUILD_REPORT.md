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
| Player build | Succeeded, 6,580 MB |
| Scene and prefab check | 13,297 objects in 7 scenes: no missing scripts, prefabs, meshes or materials, and no broken shaders |
| EditMode tests | 57 of 57 passed |
| PlayMode tests, two clients and a server | 4 of 4 passed, on an earlier build the same night |
| Menu test, real keys and clicks | 31 of 31 passed |

## Frame rates at 2560 x 1440

Ray tracing was on, and each view was measured after it settled. Repeat runs differ by a few frames per second.

| View | DLSS off | DLSS on |
|---|---|---|
| Alpine lake | 46 | 58 |
| First-person casting | 47 | 61 |
| Underwater bite | 53 | 63 |
| Marina | 38 | 44 |
| Storm at sea | 54 | 72 |
| Trophy catch on the river | 28 | 36 |
| Lake with gauges | 57 | 72 |
| Jersey Shore, on deck | 57 | 64 |
| Subway car reef | 54 | 66 |

The workbench is left out. In that run it opened on the wrong scene, a fault that is now fixed. It measured 64 fps with DLSS off afterwards.

These runs came before two later changes. Refreshing the sun's shadow maps in turns took the reef from 60 to 71 fps and the trophy view from 32 to 34, both with DLSS off. A sharper trophy view then gave some of that speed back.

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

- The river and the marina run below 60 fps at 1440p, even with DLSS.
- The wrecks on the reef are dark. A brighter version is built but not yet checked on screen.
- A little sea foam can show on the deck in the fjord storm.
- The sound mix is not finished, so the game starts muted.
- The boats' motion passes its tests, but nobody has confirmed yet that it feels right.
- Only the rainbow trout and the summer flounder have moving eyes, jaws and gills.
- Only this PC has been tested.
