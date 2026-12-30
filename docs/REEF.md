# The reef simulation in the game

`Scripts/Reef/ReefSim.cs` runs water, tackle, fish, landing net, sonar and feel on one clock. `Scripts/Client/ReefPlay.cs` connects it to the player. `Scripts/Reef/ReefAngler.cs` is the AI angler. **Not run in Unity yet.**

- **When it runs:** on the Jersey reef, in your own world, with nobody else in it, and with the drift outfit and a sinker. Otherwise the older fishing runs and the screen says why. `-oldreef` switches it off.
- **Controls:** left button drops the rig and winds, right button raises the rod, Ctrl lowers it, hold F for the net (mouse moves it, left button lifts), R and Shift+R drag, Q reset, Y replay of the last cast.
- **Server:** it repeats what the player's PC reports ten times a second (`FishingSession.Repeat`) and books the catch (`LandElsewhere`).
- **Another kind of fish:** a `FishSpecies` with the number of its `SpeciesId` is enough. `ReefPlay.Stock` finds it by itself.

## Known gaps

- The drawn waves and the waves of `ReefWater` are two different seas, so line and net can meet the water a little above or below the picture.
- Black sea bass still use the older fish code, so the player can't catch one while the new simulation runs.
- Not measured: 17 rods (limit 1.5 ms on average, 4 ms at worst), the sonar on the graphics card (2.5 ms), the net model.
- To look at: hands on the raised and lowered rod, which way a hooked fish bends, net against hull, sonar screens on the console.
- Online play with the new rods is the next step.
