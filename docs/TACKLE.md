# Rod, reel, line and rig (workstream 02 of ADR-001)

Branch `rods-on-threads`: `leader-on-steel` (on `reef-join` 7f1f94c) with rods shared out over several threads. It replaces `tackle-threads`. Contracts version 4. Nothing in the game calls it yet: the joining steps are below.
Checked outside Unity only. **It has not been compiled in Unity or with the real Burst compiler.**

## What it does

One bottom rig on a conventional reel, for drift fishing in 20 to 40 m: rod, reel, braid, three-way swivel, sinker on a short dropper, bait on a leader. Everything comes from forces: how deep the rod bends, how the current bows the line, when the drag slips, when the sinker holds bottom, when something breaks.

| File in `Scripts/Tackle/` | Holds |
|---|---|
| `TackleModule.cs` | The way in. All rods of this PC, the loops, and what other workstreams read. |
| `TackleSim.cs` | One rod: hands, reel, snags, wear, breaking, tangles, sounds, readouts. |
| `SpoolHand.cs` | The player's hand on the free spool: slows or stops a drop, and notices the bottom in time or late. |
| `TackleCore.cs` | The solver. Burst code, no managed memory. |
| `RodCrew.cs` | A few threads that share out the rods of one step. |
| `TackleSpecs.cs` | Rod, reel, line, rig and what each kind of bottom does. |

## How the solver works

- Rod, line, rig and spool are solved together as one system, 240 times a second (BDF2 in time, Newton's method for the forces). The source document proposed XPBD, which repeats small corrections until it is nearly right. This uses the same springs but solves them directly, because a stiff braid on a light rig needs too many repeats.
- The rod is a chain of stiff pieces with the bending stiffness of a tapered carbon tube. It has no twist, and the rings sit on the blank instead of above it.
- The line stretches and never pushes. Pieces are added and removed at the tip. Water pushes across the line (White's formula for a cylinder) and rubs along it.
- The bottom is a stiff, damped surface with friction that holds until it slips. Friction uses the load of the step before, 4 ms back. Load and friction of the same step feed each other, and on a rocking boat that made the solver hunt. Small bumps and crevices come from a fixed pattern of the place, the same on every PC. No dice are rolled while fishing.
- Wreck plates are 5 cm thick, so every piece of line looks for the spot where it comes closest to steel (`TackleSim.Closest`), and an edge pushes the line straight across itself. Each piece has one such spot at a time.
- Close to steel, line that moves more than 2 mm is looked up again at every step (`Follow`), not 60 times a second. A leader behind a running fish moves 4 cm in a 60th. A piece that does get inside is lifted out to the side it came from and asked again there, because inside a corner or a plate the nearest way out flips. If a new look finds it deeper than the last one, that depth is not pushed out like a spring; the surface eases back at 0.7 m/s (`Meet`). Near a joint of two pieces the push stands halfway between them (`Bend`), as with a real line running round a corner. Before this, line sank up to 6 cm into steel and was thrown out again, with false jolts of over 100 N.
- `Follow` asks `ITackleContext.Solids` from inside a step, on the thread that solves the rod. The shapes must not change during a step.
- Teeth: `TackleModule.Teeth(anglerId, work)` takes the newton-metres of a hooked fish's teeth sliding over the leader since the last call. They cut the piece at the hook in proportion to its area and by its material (`LineSpec.ToothWork`): 15 N m for fluorocarbon of 0.5 mm, 60 for 1 mm, about 680 for wire of 0.33 mm. The line parts when what is left can't hold the pull, or when it is cut through, with `RigLost` as usual. `TackleSim.Bitten` shows how far it is. `LineSpec.WireLeader` is ready to use; nothing in the game offers it yet.
- The first 0.03 % of stretch in the line builds up gently, as strands bed in, instead of switching from slack to taut.
- AI anglers use the same physics with fewer pieces (`light: true`), at the same 240 steps a second. At 60 steps they failed on a rocking boat. The ADR planned separate simple formulas for them; one solver means one set of rules, and 16 of them are cheap enough.

## Joining it to the game

Do this after the water. The fish workstream follows.

1. Contracts version 4 is in. `TackleModule` reads the wrecks from `ctx.Solids` and writes `SpoolRpm`, `LooseTurns` and `TangleTurns` every micro step.
2. The three files in `Assets/_Project/Shaders/Contracts/` have no `.meta` files on this branch, because other branches copy the same files and the ids would clash. Let Unity make them once.
3. Build an `ITackleContext`, make one `TackleModule` per PC, and call `Step` for `Micro` (240 Hz), `Meso` (60 Hz), `Odor` and `Frame`. In a tick, run `Meso` before that tick's four `Micro` steps: it samples the water and closes the average of the steps before.
4. `Equip` the local player with `TackleSetup.JerseyDrift(ounces)`. On the host, `Equip` the AI anglers with `light: true`. `Equip` is refused while the rig is out.
5. Fill `AnglerControlInput` from the body and controls:
   - `RodButt` is the end of the handle, and the rod points along the rotation's forward axis. Velocities are world space, m/s and rad/s.
   - `CrankRpm`: about 420 for the fast reel of the normal view, which is at least 4 m/s in today's game (380 was measured at 3.6 m/s), and about 70 for the realistic pace in Lure Cam (0.76 m/s). This is the speed without load. Under a fish, the hand and the drag limit it.
   - `FreeSpool` 1 lets the rig go and counts a cast. 0 puts the reel in gear.
   - `BrakeDial`: `Setup.Rig.BrakeDial`, 0.3 for 6 oz and more, less for a lighter lead. A fixed 0.3 keeps a 2 oz jig hanging in mid-water. At 0 the spool overruns and tangles unless the thumb holds it.
6. Q (reset line) calls `ResetLine()`. A landed fish calls `Landed()`. Both close the cast.
7. Drawing: `WriteLine` gives the points from the hook up to the reel, and then the sinker's dropper. Between two points of opacity 0 nothing is drawn. `WriteInstances` gives three objects per rod: sinker, swivel, hook. The blank comes from `TackleSim.WriteRod`. No camera is assumed anywhere, so both eyes of a headset can use the same points.
8. Switches for the menu: `TackleAssist.NoTangles` (off, so tangles are on) and `TackleAssist.KeepBottom` (on). `KeepBottom` gives line when the sinker lifts off, up to 1.6 times the depth, as the game does today.

## Jersey drift baits

`Baits.cs` holds soft plastics (4 and 5 in swimming mullet, 4 and 5 in jerk shad, 6 in grub, four colors), natural baits (squid strip, spearing, live killie) and two lead heads (bucktail, ball jighead). `TackleSetup.JerseyJig(head, soft, natural)` ties a head to 1.2 m of 14 kg fluorocarbon. `RigSpec.Put(null, soft, natural)` puts the same baits on the hook of the three-way rig.

- No fish knows a bait by name. A bait is size, density, reflectance, shine, scent, feel and how its tail beats, and the fish code reads the sum of what hangs on the hook.
- On a jig the lead is a point of mass at the hook node. The soft bait is the piece behind it. A natural bait is a body of its own on the two nodes that the sinker uses on the three-way rig. `TackleCore.cs` is unchanged.
- The head tilts by a balance of torques: line at the eye on top, weight, water. So it looks up when it is lifted and dives when it is let down.
- A curled tail beats at about 0.25 times speed over sweep once water passes it. The jerk shad's straight tail only quivers.
- A live killie swims in bursts, tires and dies. Nothing about it is random. Its electric field (about 60 nA m, dead bait 0) waits for `ElectricDipoleNAm` in contracts version 8.
- `KeepBottom` waits 2.5 s with a jig instead of 0.4 s and stops at the touch. Otherwise it gave line at every stroke and the jig never left the sand.
- `DropBack` lets the rig down by itself after a lost bite. With a sinker it does so as soon as the hands are still, with a jig only after 2.5 s of still hands off the bottom, so it never opens the spool between two strokes. Raising the rod during that drop puts the reel back in gear.
- Drawing: `TackleSim.Look()`, used by `Client/BaitView.cs`. Models come in through `DriftBaits` in `Editor/ItemForge.cs`. A bait or head without a model is not sold, lent or given to an AI angler (`TackleCatalog.Offered`).
- Fall in still water with the brake nearly off: bucktail with a mullet 0.71 m/s at 1 oz, 1.30 at 3 oz, 1.77 at 6 oz.
- Flounder in the test, 40 a rig, each starting 1.5 m away, 60 s: five dressed jigs, worked up and down, 79 of 200; one of them held still 13 of 40, and the same one worked 13; bare lead 0 of 80; a live killie on the three-way rig held still 5 of 40, a spearing 1, the rig as sold 5. From 3.5 m away, three dressed jigs, 60 fish each: worked 82 of 180, held still 36. So a still jig catches what lies beside it, and working it brings fish from farther away. Until the hook was drawn into the mouth instead of jumping there, a jerk ripped most jigs out in the moment of the bite: 42 of 200 worked, 0 of 40 held still (docs/FISH_SENSES.md, "Jigs").
- [E]: weight and density of the plastics, scent strength and duration (nothing published was found beyond a maker's claim), colors as reflectance, the killie's speed and stamina, hook sizes, and how long a fish holds scented plastic (5 s, was 2).

### Old code this replaces

- `Core/VerletLine.cs`: all of it.
- `Core/Tackle.cs`: `RodFlex`, `BottomRig`, and the parts of `GearStats` about stiffness, breaking and drag. The gear lists stay; `TackleSetup` needs one builder from a `Loadout`, for which only the Jersey outfit exists now.
- `Core/FishingSession.cs`: line length, tension, drag, sinking and drifting of the rig, snags, wear, the rod curve, and the line part of the fight. Hook-set chance and the fish's side go to workstream 03.
- `Client/TackleView.cs`: only where its rod curve and line points come from.
- `CastBallistics` stays. Casting is not in Milestone 1 here, so lakes and other reels keep the old path until it is.

## Several players

Built in `ReefShare`, see `REEF.md`, "Friends on one reef". The steps as they were planned; where the two differ, `REEF.md` holds:

1. Each PC runs the rods whose `AnglerSeat.Player` is its own `Session.LocalPlayer`. `TackleModule` already skips the rest. AI anglers belong to player 0, the host.
2. An angler's PC sends the host its `LureTelemetryState` and, when it changes, its `RigDescriptor`. The host's free fish sense and judge that bait like any other.
3. When a fish first mouths a bait, the host packs it with `IFishHandover` and stops running it. The angler's PC unpacks it and offers it through `TryGetHookedFish`. From then on fish and line meet 240 times a second on one PC, so delay never reaches the line.
4. During the fight that PC sends `HookedFishForceBridge` (`TryGetFight`) and the fish's position for the others to draw. The angler's own view never waits for the network.
5. The end:
   - Spat out or broken off: the PC packs the fish and hands it back to the host with its tiredness and memory.
   - Landed: the PC reports it, the host checks and confirms, then `Landed()`.
   - Reset, or the line is lost: `CastOpen` becomes 0. The fish side reads that, or a new `CastId`, as "off" and hands the fish back. Until it does, `TackleSim` ignores the old fish, so the next cast can't be pinned to its mouth.
   - The angler disconnects: the host puts the fish back from the last position it was sent.
   - The world is swapped: `Session.WorldNumber` changes. The module clears everything, cast count included, and packets that carry the old number are dropped.
6. The host trusts the angler's PC about its own fight. That suits friends. Open matchmaking would need checks.

Other players' rods are still drawn by the existing `TackleView`. `AnglerPose` is relative to the angler's body in `AnglerSeat`, not in world space. The seat is in the space of the boat, so it takes both, plus `CopyBoats` (new in version 4) and `SpaceFormulas`, to reach world space. This workstream doesn't use it yet.

**The bite on a long bait.** A mouth closes on the middle of the bait, so the hook of a jig can still be 5 to 7 cm away. `TackleSim` draws it in at 0.5 m/s (an estimate). It starts again for every fish, also when a second one takes the bait in the same moment. The fish always gets the pull that is really in the leader; only the small work of moving the hook those few centimetres is charged to nobody. Test: `AHookBesideTheMouthIsDrawnInWithoutAJerk`.

**The drop and the spool.** For the player, `SpoolHand` splits the usual brake: the knob is almost open and the thumb rests on the spool, together as strong as the knob alone, so the rig falls as fast as before. A click on the way down slows the drop for 0.4 s and a press of 0.35 s stops it and puts the reel in gear. Whoever did either stops the spool at the touch. After a drop from the rod that nobody slowed, the hand comes 0.7 s late, and until then only the loose knob holds the spool. It turns on, and more than six loose turns knot, as before. No dice: weight and speed decide. In 9 drops each (12, 15 and 18 m, waves of 0, 0.2 and 0.4 m) a 6 oz sinker tangled in 6, 8 and 12 oz in all 9, and 4 oz and the jigs in none. With one click none tangled. AI anglers don't use it and drop as before. The delays, the split and the strength of the press are estimates. For the drawn hand: `ReefPlay.FreeSpool` (the lever), `ReefPlay.Thumb`, `TackleSim.SpoolRpm`, `LooseTurns`, `TangleTurns`. Tests: `SpoolHandTests`.

## What was checked

30 checks (44 cases), run on .NET outside Unity with the real `Unity.Mathematics` source. All pass.

| Check | Result |
|---|---|
| Rod bend against beam theory | within 0.4 % |
| Swing of a loaded rod | 1.867 a second, theory 1.866 |
| Line in a current against a cable solved separately | pull within about 1 %, shape within 2.7 cm over 31 m |
| Four times smaller steps | sinker lands less than 1 cm away |
| Rig at rest | moves 0.00 mm |
| Steady fish | pull changes at most 0.3 mN from one 60th to the next |
| Whipping, jigging, heaving boat | 1,920 ticks, none unsolved |
| Boat rocking 0.35 m every 3 s and 0.8 m every 6 s, on sand, gravel and steel, full and light rods | 57,600 steps, none unsolved, at most 15 rounds, 3 to 4.5 on average |
| Line dragged over a 5.5 cm wall | on the wall for 2,141 ticks at most; never more than 2.3 mm in the steel, full or light rod |
| A 1 kg fish tearing round a steel edge at 2.4 m/s, 12 fights | peaks 59 N on average, 124 N at most, no leader lost |
| Lead that holds bottom | 4 oz at 0.9 knots, 6 oz at 1.7, 20 oz at 2.5 |
| Rod held too high | breaks at 73 N at 80 degrees, 143 N at 20 degrees |
| Wreck | 5 of 8 drifts caught, all 5 came free by pulling back from the other side |

Also tried, not in the test suite: 28 drifts of 170 s over the wrecks of `WreckShapes` from the branch `reef-water` (20ec8ce), on a flat bottom 30 m down, with a current of a quarter knot and a rocking boat. None of 1.1 million steps was unsolved. The rig never entered steel. Line was more than 4 mm inside steel in at most 0.3 % of a drift's ticks. The current was even everywhere; the reef's own current map and seabed were not used.

Repeated on 2026-12-30 after the change at steel: again none of 1.1 million steps unsolved, and line at most 6 mm inside steel (29 mm before). One drift parted its line, after sawing on a wreck at 30 N for 45 s. Without the change the same rig jammed at the same spot 15 s later and wore at about the same rate.

The fast leader was also tried in 96 fights, with the peaks compared to a leader of 16 pieces instead of 4:

| | Average peak | Hardest | Over 100 N | Leaders lost |
|---|---|---|---|---|
| Before | 111 N | 232 N | 50 | 19 |
| Now | 66 N | 154 N | 8 | 0 |
| Now, 16 pieces | 66 N | 121 N | 4 | 0 |

What is left is the real jerk of a fish that runs out of leader. Fast pulls over 120 N are still a little more common than with the finer leader.

Time for each 60 Hz tick, without Burst, on a shared cloud processor that varies by about half from run to run:

| Case, 40 m deep | Average | 99 % | Worst |
|---|---|---|---|
| Full rod, still boat | 0.5 ms | 0.8 ms | 1.5 ms |
| Full rod, boat rocking 0.35 m every 3 s, on sand, gravel and steel | 1.0 to 1.6 ms | 1.6 to 3.1 ms | 4.7 ms |
| Full rod and 16 AI rods on gravel, same rocking | 4.8 to 6.8 ms | 6.4 to 9.2 ms | 17 ms |

The budget is 1.5 ms on average and 4 ms at worst, for the last row, with Burst on the RTX 5090 PC. On one thread Burst would have to make it 3 to 5 times faster, which is not proven, so this branch can use several.

## Rods on several threads

`new TackleModule(context, helperThreads: 3)` shares the rods out. 0, the default, does everything on the calling thread. `Step` still returns only when every rod is done, so nothing changes for the caller. Three rules keep it safe:

1. Hands and fish come first, one rod after another on the calling thread (`TackleSim.Begin`). A hooked fish belongs to another module and posts events of its own.
2. Then the rods are solved side by side (`Solve`). A rod touches nothing but itself. Sounds, touch and `Raised` events wait in a queue inside the rod.
3. Then the queues are emptied on the calling thread (`Finish`), always in the same order.

So event sinks and handlers of `Raised` need no locks. A handler now runs after its step is finished instead of in the middle of it. Asking the water stays on the calling thread, because the water module keeps shared scratch space. Looking for steel is shared out, which `ISolidField` allows.

A test plays 40 seconds with nine rods, fish, a reset and a steel wall, with and without helpers: every position, sound and event is the same to the last bit.

Full rod and 16 AI rods on gravel, rocking boat, without Burst, on a shared 4-core cloud machine. Milliseconds for each 60 Hz tick, four kinds of load, two runs of 5 s each, 2026-12-30:

| Helpers | Average | 99 % | Worst |
|---|---|---|---|
| 0 | 3.9 to 4.3 | 5.4 to 7.5 | 12.1 |
| 1 | 1.8 to 2.9 | 2.3 to 4.3 | 5.9 |
| 2 | 1.3 to 1.9 | 1.6 to 2.9 | 3.3 |
| 3 | 1.2 to 1.6 | 1.6 to 2.5 | 3.6 |

With three helpers every core of that machine is taken, so anything else that runs makes a step wait. An earlier run had single ticks of 12 ms that looked like that. The gaming PC has eight cores that the game shares too: measure two and three helpers there.

To switch it on: in the constructor of `Reef/ReefSim.cs`, write `new TackleModule(this, 3)` instead of `new TackleModule(this)`. `ReefSim.Dispose` already ends the helpers.

In Unity: call `Dispose` when the world or play mode ends, or the helpers stay. The very first step always runs on the calling thread, so that Burst sets up its direct calls there.

## Estimates, not measurements

These have no source I could check. They are set so that the result is plausible, and are the first to tune:

- the strain at which the blank breaks (0.9 %) and its damping (4 %, hands included)
- how often steel and stone catch a rig, and how hard they hold it
- how much work teeth need to cut a leader. No measurement was found. Rusty steel needs about 30 times as much as the 15 N m set for teeth.
- wear per rub of each kind of bottom, and the loudness of knocks
- the size of bumps on the bottom. Sand ripples are 1.2 cm high. They were 0.4 cm until sand and silt turned out to feel the same at the tip. Now the pull trembles 5.5 mN over sand, 4.3 over silt and 67 over gravel, so sand and silt are still close.
- friction in the rings, the strength of thumb and hand, the brake knob, six loose turns before a tangle and 2.5 turns a second to pick it out
- how fast a bait loses its scent

## To check in Unity

1. It compiles with contracts version 4, both assemblies resolve, and the `.meta` files import without id clashes.
2. Burst compiles `TackleCore.Step` and `Accept`, and calls them directly instead of falling back to managed code (Burst Inspector).
3. The EditMode tests in `Tests/EditMode/Tackle` pass, with Burst on and off. Burst may round differently, so a limit that only just passes here could fail there.
4. Time with Burst on the RTX 5090 PC: full rod plus 16 AI rods in 40 m on a rocking boat, at most 1.5 ms on average and 4 ms at worst.
5. In the game: no shake of rod, line or rig at rest, the drop, the first touch, a snag on the subway cars, a fish on the drag, Q, and both reel speeds.

## Not in this version

Casting, lures and flies, several hooks, rod twist, line that tangles with other lines or with the boat's hull, and lines crossing between anglers.
