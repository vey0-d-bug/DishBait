# Big Falls river

The water of the Big Falls map (Humber River, Newfoundland): the ground, the current at low, normal and high river, and one object that the drawn water, the fly line and the salmon all ask. Code in `Assets/_Project/Scripts/Water` (`RiverField`, `RiverWater`, `RiverGpu`), tools in `Tools/water`.

Nothing here has run in Unity yet. It is compiled and checked outside Unity only.

## The ground

`Tools/water/bigfalls.py` makes it: a height every 25 cm over 256 x 256 m, and what the bottom is made of. The falls have their real size, [about 3 m high and 87 m wide](https://www.gov.nl.ca/tcar/parks/p-sm/). Pool, gravel bar, ledge, boulder, tail and ladder follow the drawing in the map plan and are not surveyed.

- x runs east and z upstream. The falls stand near z = 46, the tail near z = -50.
- y = 0 is the pool's level at 70 m3/s. The river above is about 3.2 m higher.
- The ladder is five steps of about 0.66 m on the east bank, x 44.5 to 49.5, z 34 to 53.

## The current

1. **Seen from above** (`Rapids.cs`): depth and speed of the whole river on half-metre cells, with the sloping surface, the drop and the ladder. The pool's level comes out of this; it isn't put in.
2. **The falling water** (`FallsBake.Curtain`): how much leaves the lip in every half metre, how fast, and where it lands.
3. **The pool in 3D** (`Pool.cs`): cells of 0.5 x 0.25 x 0.5 m. The falls plunge in and drag air down, the bubbles lift the water again, and big eddies are followed one by one. Averaged over three minutes. Water under 30 cm deep, such as the flooded ledge and the edges, is only one or two of these cells high and keeps the current of step 1.
4. **One file** (`FallsBake.Join`): ten layers between bed and surface for every half metre, at 40, 70 and 100 m3/s.

`Tools/water/bigfalls.sh` does all of it and then runs the checks.

The reef's lattice tool wasn't used for the pool, because it needs a level lid and one direction of flow. The new solver lives beside it and shares its checks.

## How to use it

1. `RiverWater.Create(context, sky, bed, seed)` with `bigfalls.lvh` as the bed. It answers the same interfaces as `ReefWater`.
2. **Line and fish:** `IWaterField.Sample` for the current and `ISurfaceField.Sample(...).Height` for the surface. The surface is not at y = 0, so take the depth of a point from there.
3. **Picture:** `new RiverGpu(water)`, then `Upload()` once a frame. `LvnFlow(worldPos)` in the shaders then gives the same numbers as `Sample`, blended between cell middles. New names: `_LvnRiverSurface` with `_LvnRiverSurfaceMap`, and `_LvnFallStrips`.
4. **Falling water:** `RiverWater.Falling(point)` says whether a point is inside the curtain and how fast the water falls there. Draw the curtain from the same strips.
5. **Water level:** `State.Flow`, 40 to 100 m3/s. Rain raises it within an hour or so. The host sends `State` (16 bytes) and the guest calls `Restore`. `SetFlow` is for tests.

Between the worked-out levels the amount of water is blended, not the speed, so every flow in between is just as exact.

## Checked outside Unity

`water.dll falls-method` and `falls-check`, all passed:

| Check | Result |
|---|---|
| River crossing 13 lines from above the falls to the riffle, at 40, 50, 70, 85 and 100 m3/s | all within 0.55% of the inflow (the mark was 1%) |
| The picture's current against the line's and the fish's | no difference |
| Drop from surface to surface at normal water | 3.16 m |
| Pool level at 40, 70, 100 m3/s | -0.28, 0.00, 0.23 m |
| Down the ladder at 40, 70, 100 m3/s | 0.5, 0.9, 1.4 m3/s |
| Dam break, seen from above: depth and flow | 0.903 m for 0.889, 2.616 m3/s for 2.625 |
| Even slope: depth | 0.678 m for 0.677 |
| Water at rest | stays at rest |
| One question for the current | about 0.23 microseconds |

`falls-cube 8`, slack water behind a cube: 1.80 heights, measured 1.61 (see the limits).

## Known limits

- **The plunge isn't checked against a measurement.** Half-metre cells are wider than the sheet of water where it lands (about 10 cm), so the jet is blunter and slower than a real one. The air it drags down is set to the most that moving water can carry, 0.72 parts to one ([Bureau of Reclamation PAP-0488](https://www.usbr.gov/tsc/techreferences/hydraulics_lab/pubs/PAP/PAP-0488.pdf)). The bubbles' rise of 0.25 m/s is from the same paper.
- **Slack water behind a rock** depends on how the smallest eddies are mixed. Behind a cube it should be 1.61 heights long. It came out between 0.75 and 1.80 when that was varied. The usual textbook value was kept, which gives 1.80, so slack water here is probably a little too long. A finer cube was started but not finished.
- The current is an average plus a turbulent speed. Single eddies are not in the file.
- Standing waves and ripples are not in the surface height. The picture has to add them.
- River temperature, clarity, stain, and how fast rain raises the river are estimates.
- Roughness of the bed (stones of about 25 cm) is an estimate. It sets how deep the riffle runs.

## Needs a decision in the contracts

For the architecture thread. Until then the code works as described above.

1. `WaterColumnSample.Depth` counts from "mean water level", and readers use minus Depth as the height of the bed. On a river the level slopes. Here Depth stays minus the height of the bed, so it is negative above the falls, in the upper ladder and on dry ground above y = 0. Fish code that asks for a least depth will treat those places as land. Request: `SurfaceY` at the end of `WaterColumnSample`, written by water, read by tackle, fish and feel.
2. `_LvnRiverSurface`, `_LvnRiverSurfaceMap` and `_LvnFallStrips` as shared names, for the picture and the path tracer.
3. A question for falling water, `IFallingWater.Falling(point)`, so that a line or a leaping salmon in the curtain is pushed down. Today a line there would feel wind.

## Needs Unity

1. Compile, and run `RiverInUnityTests`.
2. Copy or build `Assets/StreamingAssets/World/bigfalls.lvh` (`python Tools/water/bigfalls.py <heights> <bottom>`, a few seconds).
3. Time `RiverGpu`. Filling the box took about 0.1 s on one worker thread in the cloud, each time the flow has changed by 0.5 m3/s.
