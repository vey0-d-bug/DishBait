# The bottom of the Jersey Shore reef

Does the sand off New Jersey really look so boring? Partly: divers call the open bottom ["flat, sandy and desertlike"](https://dan.org/alert-diver/article/new-jersey-the-underwater-garden-state/). But it isn't bare, and it isn't one yellow sheet of ripples. This is what we put there, why, and what else in the game notices.

**Nothing here has been compiled or seen in Unity yet.** The pictures are Blender renders of the game's own meshes and textures, with the light matched to the game's picture of the murky water. It was compared with 20 real photos of this coast's sea floor and changed after that, see [Compared with real photos](#compared-with-real-photos).

## Where things are

| What | Where |
|---|---|
| Shape, ripples, what lies where | `Tools/blender/seabed.py`. The one place that knows. Everything else asks it. |
| Four bottom textures, 8192 pixels, 3.2 to 4 m a tile | `Tools/blender/seasand.py` |
| 44 kinds of shells, animals and scrap, their two textures, and where each lies | `Tools/blender/shells.py` |
| Tiles, depth map, fine sand map, cover map | `Tools/blender/terrain.py` |
| Check of all of it | `python3 Tools/blender/seabed_check.py GeneratedRaw` |
| Bottom types and currents for the simulation | `Tools/water/make.sh`, results in `Resources/Water` |
| Material, tiles, scatter in the game | `MaterialForge.SeaFloor`, `MeshForge.Build`, `SceneForge.SeaFloor`, `TextureForge` (sets marked `Raw`) |

To build: `blender -b --factory-startup --python Tools/blender/build.py -- GeneratedRaw terrain seasand shells` (about 10 minutes, 5 GB of memory; `LVN_SECTORS=jersey` does only this place), then the normal game build. The big files stay out of the repository like all generated ones.

If you change the shape or `seabed.weights()`: run `seabed_check.py`, then `Tools/water/make.sh <jersey.lvh> 0.42`, 12 to 15 minutes. The current map in the repository belongs to this seabed.

## What is really down there

Everything is made by us. Reports and surveys were used to decide what, how much and what colour.

| Finding | Source | In the game |
|---|---|---|
| "Sand, light-gray to brownish-gray, predominantly medium- to fine-grained, with small amounts coarse sand and pea gravel." Shells "common to abundant", whole or broken. Silt dark gray. | [New Jersey Geological Survey, GMS 12-3](https://nj.gov/dep/njgs/pricelst/gmseries/gms12-3.pdf), 40 to 75 ft off Long Beach Island | Four bottoms: fine sand, coarse sand with pea gravel, broken shell, silt. The old sand was too yellow and nearly twice too bright. |
| Video over 62 lines of 250 m: sand 73 to 82%, gravel 4 to 18%, shell 4 to 11%, up to 43% in places | [Atlantic Shores towed video, 2024](https://www.boem.gov/sites/default/files/documents/renewable-energy/state-activities/2024-05-01_Appendix%20II-G3_Towed%20Video%20Report.pdf) | Whole reef 70% sand, 28% gravel and shell, 2% silt |
| Ripples or mounds, shell, sand dollars at half the stations and more | [2020 survey](https://tethys.pnnl.gov/sites/default/files/publications/Appendix_II-G2_2020_Benthic_Assessment_Report.pdf) | Ripples everywhere, never repeating, shell in their troughs |
| Ripples of 30 cm to 1.5 m, 15% as high as long when fresh, 5 to 10% when old | [Traykovski 2007, 11 m deep off Little Egg Inlet](https://data-ww3.ifremer.fr/BIB/Traykovsky_JGR2007.pdf) | 52 cm apart on fine sand, 82 cm on coarse, up to 9 and 13 cm high |
| Coarse bands 30 to 50 cm lower than the sand beside them, one sharp edge | [sorted bedforms](https://core.ac.uk/download/4166329.pdf) | The same, 30 cm lower |
| Hollows 0.5 to 1 m deep round sunken subway cars, wider on one side, with coarse, shelly floors | [Redbird reef thesis](https://scholars.unh.edu/cgi/viewcontent.cgi?article=2006&context=thesis) | A hollow round every wreck, deepest where it lies broadside to the swell |
| Per 3,500 m of video: 225 skate egg cases, 190 sea robins, 22 hermit crabs, 21 sand collars, 17 moon snails, 8 sea stars. Sand dollars in beds. Burrowing anemones by the hundred in some places. | Atlantic Shores video, above | The same numbers for each square metre, more by the wrecks. **Sea robins, the most common fish there, are still missing in the game.** |
| Horseshoe crabs: 31,219 in trawls from 5 to 27 m, spring to fall | [Able and others 2019](https://eaglehill.us/NENAonline/articles/NENA-26-2/14-Able.shtml), [Botton and Haskin 1984](https://spo.nmfs.noaa.gov/sites/default/files/pdf-content/fish-bull/botton_0.pdf) | 37 on the whole reef |
| Ripples 8 to 15 cm apart with a crisp edge on one side, sand a quarter to a third as bright as the white shells on it and nearly grey, gravel grey and angular, old shells stained, half-buried and often full of sand, dark clumps of worm tubes at one site | [USGS sea floor photos, October 2018](https://doi.org/10.5066/P9C3J33K), Little Egg Inlet and off southern Long Beach Island, public domain, 20 of them; what the camera sees is 0.5 to 1.25 m wide ([notes on the photos](https://cmgds.marine.usgs.gov/catalog/whcmsc/SB_data_release/DR_P9C3J33K/2018-049-FA_photos_meta.faq.html)) | The small ripples in the sand texture, all four colours, the stones, the shells and two kinds of tube clumps |
| Knobbed whelk, the state shell, 5 to 9 inches | [Barnegat Bay Partnership](https://barnegatbaypartnership.org/species/knobbed-whelk/) | Shells and egg strings, a few by each wreck. How many is my guess. |
| Flounder match sand and gravel in brightness and colour | [study of flatfish camouflage](https://pmc.ncbi.nlm.nih.gov/articles/PMC5383827/) | See below |

No weeds and no boulders: the surveys found plants at 4 of 121 stations. The 446 the game used to scatter there are gone.

## Compared with real photos

The first version was laid beside 20 public photos that the US Geological Survey took in October 2018 off Little Egg Inlet and southern Long Beach Island (looking only: nothing of them is in the game). What held up: the kinds of bottom, the bare open sand, the spacing of the small ripples, shells and dark fluff in the troughs. What was wrong and is fixed:

| | First version | Photos | Now |
|---|---|---|---|
| Ripples | soft and lumpy | like frozen waves: hollow troughs, steepest at a crisp edge, dark fluff just before it, forks and low bridges | the same, 10.5 cm apart and 1 to 1.6 cm high |
| Sand | a little too yellow | nearly grey | a quarter less yellow |
| Gravel | orange, round, all one size | grey and brown, angular, 2 mm to 3 cm, half sunk in gritty sand, filmed with it | the same |
| Shells | clean, white, on top of the sand | stained, filmed with silt, half-buried, many lying open and full of sand | the same |
| Life | | clumps of soft worm tubes, 10 to 20 cm, in patches at one site | two kinds, in patches |

## Shape

- The ground under all this is now the real one, see [MAP.md](MAP.md). Depth is 49.5 to 54.5 ft within 130 m of the middle, and the wrecks rest where `seabed_check.py` lists them.
- New in the 1.5 m depth map (`jersey.lvh`): the hollows and banks round the wrecks, the coarse bands, low storm hummocks.
- New beside it: `jersey_sand.lvh`, the 200 m square with the wrecks at 10 cm, ripples and ray pits included. `Bathymetry.Load` finds it by itself, `Bathymetry.SandAt` reads it. 99% of the drawn sand is within 13 mm of it up close.
- Drawn as 256 tiles of 12.5 m. By the wrecks a point every 5 cm, further out every 10. Three or four versions each for distance, with a skirt that closes the cracks between them.

## Material

HDRP LayeredLit with four layers and height-based blending. Shell and gravel stick out of the sand, sand fills the gaps between them. The cover map has a pixel every 2.4 cm, so dark fluff and shell bits lie in the troughs of the ripples. Average colours, linear: fine sand .206 .189 .151, coarse .196 .174 .138, shell .246 .224 .180, silt .112 .101 .077 (`seasand.MEAN`).

New materials should get the mark for DLSS 5 like the others (`NeuralMaskClass`, class FoliageTerrain, as on the reef). I found no code for that mark in this branch.

## Things on the bottom

75,543 pieces: surf clams whole, broken and lying open full of sand, razor clams, mussels, slipper shells, sand dollars alive and dead, moon snails and their sand collars, whelks and their egg strings, hermit, rock, spider and horseshoe crabs, sea stars, skate egg cases, tube worms alone and in dark clumps, burrowing anemones, hydroids and rusted scrap. Each lies tilted with the ripple under it. They are instanced, with a simpler version beyond 2.5 m. Pale shells are drawn to 14 m, dark things as big as a hand to 12, small animals to 10 (`SceneForge.Reach`): with 25 ft of sight nothing shows beyond that. From the boat none is drawn.

Horseshoe crabs plough along at 3.5 cm/s, hermit crabs scurry, moon snails glide. Each walks a circle of its own with rests in between, worked out from the simulation's clock alone (`InstancedScatter.Pose`), so it costs no traffic and every PC sees the same. They keep clear of the wrecks. The other animals sit still.

Ray tracing doesn't see instanced things, so they are missing in reflections, and in the path tracer until it learns to read `InstancedScatter`.

## What changes for the fish, the tackle and the sonar

The simulation used to know 98% sand. Now, within 100 m: 70% sand, 28% gravel (coarse sand and shell count as gravel), 2% silt, mostly behind the wrecks.

| Who | What is different now | To do |
|---|---|---|
| Fish: where they lie | Flounder rate sand and gravel alike and silt lower (`FishModule`, the rating of resting places), so they avoid the slack mud behind wrecks. The hollows are 0.5 to 0.8 m deep. | Look at where they settle |
| Fish: what they see | `Senses.BottomColour` still has the old, brighter sand (.32 .27 .20). A bait shows against that colour. Real averages now: sand .206 .189 .151, gravel .213 .191 .152, silt .112 .101 .077. Not changed here, because the bites are tuned on it. | Change the three numbers and rerun the bite tests |
| Fish: resting height | They lie on the drawn sand, no longer up to 10 cm above or in it | Nothing |
| Sinker and bait | Rest on the drawn sand, slide down real ripples, and a trough no longer hides a bait from a fish through the 1.5 m map | Feel the drift once: ripples up to 9 cm high every half metre knock a dragged sinker more than the old smooth map did |
| Rod and rumble | `BottomFeel`, `TouchReader.Feel`: gravel under the sinker is now common, silt sometimes. Drifting, the bottom type changes about every 20 m | Check that gravel isn't too loud now that there is so much of it |
| Sonar | Same depths. Shows the hollows, the low coarse bands with a harder echo (`SeaSound`: gravel 3.7, silt 2.1), and soft patches behind wrecks. It reads the 1.5 m map, so no ripples. Its 24 tests pass, and a drift over the new reef shows the hollow beside a car. | Nothing |
| Currents | Worked out again for the new shape, all water checks pass | Nothing |
| Flounder's looks | On the bottom a flounder tilts with the ripple under it, and its skin slowly takes on the colour of the ground (`FishView.OnTheSand`). Only the picture changes. ItemForge measures how light the upper side of body and fins is painted and writes it on the two materials (tag `LvnPaint`); without the tag the game assumes .197 .139 .077, which is right for the body only. | A new skin or a new kind of material has to go through `ItemForge.UpperPaint` too |
| Light at the bottom | HDRP filters all light by depth alike, so the sun stayed warm at 50 ft while the scattered daylight was teal: reddish and teal sides on every ripple. On this reef both now have one colour from 6 m down (`SectorRig.SunHue`, `ReefLight`). `-oldreeflight` shows the old light. | `ReefLight` is the one number for how red or green the bottom looks |
| Path tracer | 256 tiles with distance versions, the flounder's tint is the base colour of materials each fish owns, instanced things aren't in its world | Decide with that thread |

## Cost

Not measured on the card. Worked out from the files: about 1.5 GB of textures on the card (the old bottom: about 0.3) and 0.55 GB of tiles. Around the camera: about 370 draw calls (440 at most) for about 2,200 things (4,600 at most) with 1 to 2.2 million triangles, and about 1 million triangles of sand. If it turns out too much: `LodDistance` and `Reach` in `SceneForge` first, then the first two cuts of the tiles in `MeshForge`. Not the textures.

## Checked, outside Unity

- `seabed_check.py`: depths, resting heights of the ten wrecks, shares of the bottoms, colours of the textures, files against the code, everything on the sand within 3 cm of it.
- `Tools/water`: all checks pass on the new seabed, with the fine sand loaded.
- `Tools/sonar`: all 24 tests pass, and its picture of a drift over the new reef comes out right: silt shows as darker patches, and the hollow beside a car is there.
- `Tools/fightbench`: 64 casts on each bottom with the same dice. New bottom: 57 bites, 39 flounder hooked. Old: 63 bites, 37 hooked. No real difference in fish hooked per cast; the few bites less may be chance (p = .06). 20 whole fights on each: 17 landed and 3 never hooked on the new, 19 and 1 on the old. These ran before the last change of colours, which the fish don't read.
- C#: all changed files parse, and every changed method compiles against stand-ins for Unity's classes. `Bathymetry` and `ReefWater` compile and run for real in `Tools/water` and `Tools/fightbench`.

## Limits

- Detail ends 100 m from the middle. Beyond that the same textures lie on a smooth floor without ripples in the mesh or things on it.
- Rock crabs, spider crabs and sea stars don't move, because their legs can't.
- The 20 photos come from the same coast, not from a reef, and show no wrecks and no sand dollars. Colours in them were measured against white shells, because a lamp and green water tint everything.
