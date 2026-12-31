# The reef simulation in the game

`Scripts/Reef/ReefSim.cs` runs water, tackle, fish, landing net, sonar and feel on one clock. `Scripts/Client/ReefPlay.cs` connects it to the player. `Scripts/Reef/ReefAngler.cs` is the AI angler. **Not run in Unity yet.**

- **When it runs:** on the Jersey reef, in your own world, with nobody else in it, and with the drift outfit and a sinker. Otherwise the older fishing runs and the screen says why. `-oldreef` switches it off.
- **Controls:** left button drops the rig and winds (on the way down a click slows the drop and holding stops it; a drop that is never slowed can tangle the reel), right button raises the rod, Ctrl lowers it, hold F for the net (mouse moves it, left button lifts), R and Shift+R drag, Q reset, Y replay of the last cast.
- **One sea:** `DrawnSea` looks up the drawn water round every boat once a frame, and rod, line, net and fish use it. `ReefWater`'s own waves only count without a picture, as in tests, and for how the swell stirs the bottom. If the lookup fails, they take over by themselves. Before online play the drawn sea has to come from the module's waves, or share wind, clock and water quality: two PCs can differ by about 9 cm now.
- **Clarity:** `ReefHaze` takes the distance a diver sees from `ReefWater` (`WaterClarity.DiverSight`), so rain and storms make the water murkier. Without it, `ReefHaze.SeeFeet` holds.
- **Server:** it repeats what the player's PC reports ten times a second (`FishingSession.Repeat`) and books the catch (`LandElsewhere`).
- **Another kind of fish:** a `FishSpecies` with the number of its `SpeciesId` is enough. `ReefPlay.Stock` finds it by itself.

## How many fish

`ReefPlay.Crowd` holds the numbers: 440 fish, in circles. Flounder: 150 within 40 m of the middle of the wrecks (4, 14), four patches of 40 on the sand (radius 30 m, 65 m out, turned by the world's seed) and 40 spread over 130 m. Sea bass: 90 at the wrecks. Goal: a first tap within about a minute of a good drop, and a clearly slower pace elsewhere.

Measured outside Unity in three worlds of eight minutes each, 1.1 NTU, boats drifting 0.3 m/s, one AI angler per boat:

| Where | Waiting per tap | Tap within a minute | Within two |
| --- | --- | --- | --- |
| over the wrecks | 2 minutes | 30 to 57 % of the drops | 73 to 84 % |
| on the sand, 60 m out | 3 to 5 minutes near a patch, none in the world where every boat missed them | 27 to 50 % near a patch | 50 to 72 % |
| 100 m out | no tap in 24 minutes | 0 | 0 |

- With the old numbers (44 flounder in a 130 m circle and 48 sea bass) 17 rods got 5 to 15 bites in ten minutes.
- Twice the fish gives only about a quarter more taps. A flounder can't keep up with a bait that drifts and hops, and fish that were pricked stay wary.
- Four rods on one boat get fewer taps each than one: the fish go back and forth between neighbouring baits.

## Size and catch limits

- `Core/SizeLimits.cs` holds New Jersey's numbers for 2026, with the address of the page and the day it was read. Look them up again each season. The state's own PDF (dep.nj.gov) refuses to be read by a program, so the numbers come from eregulations.com.
- `FishRuler` turns metres into inches, down to the last full eighth. It knows no rules and no screen, so a weigh-in can use it too. `FishTape` draws it on the catch screen.
- The game has no date, so `JerseyLimits.GameDate` stands for June 15: 3 flounder of 18 inches, 10 sea bass of 12 1/2, 5 bluefish of any size, no limit for dogfish and skate.
- The PC of the player refuses to keep a fish outside the limits, and `WorldServer.ResolveCatch` checks again. AI anglers follow the same rule. What is kept counts for one day of the game's clock, and starts at zero with every launch.
- Everyone switches the limits on or off for themselves in the boat menu (O).

## Outboards

- `Core/Outboards.cs` lists the pairs. The choice is saved in the profile, and friends see it on your boat.
- To bring in NAMIRO: put `Outboard2.fbx` and `BoatEngine2_BaseColor.png`, `_Normal.png` and `_Mask.png` into `GeneratedRaw/items/Outboard2` and build. `ItemForge.Outboard2` checks names and pivots. Never put these files into the repository. Until then the menu says "Not in this build yet".
- `BoatDrive.Fit` hangs the pair on the transom. It stays out of memory until somebody has picked it.

## Known gaps

- Not measured: 17 rods (limit 1.5 ms on average, 4 ms at worst), the sonar on the graphics card (2.5 ms), the net model.
- Not run in Unity yet: boat menu, ruler, change of outboards.
- To look at: hands on the raised and lowered rod, which way a hooked fish bends, net against hull, sonar screens on the console.
- Online play with the new rods is the next step.
