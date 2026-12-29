# Rod, reel, line and rig (workstream 02 of ADR-001)

Branch `tackle-physics`, on `player-body` with `vr-groundwork` merged in. Contracts version 3. Nothing in the game calls it yet: the joining steps are below.
Checked outside Unity only. **It has not been compiled in Unity or with the real Burst compiler.**

## What it does

One bottom rig on a conventional reel, for drift fishing in 20 to 40 m: rod, reel, braid, three-way swivel, sinker on a short dropper, bait on a leader. Everything comes from forces: how deep the rod bends, how the current bows the line, when the drag slips, when the sinker holds bottom, when something breaks.

| File in `Scripts/Tackle/` | Holds |
|---|---|
| `TackleModule.cs` | The way in. All rods of this PC, the loops, and what other workstreams read. |
| `TackleSim.cs` | One rod: hands, reel, snags, wear, breaking, tangles, sounds, readouts. |
| `TackleCore.cs` | The solver. Burst code, no managed memory. |
| `TackleSpecs.cs` | Rod, reel, line, rig and what each kind of bottom does. |
| `SolidFieldStandIn.cs` | `ISolidField` and `SolidSample` exactly as planned for contracts version 4. Delete it when that version is copied in. |

## How the solver works

- Rod, line, rig and spool are solved together as one system, 240 times a second (BDF2 in time, Newton's method for the forces). The source document proposed XPBD, which repeats small corrections until it is nearly right. This uses the same springs but solves them directly, because a stiff braid on a light rig needs too many repeats.
- The rod is a chain of stiff pieces with the bending stiffness of a tapered carbon tube. It has no twist, and the rings sit on the blank instead of above it.
- The line stretches and never pushes. Pieces are added and removed at the tip. Water pushes across the line (White's formula for a cylinder) and rubs along it.
- The bottom is a stiff, damped surface with friction that holds until it slips. Small bumps and crevices come from a fixed pattern of the place, the same on every PC. No dice are rolled while fishing.
- AI anglers use the same physics with fewer pieces (`light: true`), at 60 steps a second without a fish and 240 with one. The ADR planned separate simple formulas for them; one solver means one set of rules, and 16 of them are cheap enough.

## Joining it to the game

Do this after the water. The fish workstream follows.

1. Copy contracts version 4 in when it is locked, delete `SolidFieldStandIn.cs`, use `ctx.Solids` in `TackleModule` in place of the constructor argument, and write `SpoolRpm`, `LooseTurns` and `TangleTurns` in `TackleSim.Readings`. `TackleSim` already has all three.
2. The three files in `Assets/_Project/Shaders/Contracts/` have no `.meta` files on this branch, because other branches copy the same files and the ids would clash. Let Unity make them once.
3. Build an `ITackleContext`, make one `TackleModule` per PC, and call `Step` for `Micro` (240 Hz), `Meso` (60 Hz), `Odor` and `Frame`. In a tick, run `Meso` before that tick's four `Micro` steps: it samples the water and closes the average of the steps before.
4. `Equip` the local player with `TackleSetup.JerseyDrift(ounces)`. On the host, `Equip` the AI anglers with `light: true`. `Equip` is refused while the rig is out.
5. Fill `AnglerControlInput` from the body and controls:
   - `RodButt` is the end of the handle, and the rod points along the rotation's forward axis. Velocities are world space, m/s and rad/s.
   - `CrankRpm`: about 420 for the fast reel of the normal view, which is at least 4 m/s in today's game (380 was measured at 3.6 m/s), and about 70 for the realistic pace in Lure Cam (0.76 m/s). This is the speed without load. Under a fish, the hand and the drag limit it.
   - `FreeSpool` 1 lets the rig go and counts a cast. 0 puts the reel in gear.
   - `BrakeDial`: start at 0.3. At 0 the spool overruns and tangles unless the thumb holds it.
6. Q (reset line) calls `ResetLine()`. A landed fish calls `Landed()`. Both close the cast.
7. Drawing: `WriteLine` gives the points from the hook up to the reel, and then the sinker's dropper. Between two points of opacity 0 nothing is drawn. `WriteInstances` gives three objects per rod: sinker, swivel, hook. The blank comes from `TackleSim.WriteRod`. No camera is assumed anywhere, so both eyes of a headset can use the same points.
8. Switches for the menu: `TackleAssist.NoTangles` (off, so tangles are on) and `TackleAssist.KeepBottom` (on). `KeepBottom` gives line when the sinker lifts off, up to 1.6 times the depth, as the game does today.

### Old code this replaces

- `Core/VerletLine.cs`: all of it.
- `Core/Tackle.cs`: `RodFlex`, `BottomRig`, and the parts of `GearStats` about stiffness, breaking and drag. The gear lists stay; `TackleSetup` needs one builder from a `Loadout`, for which only the Jersey outfit exists now.
- `Core/FishingSession.cs`: line length, tension, drag, sinking and drifting of the rig, snags, wear, the rod curve, and the line part of the fight. Hook-set chance and the fish's side go to workstream 03.
- `Client/TackleView.cs`: only where its rod curve and line points come from.
- `CastBallistics` stays. Casting is not in Milestone 1 here, so lakes and other reels keep the old path until it is.

## Several players

Today the host runs every fight. The move, in order:

1. Each PC runs the rods whose `AnglerSeat.Player` is its own `Session.LocalPlayer`. `TackleModule` already skips the rest. AI anglers belong to player 0, the host.
2. An angler's PC sends the host its `LureTelemetryState` and, when it changes, its `RigDescriptor`. The host's free fish sense and judge that bait like any other.
3. When a fish first mouths a bait, the host packs it with `IFishHandover` and stops running it. The angler's PC unpacks it and offers it through `TryGetHookedFish`. From then on fish and line meet 240 times a second on one PC, so delay never reaches the line.
4. During the fight that PC sends `HookedFishForceBridge` (`TryGetFight`) and the fish's position for the others to draw. The angler's own view never waits for the network.
5. The end:
   - Spat out or broken off: the PC packs the fish and hands it back to the host with its tiredness and memory.
   - Landed: the PC reports it, the host checks and confirms, then `Landed()`.
   - Reset, or the line is lost: `CastOpen` becomes 0. The fish side reads that as "off" and hands the fish back.
   - The angler disconnects: the host puts the fish back from the last position it was sent.
   - The world is swapped: `Session.WorldNumber` changes. The module clears everything, cast count included, and packets that carry the old number are dropped.
6. The host trusts the angler's PC about its own fight. That suits friends. Open matchmaking would need checks.

Other players' rods are still drawn by the existing `TackleView`, from `AnglerPose`. `ITackleContext` gives seats in boat space but not the boats, so this workstream can't place them itself; that needs either world-space poses (as `AnglerPose` has) or the boats in the context.

## What was checked

23 checks, run on .NET outside Unity with the real `Unity.Mathematics` source. All pass.

| Check | Result |
|---|---|
| Rod bend against beam theory | within 0.4 % |
| Swing of a loaded rod | 1.867 a second, theory 1.866 |
| Line in a current against a cable solved separately | pull within about 1 %, shape within 2.7 cm over 31 m |
| Four times smaller steps | sinker lands about 1 cm away |
| Rig at rest | moves 0.00 mm |
| Steady fish | pull changes at most 0.3 mN from one 60th to the next |
| Whipping, jigging, heaving boat | 1,920 ticks, none unsolved |
| Lead that holds bottom | 4 oz at 0.9 knots, 6 oz at 1.7, 20 oz at 2.5 |
| Rod held too high | breaks at 73 N at 80 degrees, 143 N at 20 degrees |
| Wreck | 5 of 8 drifts caught, all 5 came free by pulling back from the other side |

Time, without Burst, on the cloud machine: 0.5 to 0.7 ms for each 60 Hz tick with the full rod in 40 m, 1.04 ms while jigging, 0.65 ms for 16 AI rods. The budget is 1.5 ms. One single tick took 5.5 ms; the cause is not known, and it may be .NET starting up.

## Estimates, not measurements

These have no source I could check. They are set so that the result is plausible, and are the first to tune:

- the strain at which the blank breaks (0.9 %) and its damping (4 %, hands included)
- how often steel and stone catch a rig, and how hard they hold it
- wear per rub of each kind of bottom, and the loudness of knocks
- the size of bumps on the bottom. Sand ripples are 1.2 cm high. They were 0.4 cm until sand and silt turned out to feel the same at the tip. Now the pull trembles 5.4 mN over sand, 4.3 over silt and 62 over gravel, so sand and silt are still close.
- friction in the rings, the strength of thumb and hand, the brake knob, six loose turns before a tangle and 2.5 turns a second to pick it out
- how fast a bait loses its scent

## To check in Unity

1. It compiles with contracts version 3, both assemblies resolve, and the `.meta` files import without id clashes.
2. Burst compiles `TackleCore.Step` and `Accept`, and calls them directly instead of falling back to managed code (Burst Inspector).
3. The EditMode tests in `Tests/EditMode/Tackle` pass, with Burst on and off. Burst may round differently, so a limit that only just passes here could fail there.
4. Time with Burst on Mike's PC: full rod plus 16 AI rods in 40 m under 1.5 ms, and whether the 5.5 ms tick shows up.
5. In the game: no shake of rod, line or rig at rest, the drop, the first touch, a snag on the subway cars, a fish on the drag, Q, and both reel speeds.

## Not in this version

Casting, lures and flies, several hooks, rod twist, line that tangles with other lines or with the boat's hull, and lines crossing between anglers.
