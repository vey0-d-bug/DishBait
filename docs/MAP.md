# The map: Barnegat Inlet, New Jersey, at real size

The Jersey sector is the real place: Barnegat Light Reef, 3.1 nautical miles of open water, Barnegat Inlet with its jetties and lighthouse, the end of Long Beach Island with its houses, Island Beach and a piece of Barnegat Bay. One metre in the game is one metre there.

**Not yet compiled or seen in Unity.** It was checked with the compiler against stand-ins for Unity, with the tests of the water and the sea floor, and in Blender.

## Where things are

`x` runs east, `z` north, `y = 0` is mean sea level. The point 0, 0 is the middle of the ten wrecks: UTM 18N (NAD83) 583370 east, 4401190 north. `Tools/blender/barnegat.py` converts.

| Map | Size | Step | File in `StreamingAssets/World` |
|---|---|---|---|
| Whole place | 10 x 10 km, west edge -8000, south edge -5200 | 4 m | `jersey_coast.lvh` |
| Reef | 2.4 x 2.4 km | 1.5 m | `jersey.lvh` |
| Sand round the wrecks | 200 x 200 m | fine | `jersey_sand.lvh` |

`Bathymetry.HeightAt` uses the finest one that covers the point and blends at the edges.

## What is real, and what was changed for the game

| Real | Changed |
|---|---|
| Shape of the sea floor and the land, from surveys | The bottom of the inlet and the way out is at least 10 ft deep, so that no boat gets stuck |
| Places of the tanks, army vehicles, boats, reef balls and piles, from New Jersey's own list of the reef | The ten subway cars and the locomotive in the middle. The real cars lie on Garden State North, 8 miles south |
| Lighthouse, jetties, 26 buoys, streets and rows of houses | The houses are four models in 1,268 places, not portraits of real ones |
| Speed of the current in the inlet and which way it runs | Small ripples, hollows and shells, which no survey shows |

## Sources, all in the public domain

- Depths: NOAA National Bathymetric Source (BlueTopo), 4 m. The inlet has surveys up to 2026, the reef one from 2005.
- Land: USGS lidar of 2018, New Jersey south, 1 m.
- Buoys: NOAA's electronic chart. The Coast Guard moves them when the sand moves.
- Sunken things: New Jersey Department of Environmental Protection, chart and list of Barnegat Light Reef. Only the positions are used.

## Files

| What | Where |
|---|---|
| The survey, packed small | `Tools/blender/barnegat.bin`, made by `barnegat_make.py` |
| Shape of the ground, tiles, cover of the land | `barnegat.py`, `seabed.py`, `terrain.py` |
| Sunken things: list, solid boxes and models | `sunken.py`. Run it alone after a change: it writes `Scripts/Core/Sunken.g.cs` |
| Houses, dunes, jetties, lighthouse, buoys, shrubs | `coast.py` |
| Current | `Tools/water/make.sh`. Rerun it after any change of the ground or the ten wrecks |

After a change run `seabed_check.py` and the check at the end of `Tools/water/make.sh`.
