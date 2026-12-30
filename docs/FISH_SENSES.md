# Fish that sense the bait

Workstream 03 of ADR-001. Species: summer flounder, and black sea bass (see [Black sea bass](#black-sea-bass)). Code: `Assets/_Project/Scripts/FishSim`, tests: `Assets/_Project/Tests/FishSim`.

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

### Old code this replaces, for the flounder and the sea bass

- `Core/Fish.cs`: `LookForLure`, `LureAppeal`, `FeedingDrive`, the Investigate, Stalk and Strike rolls in `Think`, `ChooseGoal` and the swimming.
- `Core/Species.cs`: `LureAffinity`.
- `Core/FishingSession.cs`: the timed chance in `TryHookSet`, and the random runs and thrown hooks in `Fight`.
- `Tests/EditMode/CoreTests.cs`: the tests of those rolls, once no species uses them.

The other species still need the old code until they have a `FishSpecies` of their own.

## Black sea bass

Added 30 December 2026 on top of `fish-landing` 3922487. It uses the same senses, mind, mouth and skeleton as the flounder with its own numbers (`FishSpecies.BlackSeaBass`, id 8). What is different:

- **Where it lives.** It hovers 0.3 to 1.9 m above the bottom, close to steel, inside or beside a wreck. It picks a new spot every 15 to 45 seconds, a few metres round its home. One that starts on open sand looks for a wreck and moves in. In the dark it lies low by its home. It feels steel through `ISolidField`, like every fish here.
- **Food.** It takes a bait well off the bottom as gladly as one on it. It takes an interest in a bait that lies still, and a line puts it off less than a flounder. The farther a bait is from its wreck, the less it is worth leaving for.
- **Fright.** It dives for its home and stays there. It doesn't freeze on the sand.
- **Senses.** It hears pressure through its swim bladder as well as the movement of the water, so it hears higher and fainter sounds, and it takes a louder one to frighten it. Its eye is more sensitive at night than by day.
- **Body and fight.** It swims back up, bends sideways and its bladder carries its weight. Hooked, it turns for its home and answers every steady pull with another run, until its fast muscle is empty.

### What the game has to do

1. Call `Populate(FishSpecies.BlackSeaBass, count, centre, radius, 0.9f, 0.25f, 4.5f, seed)` next to the call for flounder, with a centre and radius that take in the wrecks. `ISolidField` must answer first.
2. Stop the old sea bass code (`Core/Fish.cs`) on the reef when the new rod is on, as for the flounder. The numbers in `Core/Species.cs` can stay for prices and names.
3. Draw it with the length in `FishAgentState.LengthM`. For the same weight it is 6 % longer than `LengthCoeff` 16 in `Core/Species.cs` gives.
4. `FishAgentState.Rotation`, `HookedView.Up` and `FishDetail` mean the same as before: up is its back. The angles from `CopyJoints` bend it about its up axis, sideways, where those of a flounder bend it up and down.
5. The bytes of a packed fish have not changed (FSH4), but a PC with an older build refuses a sea bass, so every PC needs this build.

### Where its numbers come from

| Measured | Value | Source |
|---|---|---|
| Length and weight | 0.01148 g/cm^3.04, total length | [FishBase](https://fishbase.se/summary/361) |
| Colours it sees best | 485 and 540 nm, adults | [Horodysky 2013](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC3863422/) |
| Light at which the eye works at half strength | 0.74 log cd/m2 by day, 0.75 log units more sensitive at night. The paper prints the first value without "log" once; its comparison with the other species only fits log units | the same |
| Hearing | best at 150 Hz, some fish answer at 1000 Hz, thresholds from 77 dB re 1 uPa in fish of 28 cm and 90 dB in fish of 41 cm | [Stanley 2020](https://www2.whoi.edu/site/amooney/wp-content/uploads/sites/31/2020/07/Stanley_Mooney-etal-2020-1.pdf) |
| Warmth and oxygen | spare breath peaks at 24.4 C; critical oxygen 21 % of saturation at 17 C | [Slesinger 2019](https://pmc.ncbi.nlm.nih.gov/articles/PMC6564031) |
| Living by structure | shallow, rough, coarse ground | [Fabrizio 2013](https://int-res.com/abstracts/meps/v482/p241-253) |
| Range over a summer | 14 to 736 ha, so it does travel between structures. In the game it keeps to one wreck for as long as you fish there | [Fabrizio 2014](https://scholarworks.wm.edu/vimsarticles/547) |
| Food | crabs, shrimp, fish and squid | [McMahan 2020](https://repository.library.noaa.gov/view/noaa/58259/noaa_58259_DS1.pdf) |

Estimates: body outline, sharpness of the eye, smell, swimming and burst speed, jaw strength (27 N per kg^(1/3), flounder 22), mouth size, muscle endurance, distance from cover, how calm it is about sound, appetite against temperature, interest in still food, and how strongly the tail grips when it beats on the spot. I found no measured swimming speed, bite force or jaw strength for this species.

### Results in the test sea, 16 m deep, 17 C, a block as big as a subway car

| Test | Result |
|---|---|
| 30 sea bass for 9 minutes | half of the time within 0.5 m of steel, 90 % within 1.7 m; median 1.1 m above the sand. The 30 flounder in the same sea stayed on the sand |
| 8 fish put down 14 m from the middle of the wreck | all 8 found it within 15 minutes |
| 8 cm squid strip drifted past, of 40 fish | along the wreck 34, 1.5 m up 34 (flounder 2), 6 m from the wreck 33, 15 m away 0, reeled at 1.8 m/s 0, 30 cm long 0, in 6 C 3, with little oxygen 0, on thick line 26, hard lure 27 |
| Top speed | 1.7 m/s at 0.4 kg, 1.9 at 0.9 kg, 2.1 at 3 kg |
| Real rod and net, 12 fish of 0.4 to 4 kg | 9 hooked, 9 landed. The 3 of 0.4 kg let go of the 12 cm strip, which is long for them, before the late strike |
| Real rod, 20 sea bass and 40 flounder round a wreck, 12 drops of up to 150 s | 8 sea bass and 1 flounder hooked, 8 landed, 1 still on after two minutes at the boat |
| Time | 44 flounder 0.045 ms a tick; with 48 sea bass 0.136 ms, .NET, without Burst |

The 53 older fish tests print the same results as before for flounder.

### Known limits

- Its bladder keeps its lift at every depth. A real one swells on the way up, so a real sea bass from 16 m floats when it is let go. That belongs to the pressure injury planned for Milestone 2.
- When a bait is too far from its wreck, the explanation after the cast says `BelowThreshold`, because the contracts have no reason for it.
- They don't school or follow each other. They gather because they like the same places.
- The flounder's tail grips the water less than it should when it pulls on the spot, so a flounder on a short line pulls weakly. Left alone here so that its results don't change.

## Atlantic salmon

Added 30 December 2026 on `sea-bass` 0d84866 joined with `fight-pace` 6b17b64, `reef-join` 7f1f94c, `fly-casting` d10ed4f and `big-falls-river` 3e1ecbd (contracts version 7), for the pool below Big Falls. `FishSpecies.AtlanticSalmon`, id 9; its own rules are in `River.cs`. It has no model yet. There is no random number in any decision: the same situation gives the same answer.

- **Urge, not hunger.** A salmon in the river doesn't feed. It snaps at a fly that crosses in front of it at the right pace, size and distance. Fish fresh from the sea do it most. Each pass winds it up a little and wears the same fly out, so a second pass can work, a tenth does nothing new, and a different fly wakes it up. Dusk helps; noon sun, warm water and cold water hurt.
- **The take.** It closes its mouth and turns away over about 0.9 s. Lifting the rod at once pulls the fly out.
- **Lies.** It rests near the bottom in a gentle current, nose upstream, close to a stone and apart from the others.
- **Leaping.** It leaps at spots the map gives. The height follows from the speed at which it leaves the water. Nothing it can swim clears a 3 m fall; a ladder with low steps can be climbed.
- **Fight.** Runs, leaps, head shakes and sulking on the bottom, until its fast muscle is empty. A tight line during a leap tears the hook hole; lowering the rod avoids that. Last runs at the net use the sizes from `fight-pace` (`TrophyKg` 9). A hooked fish that has run 12 m or more from its lie turns back to its pool. Once its fast muscle is empty it is `Beaten` and stays so, though its strength creeps back, until a fright wakes a last run or it has rested to 45 %.

### What the game has to do

1. Fill the pool with `Populate(FishSpecies.AtlanticSalmon, count, centre, radius, kg, least, most, seed, days)`. `days` is the time since they left the sea; leave it out for a mix.
2. Call `SetLeaps` with the falls and each step of the ladder, and again after every world change, because `Clear` forgets them. `Rise` and `Gap` are in metres.
3. Call `TryTakeSurfaceBreak` in a loop each tick for splash and sound. `Out` says whether it left or entered the water. A fish that climbs is taken out of the pool, so nothing swims above the lip.
4. The river module must give depth, current, turbulence and `SurfaceY` at any height. `SurfaceY + Depth <= 0` is dry land. White water hides noise through `Turbulence`. `Falls` may be null; where it isn't, the falling water beats a leaping fish down.
5. Add id 9 to `Core/Species.cs` for its price and name. This branch doesn't.
6. The packet mark is now FSH6. Every PC needs the same build.
7. Build the leap spots from the ground and the water, as `Spots` in `Tools/salmonriver/Main.cs` does: the falls in pieces 6 m wide, each 1.6 m out from the rock, `Rise` from the water below to the water above, and the first notch of the ladder at x 48.25, z 36.6, `Gap` 0.9, `Width` 1. Do it again when the flow changes, because `Rise` changes with it.
8. Draw its sex and spawning look: `TryGetDetail` gives `Male` and `Spawn`, 0 for silver to 1 for the full look. Put `Spawn` times 100 on the blend shape `SpawnMale` or `SpawnFemale` of `AtlanticSalmon.fbx`, and the same number on the second set of skin pictures. A friend's PC doesn't get it yet: `FishAgentState` has no field for it.

### Sex and spawning look

Both follow from the fish and its days in the river, and the change never goes back. Nothing shows in the first week. At 3 weeks `Spawn` is about 0.06, at 45 days 0.38, at 70 days 0.77, at 100 days 0.99; each fish is up to 15 % quicker or slower. The game's day is 48 minutes, so a full change takes about 80 hours of play: what a player sees is the mix. Without `days`, `Populate` makes three of four fish at most 14 days in the river and one of four 20 to 100 days (a game choice), so silver and spawning fish share the pool. The long-stayers snap at fewer flies.

100 days is our reading of three facts, not a measured course: in two years half of the Humber's run came in after 11 July, they spawn in October and November, and the first colour comes "after a few weeks in the river" and is complete, with the male's hooked jaw, at spawning.

### Where its numbers come from

| Measured | Source |
|---|---|
| Length and weight, 0.01023 g/cm^3.03 | [FishBase](https://fishbase.se/summary/236) |
| Hearing | [Marine Scotland](https://gov.scot/publications/measurement-hearing-atlantic-salmon-salmo-salar/pages/2) |
| Colours, 518 and 578 nm, salmonid cones | [PMC9309310](https://pmc.ncbi.nlm.nih.gov/articles/PMC9309310) |
| Catches fall with days in the river and are best below 16 C | [PMC5606871](https://pmc.ncbi.nlm.nih.gov/articles/PMC5606871) |
| Newfoundland catches fall as the river warms; mean time to land 4 minutes, mean length 54 cm | [Hook and release study](https://www.gov.nl.ca/ffa/files/FINAL-Complete-Study-Newfoundland-and-Labrador-Altantic-Salmon-Hook-and-Release-Scientific-Manuscript.pdf) |
| Lies about 1.3 m deep, 0.2 m/s, within a metre of a boulder | [bioRxiv 2021.04.19.440497](https://www.biorxiv.org/content/10.1101/2021.04.19.440497.full.pdf) |
| Humber River, females: 59.9 % of small salmon (under 63 cm, 1996), 68.6 % of large ones (1991). In 1990 and 1991 half the run came in after 11 July | [DFO 97/37](https://waves-vagues.dfo-mpo.gc.ca/library-bibliotheque/228538.pdf) |
| Spawning in October and November; silver is lost in fresh water | [Newfoundland and Labrador](https://www.gov.nl.ca/fal/wildlife/all-species/animals/inland-fish/atlantic-salmon/salmon-general-information/) |
| First colour after a few weeks in the river, full colour and hooked jaw when ready to spawn, females duller | [Norske Lakseelver](https://lakseelver.no/sites/default/files/Gjenkjenningsfolder%2C%20engelsk%2C%202019.pdf) |
| Burst speed 4.1 m/s | [Colavecchia 1998](https://www.umesc.usgs.gov/data_library/fisheries/fish_passage/colavecchia.html) |

Estimates: strength of the urge and how fast it grows and wears out, best pace and size of a fly, reach, jaw strength, muscle force and endurance, how it chooses between running, leaping and sulking. Fight length is a choice for the game: a real fish the size of the small ones takes about 4 minutes.

### Results in the test river

| Test | Result |
|---|---|
| Fly swung past, of 40 | fresh 35, a week in the pool 9, three weeks 1; a week at dusk 21, at noon 8 |
| Fresh fish, wrong water or fly, of 40 | 20 C 0, 4 C 0, too slow 0, too fast 0, drifting with the current 0, 12 cm long 0, 4.5 m too far upstream 0 |
| The same fly again and again | fresh 35 then 38; a week 9 then 15, and no more. A larger fly at cast 7 brings it to 21 |
| Lift after the take, of 8 hooked | 0.1 s 0, 0.3 s 0, 0.9 s 7, 1.5 s 7, 4 s 0 |
| Noise 7 m away, of 20 fresh fish that still took | none 15, a mild knock (158 dB) 15, a hard bang (188 dB) 0, the same bang by white water 15. The levels are test inputs, not measured wading |
| 60 salmon for 15 minutes | 129 leaps, 70 at the falls. 15 went up the ladder, none over the 3 m fall |
| Hook to beaten and within 4.2 m on the real fly rod, rod lowered on leaps | 2 kg 30 and 34 s, 4 kg 84 and 118 s, 6 kg 115 to 139 s, 10 kg 124 to 137 s. 12 fish, all landed |
| The same with a tight line on every leap | 4 kg 1 of 2 lost, 6 kg 0 of 4, 10 kg 1 of 4 |
| Time | 60 salmon and 4 flies 0.13 ms a tick alone, 0.37 beside every other test; .NET, without Burst, test river included |

### Results in the Big Falls river

`Tools/salmonriver/run.sh life` and `fights`, with the ground, current and water of `big-falls-river`.

| Test | Result |
|---|---|
| 60 salmon, 15 minutes, 70 m3/s | 130 leaps, 47 at the falls; 10 up the ladder, none over the falls. 90 % of looks find a fish holding still, 97 % of those nose to the current |
| Where they rest (10, 50, 90 %) | current 0.18, 0.32, 0.47 m/s; depth 1.4, 2.4, 3.7 m |
| 40 and 100 m3/s, measured before the mix of days changed | 143 and 135 leaps; 0 and 1 up the ladder. Its steps suit about 70 m3/s |
| Time | 0.19 ms a tick with an angler near, 0.09 without; .NET, without Burst |
| Whole fights, rod lowered on leaps, 5 each | 2 kg 38 to 54 s, twice 124 and 145 s; 4 kg 1 landed at 114 s, 2 lost, 2 unfinished; 6 kg 119 and 136 s, 1 lost, 2 unfinished; 10 kg 107 to 144 s, all landed |
| The same with a tight line | 2 kg 4 of 5 lost, 4 kg 3, 6 kg 3 and 1 unfinished, 10 kg 4 |
| Whole trips on `big-falls` 43b5be2 (`Tools/triptests/run.sh`), fresh fish, hook to net | 2 kg 42 to 62 s, 6 of 7 landed; 4 kg 93 to 161 s, 8 of 9; 6 kg 51 to 209 s, 6 of 9; 10 kg 178 to 382 s, middle 235 s, 10 of 16 |

"Unfinished" is after 5 minutes: a beaten fish slid down the current and the scripted angler, stopped by deep water or rock, couldn't follow it. The two slow 2 kg fish are the same case. Five fish a size is too few for a loss rate.

### Known limits

- The fights were timed with a scripted angler, and end when a beaten fish is within 4.2 m, not in the net. The script holds a loose loop of line until it lifts, 1.1 s after the take: with a tight line the fish feels the rod while it turns and spits the fly. A person will do better or worse.
- A 4 kg fish takes a bit over a minute and a half, less than the 2 minutes meant for big fish.
- How much a leap on a tight line tears the hook hole (`Mouth.InTheAir`) was tuned on the real rod, whose bend takes much of the jerk.
- These fights don't wind loose line back onto the reel, so a fish that runs takes the stripped line against the hand first. `FlySim` can wind it on `big-falls` (`LineHand.Reel`), and the whole trips do.
- Some 10 kg fish still take over 4 minutes to the net. Endurance stops growing at 80 s of full effort (`River.Lasts`), from about 5 kg up.
- Never compiled in Unity or with Burst.
- The falling water in `Falls` was read by the fish, but how hard it pushes a leaping one is an estimate.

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

40 flounder a cell, bait straight below a boat that drifts at 0.3 m/s and heaves, an angler on deck. Water clarity follows workstream 01's formulas: dry day 1.1 NTU, murky day 3.3 NTU. At 1.5 NTU, the dry day until 30 December, the numbers for flounder at 9 to 20 m are the same.

| Depth | Dry day, no boat / boat | Murky day, no boat / boat |
|---|---|---|
| 9 m | 29 / 29 | 28 / 28 |
| 12 m | 29 / 29 | 28 / 28 |
| 15 m | 29 / 29 | 28 / 28 |
| 20 m | 29 / 29 | 27 / 27 |

40 sea bass a cell, one at a time beside a block as big as a subway car, 0.15 m/s of tide, squid strip 1.5 m from its side:

| Depth | Dry day, no boat / boat | Murky day, no boat / boat |
|---|---|---|
| 12 m | 32 / 32 | 28 / 28 |
| 15 m | 32 / 32 | 28 / 28 |
| 20 m | 32 / 32 | 28 / 28 |

What the step from 1.5 to 1.1 NTU does change: both species make out a squid strip that drifts by from 24 ft instead of 18 (water thread's calculation: 22 instead of 16), and sea bass come further for it. With the strip 6 m from the wreck, under a boat, 20 to 23 of 40 take it at 40 to 65 ft instead of 4 to 8. At 10 m or more from the wreck none do in either water.

In that water no flounder was frightened by a hull 9 m or more above it. In the plain, much clearer test water it can, down to 15 m, and there all 40 used to flee. That was wrong: the fright grew from seeing the boat for a while, however calmly it hung there. Now it takes a sight that is both visible and sudden (`Senses.Suddenness`). A boat at 5 m/s over 3 m of clear water still frightens; the same boat drifting doesn't. Anglers do catch flounder from boats drifting in [15 feet](https://www.thefisherman.com/article/big-fun-with-back-bay-fluke/) and less. No study of flounder under a drifting boat was found.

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

- Three species: two of the Jersey reef and the salmon. The other fish keep their old behaviour.
- The skeleton of a hooked fish touches steel at its head, middle and tail only, so a tail fin can still poke into a sharp corner. The line itself isn't stopped by steel here; that belongs to workstream 02.
- Fish don't notice each other, apart from not sharing one hook.
- In the hooked body, water forces at large angles, or above 4 m/s, fall back to plain drag [E].
