# Reef water (workstream 01)

Everything about the Jersey reef's water in one module: tide, current, waves, warmth, light, scent, and the wrecks as solid shapes. Folder `Assets/_Project/Scripts/Water`, assembly `Leviathan.Water`. The flow tool and the checks are in `Tools/water` and run without Unity.

## What it does

| Part | How it works |
|---|---|
| Tide | Five real tide constituents. About 6.2 hours between slack waters, springs and neaps. |
| Current | Worked out ahead of time by `Tools/water`: a flat model of the whole 10 km map with the inlet, the jetties and the bay, then a 3D large-swirl simulation of the reef with every doorway of the wrecks. The game scales the flood or ebb result by the tide and wind of the moment. |
| Waves | Four sheets of 64 x 64 waves, half a kilometre down to 70 cm, that grow with wind and open water and break on the beach. The same seed gives the same waves on every PC. |
| Layers | A warm layer over cold water. Wind, sun and hours move it. Oxygen falls where the temperature does. |
| Light | Absorption and scattering for red, green and blue. Daylight is split into straight sun and sky (`SunShare`), for soft shadows under water. Sight through the surface bends and loses light as it should. |
| Scent | Up to 1,024 drifting puffs that hang together in strands. |
| Wrecks | One shape for touch, sight, scent and current, built with the measures of `Tools/blender/reef.py`. |

## How to join it

1. Make one `ReefWater` per world with `ReefWater.Create(context, sky, bed, seed)`, on the main thread. `sky` hands over `WorldClock.Seconds` and the sector's `WeatherState`. Every PC must use the same seed.
2. Hand it to the scheduler as an `ISimModule`. It asks for the Macro, Odor and Meso loops.
3. The same object is `IWaterField`, `IOpticalField`, `ISurfaceField`, `IOdorField`, `ISolidField` (`Solids`) and `IAcousticProxySource`.
4. The host sends `ReefWater.State` (a 36-byte record) to each player who joins, and about once a minute after that. The guest calls `Restore`. Tide and waves need no message, because they follow the shared clock.
5. In the client, make one `WaterGpu(water)`, call `Upload()` once a frame before drawing, and dispose it with the world. It fills `_LvnBedHeight`, `_LvnSubstrate`, `_LvnFlowFlood`, `_LvnFlowEbb` and the `LvnWater` constants. Nothing in it depends on the camera, so it works for any number of eyes.
6. `WaveField.CopyTile` hands out the wave sheets, so the drawn surface can be the same one the boats and fish feel. Until the drawn water uses them, the visible waves and `Sample` are different seas.

## Depth

Nothing here is tied to one depth. `ReefWater.Depth` is the average over the wrecks, taken from the seabed file, and waves, the pull of the bottom, scent and the flow tool all use it. The tide is given as its speed in 23.5 m of water and works out a little slower where it is shallower. After a change of the seabed, run `Tools/water/make.sh` again, and nothing else.

The warm layer does not get thinner over a shallower bottom, because wind and sun set it. Off Tuckerton the cold water reaches in to 12 m when the wind blows up the coast (Chant and others 2004, http://codar.com/images/about/2004Chant_JGR.pdf). So on a 50 ft bottom the wind of the last day or two decides how cold the flounder lie, and a storm mixes the water to the bottom. How far each wind moves the layer is an estimate that keeps it inside the 5 to 14 m measured off Tuckerton.

## Visibility

| At 50 ft, noon | Diver sees a wreck | Pale bait | Flounder sees a drifting squid strip | Light at the bottom |
|---|---|---|---|---|
| Dry weather, 0.8 NTU | 25 ft | 29 ft | 29 ft | 5,500 lux |
| Rainy day, 2.4 NTU | 10 ft | 10 ft | 9 ft | 460 lux |
| Hurricane, 5.5 NTU | 5 ft | 4 ft | 3 ft | 30 lux |

These are calculated, not seen on screen. Wrecks follow the published diver rule, 4.8 / (light lost per metre). Baits follow the shared light formulas, and for the flounder the fish module's own sight code. Divers Alert Network gives 15 to 20 ft as the New Jersey average (https://dan.org/alert-diver/article/new-jersey-the-underwater-garden-state/), so the game's normal day is a good day there. The number to change is `WaterLayers.DryNtu`; rain and storms add to it.

## What it replaces on the reef

- `WorldClock.TideAt` and `BoatDrift`'s tide input. The old tide peaks at 0.62 m/s, three to five times what is measured off New Jersey.
- `Hydrology`: temperature, oxygen, turbidity and `LightAt`.
- `OceanFft` as the source of wave height for the reef's boats.
- `Wrecks.Distance`. It turns its boxes about another point than the models, so it doesn't sit on the drawn steel.
- The light constant for fish in `App.cs`, and the absorption distances in `SectorRig` for the reef.

The other four places keep the old water for now.

## Checked outside Unity

`Tools/water/make.sh` builds the tool, works out the current and runs the checks. Run only the checks with `dotnet water.dll check <jersey.lvh> <Resources/Water>`.

- **Measured:** a mooring in 24 m of water off Tuckerton in July 2000 had 15 cm/s on average and 44 at most, 5 m down, and 12 to 26 degrees. https://digitalcommons.calpoly.edu/cgi/viewcontent.cgi?article=1143&context=bio_fac
- **Measured:** absorption of pure water, Pope and Fry 1997. https://omlc.org/spectra/water/data/pope97.txt
- **Estimated:** algae, river stain, scattering for each NTU, how fast silt settles, the oxygen deficit of the cold layer, and the summer swell.

## Cost, measured outside Unity on a cloud processor

| Work | Time |
|---|---|
| The module's own work with 1,024 puffs, per 60 Hz tick | 0.11 ms (limit 0.5) |
| One `Solids.Sample` | 0.4 microseconds inside a car, 0.6 among the wrecks, 0.03 far away |
| Three `Solids.Sample` 240 times a second for one hooked fish | about 0.4 ms a second, or 0.007 ms per 60 Hz tick |
| `IWaterField.Sample` for 2,300 fish at once | 0.46 ms |
| 100 sight lines | 0.34 ms |
| 112 hull points on the waves | 0.34 ms |

The steel is thin: car walls are 5.5 cm thick and the thinnest locomotive plate is 5 cm. `Solids` is exact at any thickness, but the way out flips at the middle of a plate, so something that moves more than half a plate in one step has to test the whole step.

## Known limits

- **The slack water behind wrecks is probably too long.** Behind a cube, water turns round for 1.61 cube heights in the lab. The tool gives 2.11 with 14 cells to the cube's height and 3.6 to 3.8 with 8. It closes in on the measurement with finer cells, but a 2.75 m car is only about 7 cells high in the 0.42 m map. A closed box six times as wide as high, like a car lying across the current, should give 4.4 heights by a wind tunnel formula (Fackrell and Pearce 1981, in https://www.cerc.co.uk/environmental-software/assets/data/doc_techspec/P16_01Y.pdf). The tool gives 7.2 with 6 cells to its height, 5.6 with 10 and 5.1 with 14. A map with 14 cells to a car needs about 5 hours on 4 cores (`make.sh <heights> 0.2`) and drops into the same file. The tool saves its state every 5 minutes. To go on after a stop, set `WATER_WORK` to the same folder each time. It needs about 5 GB of memory and 6 GB of disk.
- The current is an average plus a turbulent speed. Eddies that shed from a wreck are not followed one by one, except in how scent wanders.
- The baked box has cells of 1 x 0.5 x 1 m. A doorway is 1.28 m wide, so the jet through it is blurred.
- The map has to be baked again when the seabed or a wreck's place or shape changes.

## Needs Unity

1. Compile with the real `Unity.Mathematics`. Outside Unity it compiles against small stand-ins.
2. Run the EditMode tests in `Leviathan.Water.Tests`: loading, graphics card maps, time per tick on Unity's runtime.
3. Compare the sun's direction with `SectorRig` on the reef.
4. Look at `_LvnFlowFlood` and `_LvnBedHeight` in the frame debugger, and time a frame. The limit for water and scent is 1.5 ms on the graphics card and 0.5 ms on the processor.
