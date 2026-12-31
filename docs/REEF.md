# The reef simulation in the game

`Scripts/Reef/ReefSim.cs` runs water, tackle, fish, landing net, sonar and feel on one clock. `Scripts/Client/ReefPlay.cs` connects it to the player. `Scripts/Reef/ReefAngler.cs` is the AI angler. **Not run in Unity yet.**

- **When it runs:** on the Jersey reef, in your own world, with nobody else in it, and with the drift outfit and a sinker. Otherwise the older fishing runs and the screen says why. `-oldreef` switches it off.
- **Controls:** left button drops the rig and winds (on the way down a click slows the drop and holding stops it; a drop that is never slowed can tangle the reel), right button raises the rod, Ctrl lowers it, hold F for the net (mouse moves it, left button lifts), R and Shift+R drag, Q reset, Y replay of the last cast.
- **One sea:** `DrawnSea` looks up the drawn water round every boat once a frame, and rod, line, net and fish use it. `ReefWater`'s own waves only count without a picture, as in tests, and for how the swell stirs the bottom. If the lookup fails, they take over by themselves. Before online play the drawn sea has to come from the module's waves, or share wind, clock and water quality: two PCs can differ by about 9 cm now.
- **Clarity:** `ReefHaze` takes the distance a diver sees from `ReefWater` (`WaterClarity.DiverSight`), so rain and storms make the water murkier. Without it, `ReefHaze.SeeFeet` holds.
- **Server:** it repeats what the player's PC reports ten times a second (`FishingSession.Repeat`) and books the catch (`LandElsewhere`).
- **Another kind of fish:** a `FishSpecies` with the number of its `SpeciesId` is enough. `ReefPlay.Stock` finds it by itself.

## How many fish

`ReefCrowd` holds the numbers: 440 fish, in circles. Flounder: 150 within 40 m of the middle of the wrecks (4, 14), four patches of 40 on the sand (radius 30 m, 65 m out, turned by the world's seed) and 40 spread over 130 m. Sea bass: 90 at the wrecks. Goal: a first tap within about a minute of a good drop, and a clearly slower pace elsewhere.

Measured with `Tools/bites` on fresh seeds, clear day, 0.8 NTU, one rod. Before = 2026-12-30, after = 2026-12-31:

| Where the bait goes down | Drops | Tap within a minute, before | after | Half have one by, before | after |
| --- | --- | --- | --- | --- | --- |
| 2 to 8 m from a wreck | 40 | 65 % | 90 % | 27 s | 21 s |
| where the player's boat starts | 40 | 15 % | 40 % | 88 s | 71 s |
| on a patch of flounder on the sand | 16 | 38 % | 75 % | 81 s | 24 s |
| 45 m from the middle | 16 | 31 % | 75 % | 77 s | 35 s |
| on the sand between two patches | 16 | 6 % | 25 % | 151 s | 119 s |
| 100 m out | 16 | 0 | 0 | not within 180 s | not within 180 s |

On the Barnegat map, with the same numbers and 20 drops each: by a wreck 55 % before and 80 % after, half by 45 s and 26 s; where the boat starts 25 % and 60 %, 98 s and 33 s. When that branch joins, `ReefPlay.Crowd` conflicts in one place: keep the short version that calls `ReefCrowd.Of` and give it `stocked` in place of `new float2(4, 14)`.

What made the difference: most flounder that swam up to the bait left again. Between two lifts the bait lay still, and the fish judged only that moment. Now a fish keeps in mind for about 12 s that the bait it watches moved, and judges its speed over about a second (`Mind.LifeSeconds`, `PaceSeconds`, `FishCore.BaitLife`, `BaitPace`). The leader also puts a flounder off half as much (`LineShy` 0.5). The share within a minute by a wreck while tuning: 63 % at first and 63 % with the memory alone (16 drops), 69 % with the leader alone and 84 % with both (32 drops). 1.7 times the flounder, faster flounder and wider comfort in cold water gave 63 to 69 %, so none of that changed. A bait that never moves still gets nothing in the plain test (`AFishRemembersThatTheBaitMoved`): 0 of 24, 16 when it hops every 6 s, 1 when it hops every 30 s.

Older notes:

- With the old numbers (44 flounder in a 130 m circle and 48 sea bass) 17 rods got 5 to 15 bites in ten minutes.
- Twice the fish gives only about a quarter more taps. Fish that were pricked stay wary.
- Four rods on one boat get fewer taps each than one: the fish go back and forth between neighbouring baits.

## Known gaps

- Not measured: 17 rods (limit 1.5 ms on average, 4 ms at worst), the sonar on the graphics card (2.5 ms), the net model.
- To look at: hands on the raised and lowered rod, which way a hooked fish bends, net against hull, sonar screens on the console.
- Online play with the new rods is the next step.
