# LeviathanOutboard

The sound of two 4.6 litre V8 four-stroke outboards, simulated while the game runs. No recordings.

The cylinders, valves, pipes and starter are [Firing Order](https://github.com/Meenic/firing-order) by Meenic, commit `c189b53d1b9233995d2063c26bb8c08523a5f02b`, MIT license (`LICENSE-firing-order.txt`). `firing-order.cpp` is unchanged, so a newer one can take its place. **The game must ship that license text.**

Ours, in `outboard.h`:

- The engine's numbers. 4.6 litres and V8 come from Mercury's page of its 250 to 300 hp outboards. Bore and stroke, idle at 620 rpm, 5983 rpm flat out, gear 1.85:1, firing order, pipe lengths and the propeller are our estimates.
- The propeller. The faster the boat, the less its blades bite, so the engine is held back at the start and runs free on the plane. When a wave lifts the propeller out of the water, the engine races.
- The way to the ear. The exhaust leaves through the hub under water, with a small relief hole above it. Its gulps make bubbles that ring at the pitch of their size (3.26 / radius Hz). Air intake and moving parts sit under a cowling. At speed there is the wash of the propeller.

`plugin.cpp` runs both on a thread of its own and hands the sound over in a ring of samples. `bash build.sh` tests it and builds the DLL; `test out.wav` writes a trip.

Cost, measured on a 2.3 GHz cloud Xeon: 25 to 42% of one core for both engines together. The game's PC should need clearly less; that isn't measured. Switched off or muted, they need nothing.

Not done: the DLL has never been loaded, neither in Unity nor on Windows. The tests ran as a Linux program from the same source.
