# Fish that sense the bait

Workstream 03 of ADR-001, first species: summer flounder. Code: `Assets/_Project/Scripts/FishSim`, tests: `Assets/_Project/Tests/FishSim`.

A fish decides from what reaches its eyes, ears, side and nose. There is no bite chance, no lure list and no random number in any decision to approach, take or spit. Two fish differ because of who they are (size, boldness), how full they are and what they remember.

## How it works

| Part | File | What it does |
|---|---|---|
| Senses | `Senses.cs` | Sight, hearing, side line and smell, each as signal divided by the weakest signal this fish notices. Below 1 it knows nothing. |
| Decisions | `Mind.cs` | Worth of a bait = meal size x how sure it is that this is food x appetite, minus rising off the sand, chasing, tiredness and fear. Follows a scent up the current and sweeps sideways when it loses it. |
| Mouth and fight | `Mouth.cs` | The bait goes in over time, the hook goes in by force, the hole widens, slack lets a shallow hook fall out. Runs last as long as the fast muscle does. |
| Hooked body | `Spine.cs` | 12 bones, 11 muscle joints, water forces, 240 steps a second. |
| Free body | `FreeBody.cs` | Swimming, lying, digging in, steering round wrecks, 60 steps a second. |
| Connections | `FishModule.cs` | Implements the contracts. `Feel()` is the only place where the world meets a fish. |

Solid things come from `ISolidField`. A fish feels them no farther than about one body length past its nose, slides along them, and can swim in through an opening. A hooked fish can't be pulled through a plate, however thin.

Each change of mind posts one `FishDiagnosticTrace` with the signal, the threshold and the reason.

## Joining it to the game

1. Create `new FishModule(context)`, where `context` is an `IFishContext`, and call `Step` for the loops that `Loops` names: Meso, Macro and Frame. There is no FishBrain call any more: a fish still thinks up to 20 times a second, but inside Meso, a third of them on each tick. Step the water first. The host calls `Populate` for the 300 fish.
2. For each player's rod, ask `TryGetHookedFish(anglerId, out body)` and give `body` to the tackle module.
3. Online: poll `TryTakeMouthing` on the host. When it reports a fish, `Pack` it for that player, send the bytes (1,040 today, reliable), and `Unpack` them there. Send it back the same way when the fight ends. Until the packet arrives nobody steps that fish, so send it at once.
4. A changed `Session.WorldNumber` clears everything. Populate again after it.
5. Drawing: `CopyAgents`, `TryGetDetail` (gaze, jaw, buried share) for the eyes, and `CopyJoints` to bend a hooked fish. Sonar: `WriteProxies`.
6. When a cast ends (`CastOpen` 0) or the next one begins (another `CastId`), the fish on that line comes off by itself on the next Meso step and swims away. That covers a reset and a broken line. It also holds for a landed fish, so take that one out of the water in the same tick as the tackle's `Landed()`: `Pack` it if it may be let go later, then `Remove` it. To let it go, `Unpack` and then `Release`, which keeps its memory of the bait. The PC that runs a fish must therefore see that angler's `LureTelemetryState`.

### Old code this replaces, for the flounder

- `Core/Fish.cs`: `LookForLure`, `LureAppeal`, `FeedingDrive`, the Investigate, Stalk and Strike rolls in `Think`, `ChooseGoal` and the swimming.
- `Core/Species.cs`: `LureAffinity`.
- `Core/FishingSession.cs`: the timed chance in `TryHookSet`, and the random runs and thrown hooks in `Fight`.
- `Tests/EditMode/CoreTests.cs`: the tests of those rolls, once no species uses them.

The other species still need the old code until they have a `FishSpecies` of their own.

## Where the numbers come from

[M] measured in summer flounder, [R] measured in a related or stand-in fish, [E] our estimate. Every number in `FishSpecies.cs` carries its mark.

| What | Value | Source |
|---|---|---|
| Colour cones 449 and 525 nm, half-strength light 1.4 cd/m2 | [M] | [Horodysky 2010](https://core.ac.uk/download/235411986.pdf) |
| Finest detail, 0.092 to 0.127 per arc minute | [R] three flatfish | [Fisheries Science 2008](https://link.springer.com/article/10.1111/j.1444-2906.2008.01559.x) |
| Hearing 4e-5 m/s2, low notes only | [R] plaice | [Karlsen 1992](https://cob.silverchair.com/jeb/article/171/1/173/6436/Infrasound-Sensitivity-in-the-Plaice-Pleuronectes) |
| Side line canals about 1 mm/s2 | [R] ruffe | [J. Exp. Biol. 2006](https://cob.silverchair.com/jeb/article-split/209/8/1548/16661/Source-location-encoding-in-the-fish-lateral-line) |
| Hunger sharpens smell about 3,000 times | [R] sablefish | [Rev. Fish Biol. Fisheries](https://link.springer.com/article/10.1007/s11160-014-9360-z) |
| Swimming and strike speeds, strike from 5 to 10 cm | [M] | [Olla 1972](https://spo.nmfs.noaa.gov/sites/default/files/pdf-content/1972/704/olla.pdf) |
| Best prey 0.25 of its length, largest about 0.5, time to get it down | [M] | [Staudinger and Juanes 2010](https://seagrant.whoi.edu/wp-content/uploads/2015/01/Staudinger-M.D.-Feeding-Tactics-of-a-Behavio.pdf) |
| A sudden sight: lie rigid first, then swim about 2 m and bury | [M], seen twice in a tank | Olla 1972, above |
| A growing shape alarms from 0.43 rad/s | [R] zebra danio, Dill 1974 | cited in [Webb 1981](https://spo.nmfs.noaa.gov/sites/default/files/pdf-content/fish-bull/webb%20(1).pdf) |
| Lowest oxygen 2.0 mg/L | [M] | [Capossela 2013](https://spo.nmfs.noaa.gov/sites/default/files/pdf-content/2013/capossela.pdf) |

The weights in `Mind.Value`, the belief thresholds, all hook and jaw forces, muscle endurance and fin strength are [E]. No measured hook forces for fish jaws were found. These are the numbers to tune with the replay.

## Test results, 29 December 2026

Run `Tools/fishtests/run.sh` (.NET 8, no Unity needed). The sea in these tests is a simple stand-in for workstreams 01, 02 and 05.

40 different flounder, one at a time, each passed once by a bait:

| Bait | Taken by |
|---|---|
| Squid strip drifted along the bottom | 31 |
| The same, 1 m up | 23 |
| The same, 3 m up | 0 |
| Reeled in at 1.6 m/s | 0 |
| 35 cm long | 0 |
| Thick, easily seen line | 28 |
| Hard lure without smell | 27 |
| Water of 6 degrees | 0 |
| Very little oxygen | 0 |
| Murky water, slow drift, no scent | 12 |
| Murky water, slow drift, scent | 31 |

31 of 40 is for a bait that passes within half a metre of a resting fish. It is not a catch rate.

### Under a drifting boat

40 flounder a cell, bait straight below a boat that drifts at 0.3 m/s and heaves, an angler on deck. Water clarity follows workstream 01's formulas: clear day 1.5 NTU, murky rainy day 3.3 NTU.

| Depth | Clear day, no boat / boat | Murky day, no boat / boat |
|---|---|---|
| 9 m | 29 / 29 | 28 / 28 |
| 12 m | 29 / 29 | 28 / 28 |
| 15 m | 29 / 29 | 28 / 28 |
| 20 m | 29 / 29 | 27 / 27 |

In that water a flounder can't make out a hull 9 m above it at all. In the plain, much clearer test water it can, down to 15 m, and there all 40 used to flee. That was wrong: the fright grew from seeing the boat for a while, however calmly it hung there. Now it takes a sight that is both visible and sudden (`Senses.Suddenness`). A boat at 5 m/s over 3 m of clear water still frightens; the same boat drifting doesn't. Anglers do catch flounder from boats drifting in [15 feet](https://www.thefisherman.com/article/big-fun-with-back-bay-fluke/) and less. No study of flounder under a drifting boat was found.

Cost on the cloud machine, compiled by .NET: 304 fish take 0.1 to 0.3 ms per 60 Hz tick, worst tick 1.1 ms, against a budget of 2.0 ms. While .NET is still compiling the code in the first seconds, one or two ticks took 2 to 5 ms. Burst compiles ahead of time, but only `Spine.Run` uses Burst, so check the first seconds in Unity. A hooked fish adds 0.2 to 0.5 ms on the PC that runs it. This includes the test sea's cheap answers, not the real water's. It isn't a measurement on the gaming PC.

With 300 fish round 24 baits, 99 % of ticks stay under 1.3 ms (2.6 to 3.0 ms before the thinking was spread out), and the average stays at 0.7 ms.

The 304 fish were timed both around one player and split around eight players 700 m apart.

## Not checked yet: needs Unity

1. It compiles with the real Unity.Mathematics and Burst. The tests use a small stand-in, `Tools/fishtests/UnityStandIn.cs`.
2. Burst really compiles `Spine.Run`, and results match without it. For online play both PCs should run the same build.
3. `MemoryMarshal.CreateSpan` and `AsBytes` exist in the project's .NET profile.
4. The tests pass in the EditMode runner. `HonestyTests` reads the source folder by path.
5. Contracts version 4 and its shader files in `Shaders/Contracts` (no .meta files here, so that branches don't clash).
6. Time in the real reef with the real water, light, scent and wreck shapes.
7. Motion vectors of a bending fish: `PrevVertexOffset` is still "none" (0xFFFFFFFF).
8. The new eyes from `FishEyes.cs`, fed by `TryGetDetail`.

## Known limits

- One species. The other fish keep their old behaviour.
- The skeleton of a hooked fish touches steel at its head, middle and tail only, so a tail fin can still poke into a sharp corner. The line itself isn't stopped by steel here; that belongs to workstream 02.
- Fish don't notice each other, apart from not sharing one hook.
- In the hooked body, water forces at large angles, or above 4 m/s, fall back to plain drag [E].
