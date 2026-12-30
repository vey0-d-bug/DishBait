# Fly rod, fly line and fly cast (part 1 of the Big Falls salmon map)

Branch `big-falls`: `reef-join` 7f1f94c with `fly-casting`, `atlantic-salmon` 2bdc63f and `big-falls-river` 3e1ecbd merged. Contracts version 7 (locked). Nothing in the game calls it yet.
Checked outside Unity only. **It has not been compiled in Unity or with the real Burst compiler.**

## What it does

A 9 ft 6 in single-handed rod for an 8-weight, a floating weight-forward line, a 3.4 m tapered leader and a bomber dry fly. The cast is not scripted. The rod bends, the line forms a loop, and the loop unrolls because of weight, stretch and air drag. Start forward too early and the line cracks and falls short. Start too late and it drops on the water behind you. A headwind shortens the cast.
On the water the line floats, the current bellies it, the belly drags the fly, a mend takes some of that away, and a tight line swings the fly across the river. A fish takes line from the reel against its brake.

| File in `Scripts/Tackle/` | Holds |
|---|---|
| `FlySpecs.cs` | Rod, line, leader and fly. |
| `FlySim.cs` | The line in air and on water, the line hand, the reel, drawing. |
| `FlyCaster.cs` | The easy cast, the mend and the AI angler's arms. It only moves the hands. |
| `FlyModule.cs` | `FlyRod`: one angler's rod, line and fish, with the lure and rig that fish read. `FlyModule`: the simulation module with the readouts. `BothRods`: one readout for drift rods and fly rods together. |

The forces are solved by `TackleCore`, the solver of the drift rod, 240 times a second. `TackleSim` was split a little so that both rods share its memory layout and rod fitting (`NewCore`, `FitRod`), and the solver's accuracy became a field (`Tolerance`). The drift rod keeps its old value.

## What it was checked against

| Check | Published or exact | Here |
|---|---|---|
| Weight of the first 30 ft of an 8-weight line | 13.61 g, give or take 0.52 | 13.63 g |
| Weight that pulls the tip down by a third of the rod's length | 157 g (63 US cents, Common Cents scale) | 155 g |
| Speed of the falling end of a folded line, 0.2 to 0.7 of its length down | v² = 2gx(1 - x/2L) / (1 - x/L) | within 2% |
| Same cast at 240 and 480 steps a second | the same place | 17.1 and 17.2 m |

The third one matters most: it is the reason a fly loop speeds up as it unrolls, and nothing in the code knows that formula.

Sources: Common Cents scale, https://common-cents.info/CCS_basic_Layout_1.pdf . Rod tube sizes: Shock and Vibration 18 (2011) 839-855. Falling chain: Calkin and March, American Journal of Physics 57 (1989) 154. Fly drag: Spolek 1986. Drag across and along the line: White, Viscous Fluid Flow.
Estimates: line taper lengths, stretch and inner damping of the line, grip of the hand, what the water film carries, density of the fly, weight and brake of the reel. They are marked [E] in `FlySpecs.cs`.

## Results of the easy cast

Distance is from the angler, who stands with the shoulder 1.35 m above the water. The easy cast's timing was found by trying some hundreds of variations, in still air and in 5 m/s of wind.

| Asked for | Still air | 5 m/s against | 5 m/s behind |
|---|---|---|---|
| 12 m | 11.6 | 9.7 | 11.9 |
| 14 m | 14.0 | 12.5 | 14.6 |
| 17 m | 18.0 | 15.6 | 19.3 |
| 20 m | 21.5 | 16.8 | 22.0 |

The longest easy cast is about 21 m from the angler, 18 m from the rod tip. The shortest is about 9 m.

## On the finished river

Tried with the real river of `big-falls-river` 0ab728d, at 40, 70 and 100 m³/s, from 21 places where a person can stand, with a 16 m cast 45 degrees down the river. In 20 of them the fly landed 14.7 to 17.0 m out. In the last one the angler stood 0.93 m deep and the fly touched the water beside them on its way out. Afterwards the fly stayed on top, swung with the current, and the line stayed within 14 cm of the surface. The river's bed and surface above the falls are higher than y = 0, which the line now allows for.

In 90,000 steps one stopped at the limit of 40 rounds, half a millimetre short of solved, with no visible effect.

Falling water pushes the line down. In a test with a made-up curtain of falling water across the line, the lowest point of the line drops from 4.90 m to 3.17 m. Without an `IFallingWater` nothing changes.

## Whole trips, cast to net

`Tools/triptests` plays whole trips: an angler written as a script wades in, casts to a salmon, waits for a take, strikes, plays the fish, walks after it and nets it. River, fish, rod, line and net are the game's own code. The fish decide themselves whether they take. Ten starting positions, 70 m³/s, up to six casts each:

| Salmon | Took and was hooked | Landed | Fight of the landed ones | Lost |
|---|---|---|---|---|
| 2 kg | 7 of 10 | 6 | 42 to 62 s, middle 58 | 1 hook out |
| 4 kg | 9 of 10 | 8 | 93 to 161 s, middle 132 | 1 hook out |
| 6 kg | 9 of 10 | 6 | 51 to 209 s, middle 160 | 2 hooks out, 1 leader |
| 10 kg (28 positions) | 16 of 28 | 10 | 178 to 382 s, middle 235 | 4 hooks out, 2 leaders |

The aim was under a minute for small fish and 2 to 4 minutes for big ones. The middle fight fits it at every size; two of the ten landed 10 kg fish took longer, 344 and 382 s. These are few fish and one scripted angler, so read the shares as rough.

`River.Lasts` got an upper limit of 80 s for this. Without it, the same 16 fish of 10 kg gave 7 landed, middle 260 s, longest 400 s, and one that got away after 468 s. The difference in landed fish could be chance. It only touches fish over about 5 kg. A firmer hand (19 N instead of 15), tried without the limit, landed one of seven.

Breaks of the 55 N leader come from the line's own drag: a fish that bolts across the belly of the line adds about 30 N on top of the brake.

## Joining it to the game

1. Make one `FlySim(FlySetup.Salmon8())` and one `FlyCaster` per fly angler. `LayOut` once.
2. In a tick, call `Sense` once (60 Hz, after the water), then four times `FlyCaster.Step` and `FlySim.Step` with h = 1/240. The surface height comes from `ISurfaceField`, depth and flow from `IWaterField`. y = 0 is the pool below the falls.
3. Easy cast: `Cast(metres, direction, wind)`. `Mend(size)`: minus is to the caster's left. `Aim` turns the rod to follow the fly.
4. In the game, use `FlyModule` instead of 1 to 3: add one `FlyRod` per angler. It does the four steps, reads `AnglerControlInput` (version 7: `LineStrip`, `LineGrip`), and publishes lure, rig and line. Pass `IFlyHands` for the easy cast and AI anglers. When the net lands a fish, call `FlyRod.Landed()` from `LandingModule.Landed`; the landing module itself only knows the drift rod. With both kinds of rod in the world, give the readers `BothRods`.
   Casting by hand: leave `FlyCaster` out and pass the player's rod butt, rod axis and `LineHand` straight to `FlySim.Step`. The easy cast turns the rod at up to 12 rad/s, under the 16 rad/s that ControlShaper allows. No player has tried this and the controls are not mapped.
5. A hooked fish: pass the mouth's position as the last argument of `Step`. `TipPull`, `FlyPull` and `Strain` are what fish and hands feel. `Parted` means the leader broke. `LineHand.Reel` winds line on: loose line first, then the fish, and the brake slips when it pulls harder. The reel stops with 3.70 m out, 1.28 rod lengths, so the net must reach a fish that far from the tip.
6. Drawing: `WriteLine`, `WriteRod` and `FlyPose`. Every point has its own thickness, because the line tapers.
7. What salmon judge: `Fly`, `FlyVelocity`, `WakeSpeed`, `FlyOnTop`.

## What it costs

2.3 ms per 60 Hz tick for one rod with 81 line nodes, in plain .NET on a cloud processor. The aim is under 1 ms with Burst on Mike's PC. **That is not proven.** Measure it first when Unity is free. If it is too slow: longer pieces in `FlySim.Piece`, or a looser `Accuracy`.

## Limits

- Water has the drift rod's sea density (1025 kg/m³), so in the river things float 2.5% too well.
- The line does not catch on rocks, trees or the angler, and does not tangle with itself. The bed under the line is only felt when the line sinks to it.
- A mend halves the drag four seconds later, but pulls the fly for a moment. A mend up or down the river helps about equally with this rod and seam, because most of the gain is the slack it adds.
- In a strong crosswind (6 m/s) or a strong wind behind (8 m/s) the easy cast can fail.
- The scripted angler never casts by hand and always plays a fish the same way.
- Numbers for one rod only. Another rod or line needs its own cast timing.

## Tests

`Tools/triptests/run.sh build`, then `one KG SEED FLOW [print]` or `all`. It needs the river bed file (`TRIP_BED`) and the Unity.Mathematics source (`MATHEMATICS`).

`Tools/flytests/run.sh`, about half a minute for the fly tests. The same file, `Tests/EditMode/Tackle/FlyTests.cs`, runs in Unity.
