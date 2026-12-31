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

### How it wins by a wreck

From the bite on, a sea bass looks for the nearest hole it can swim into: a doorway, a window, the space under an edge (`Burrow.cs`). It searches 72 directions from where it took the bait and 72 from its home, up to 6 m, through `ISolidField` alone, so any wreck works. There are no dice: the same place gives the same hole. This is what it remembers of its own wreck, so unlike a free fish it knows more than it feels at that moment.

- It carries the bait home at two body lengths a second (`Fight.Carry`, it was 1.2), so every second before the strike counts.
- Hooked, everything it has goes into reaching that hole. It goes 0.9 m past the edge, so the line bends round the steel.
- Inside it spreads its fins and gills against the steel, which then carries up to 34 N per kg^(2/3) of the pull. That tires it, so it can be worked out: in the small test a steady 16 N gets a fish of 0.9 kg out in 4 s when no edge is in the way of the line.
- When the line goes slack it lies still, and after about two seconds it swims out by itself. Pulled again, it turns back.

Whole fights on the reef's own water and wrecks, with sea bass that live there, drag 0.28, an angler who reels at 420 rpm and eases off when the drag slips. Late means 1.2 s later than quick (0.3 s after the bite). 90 drops a line:

| Fish | Strike | Hooked | Lost | Middle time, hook to net |
|---|---|---|---|---|
| 0.9 kg | quick | 58 | 3 (5 %) | 19 s |
| 2.3 kg | quick | 61 | 6 (10 %) | 33 s |
| 0.9 kg | late | 39 | 5 (13 %) | 19 s |
| 2.3 kg | late | 50 | 10 (20 %) | 34 s |

Quick together 8 %, late together 17 %. The same drops before this change: 1 of 119 and 4 of 111. A late strike also hooks fewer now: 49 % of the drops against 66 %, because the fish runs off with the bait, feels the line and lets go (62 % before). Nearly every loss is a leader sawn or snapped round steel; one hook fell out. In 7 of the 24 the leader was less than a third worn, so a jerk round the edge parted it.

Open points: giving slack works in the small test (`BurrowTests`), but a scripted angler who opened the reel for 4 to 6 s whenever the line touched steel lost more fish, not fewer, because the slack line caught on the wreck or the hook fell out. Try it by hand in the game. All forces and times here are estimates [E]. Looking costs 12 microseconds a step for a hooked fish, 0.34 ms at worst, .NET without Burst.

### What the game has to do

1. Call `Populate(FishSpecies.BlackSeaBass, count, centre, radius, 0.9f, 0.25f, 4.5f, seed)` next to the call for flounder, with a centre and radius that take in the wrecks. `ISolidField` must answer first.
2. Stop the old sea bass code (`Core/Fish.cs`) on the reef when the new rod is on, as for the flounder. The numbers in `Core/Species.cs` can stay for prices and names.
3. Draw it with the length in `FishAgentState.LengthM`. For the same weight it is 6 % longer than `LengthCoeff` 16 in `Core/Species.cs` gives.
4. `FishAgentState.Rotation`, `HookedView.Up` and `FishDetail` mean the same as before: up is its back. The angles from `CopyJoints` bend it about its up axis, sideways, where those of a flounder bend it up and down.
5. The bytes of a packed fish have not changed (then FSH4), but a PC with an older build refuses a sea bass, so every PC needs this build.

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
- Its hole is not part of the packed fish. A fish that moves to another PC looks again, which takes 0.2 s.
- When a bait is too far from its wreck, the explanation after the cast says `BelowThreshold`, because the contracts have no reason for it.
- They don't school or follow each other. They gather because they like the same places.
- The flounder's tail grips the water less than it should when it pulls on the spot, so a flounder on a short line pulls weakly. Left alone here so that its results don't change.

## Smooth dogfish and clearnose skate

Two fish of the open sand. Numbers and marks are in `FishSpecies.cs`, body outlines in `BodyPlan.cs`; [E] marks an estimate. Sources: next-three-fish.md in the project files (jersey-sea-life).

**Smooth dogfish** (id 10). It never lies still: it goes about 35 cm above the sand at 0.45 m/s. It feeds at 40 % of its full appetite in daylight and fully at night [E]; that it feeds mostly at night is measured. It finds food by scent: up the current, slower where the scent is strong, and sweeping back when it has swum past. To follow a scent it has to know where the water comes from. Its side line tells it that, or its eyes when it sees the bottom go by. On the hook it rolls about its long axis.

**Clearnose skate** (id 11). It lies on the sand, feeds day and night and hardly ever rises for a bait. It swims over the food, lies down on it for 3.5 s, and only then sucks it in with jerks. So the angler feels weight first and tugs later. A strike during the weight pulls the bait out from under it.

Neither has a sense for electric fields yet. Contracts version 7 has no source for them, and the trace never claims one.

### What the game has to do

1. Add ids 10 and 11 to `SpeciesId` in Core/Species.cs, with prices, names and models. 9 is the Atlantic salmon.
2. Call `Populate` for them. Suggested in the build sheet: 12 to 16 skates and 8 to 12 dogfish. Counts belong to the architecture thread.
3. The skate's position is the middle of its disc, 30 % of its length behind the tip of the nose, and the dogfish's is 42 % behind it. The models need their pivot there.
4. Nothing else. The packed bytes haven't changed, but every PC needs this build.

### Results, .NET outside Unity

| Dogfish and a squid scent in a channel, 3.5 cm/s | Found it within 2 minutes | Middle time |
|---|---|---|
| Light | 24 of 24 | 11 s |
| Dark | 24 of 24 | 22 s |
| Dark, without side line | 3 of 24 | |
| Light, without side line | 24 of 24 | 11 s |

Measured in real dogfish: all ten found it in about a minute in light and dark, 31 % in the dark without side line. Ours do a little worse there (12 %).

| One fish and a 12 cm squid strip, 60 s unless noted | Dogfish, of 40 | Skate, of 40 |
|---|---|---|
| Drifting by on the sand, day | 18 | 36 |
| Lying still for 5 minutes, day | 17 | 32 |
| Lying still for 5 minutes, night | 28 | 32 |
| Drifting 1.5 m up | 14 | 0 |
| Dragged at 1.2 m/s | 0 | 0 |
| A bait of 40 cm | 0 | 0 |
| A hard lure without scent | 13 | 32 |
| 5 C water, or little oxygen | 0 | 0 |

| Whole fights on the reef's own water, 8 each | Hook to net, middle (range) | Landed |
|---|---|---|
| Dogfish 0.9 kg | 23 s (23 to 26) | 8 |
| Dogfish 1.7 kg | 33 s (25 to 41) | 8 |
| Dogfish 2.6 kg | 49 s (44 to 66) | 8 |
| Dogfish 4 kg, slightly earlier settings | 87 s (75 to 106) | 8 |
| Skate 0.9 kg | 67 s (55 to 112) | 8 |
| Skate 1.7 kg | 103 s (88 to 163) | 8 |
| Skate 2.6 kg | 157 s (116 to 193) | 7, one still on after 260 s |

That angler reels at 420 rpm and eases off when the drag slips. Against a skate slow reeling is much better: at 70 rpm, with an easier drift, a 2.6 kg skate came up in 58 s. A skate struck 0.3 s after the bite was never hooked (0 of 8), after 5 s always.

Sea bass and flounder: 16 whole fights came out number for number as before.

### Known limits

- The skate's skeleton is that of a flatfish with wings: the wave runs along the disc, not along each wing. Its wings count as 46 % of its length wide instead of 65 %, because they bend and spill water [E]. It needs 12 small steps instead of 4, so a hooked skate's skeleton costs about three times as much as a flounder's. Not measured.
- A hooked dogfish rolls, but the line doesn't twist or wrap round it. The tackle has no such thing yet, nor wear on its rough skin.
- A dogfish that swims fast sees moving things blurred. That isn't in yet.
- A hard lure on the sand interests skates too much, perhaps. Tune `Curious` with the replay.
- A fish that can't tell where the current comes from no longer follows a scent. That holds for flounder and sea bass too, and happens only in the dark in water slower than 4 mm/s.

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
| The same, 1 m up | 27 |
| The same, 3 m up | 7 |
| Reeled in at 1.6 m/s | 0 |
| 35 cm long | 0 |
| Thick, easily seen line | 28 |
| Hard lure without smell | 27 |
| Water of 6 degrees | 0 |
| Very little oxygen | 0 |
| Murky water, slow drift, no scent | 10 |
| Murky water, slow drift, scent | 31 |

31 of 40 is for a bait that passes within half a metre of a resting fish. It is not a catch rate.

### Under a drifting boat

40 flounder a cell, bait straight below a boat that drifts at 0.3 m/s and heaves, an angler on deck. Water clarity follows workstream 01's formulas: dry day 1.1 NTU, murky day 3.3 NTU. At 1.5 NTU, the dry day until 30 December, the numbers for flounder at 9 to 20 m are the same. The reef has since become a tad clearer, 0.8 and 2.4 NTU, and the tests now use those; the numbers here were measured at 1.1 and 3.3.

| Depth | Dry day, no boat / boat | Murky day, no boat / boat |
|---|---|---|
| 5 m | 31 / 25 | 29 / 29 |
| 9 m | 31 / 31 | 29 / 29 |
| 12 m | 31 / 31 | 29 / 29 |
| 15 m | 31 / 31 | 28 / 28 |
| 20 m | 30 / 30 | 28 / 28 |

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

- Two species, both of the Jersey reef. The other fish keep their old behaviour.
- The skeleton of a hooked fish touches steel at its head, middle and tail only, so a tail fin can still poke into a sharp corner. The line itself isn't stopped by steel here; that belongs to workstream 02.
- Fish don't notice each other, apart from not sharing one hook.
- In the hooked body, water forces at large angles, or above 4 m/s, fall back to plain drag [E].

## Bluefish

Id 12. The first fish here that lives in open water, in a school, and has teeth. Numbers and marks are in `FishSpecies.cs`; jaw, endurance, hearing and speeds on the hook are estimates [E]. Sources: next-three-fish.md in the project files (jersey-sea-life).

**The school** (`Mind.Together`, `FishModule.Mates`). Each fish sees its mates as far as the water lets it, at most 7 m, or feels them with its side line at night within 3 body lengths. It keeps its gap, swims the way the others swim and closes up when they get ahead. No one leads. Fish of one `Populate` call share their home waters and know the same rounds: a new place within 140 m every 100 s [E]. So mates that lost each other meet again. They keep above the cold layer because cold water makes them swim up. Seeing mates feed makes a fish half as wary [E].

**The bite.** It takes fast bait by sight in daylight. A bait up to about 0.30 of its length goes in whole. Of a longer one it shears off the back end within 0.25 s and is gone, without touching the hook. `TryTakeBittenOff(anglerId, out share)` tells how much is missing.

**The teeth.** `TryTakeTeeth(anglerId, out work)` gives the work of the teeth on the leader since the last call, in N m. A swallowed hook leaves the leader across the whole row, a hook in the corner of the jaw 4.5 % of that [E]. Shaking the head and swimming away from the pull add to it. The tackle turns the work into a cut: `TackleModule.Teeth`, where 15 N m cuts 0.5 mm fluorocarbon [E] and 1 mm takes 60. No dice anywhere.

### What the game has to do

1. Add id 12 to `SpeciesId` in Core/Species.cs, with price, name and model. The pivot is 47 % of the length behind the nose.
2. In Reef/ReefSim.cs, after the fish's 60 Hz step, for each angler this PC runs: `if (Fish.TryTakeTeeth(id, out float work)) Rods.Teeth(id, work);`. Without this line bluefish never cut a leader.
3. Call `Populate` once for one school. The sheet suggests 20 to 40 fish; counts belong to the architecture thread. Two schools with the same centre would swim the same rounds.
4. Show the shortened bait after `TryTakeBittenOff`, if wanted. The rig itself doesn't get shorter yet.

### Results, .NET outside Unity

| School of 30, 10 minutes, two seeds each | Day | Night |
|---|---|---|
| Distance to the nearest mate, middle | 0.59 m | 1.05 to 1.08 m |
| Half of them within, from the middle of the school | 1.2 to 1.3 m | 2.7 to 2.9 m |
| Speed | 0.90 m/s | 0.58 m/s |
| Depth, middle (cold layer at 10 m) | 4.7 to 5.8 m | 4.9 to 5.6 m |

Four schools came within 25 m of the middle of their waters 5 to 9 times in an hour.

| A school of 12 starts 5 m away, 60 s | Schools with a bite, of 24 |
|---|---|
| Metal wound at 1.8 m/s, 6 m down | 24 |
| The same in thick water | 13 |
| The same at night | 12 |
| Metal hanging still | 0 |
| 12 cm squid strip drifting 6 m down | 24 |
| The same on the bottom, in the cold | 1 |

| Whole fights on the reef's own water, 0.5 mm fluorocarbon, 8 each | Hook to net, middle (range) | Landed |
|---|---|---|
| 1.8 kg, struck after 0.3 s, slightly earlier settings | 17 s (16 to 25) | 8 |
| 2.6 kg, struck after 0.3 s, slightly earlier settings | 27 s (23 to 44) | 8 |
| 4.5 kg, struck after 0.3 s | 177 s (169 to 203) | 7, one cut the leader |
| 2.6 kg, given line for 5 s | the 3 with a hook in the jaw: 37 to 58 s | 3; the 5 that swallowed it cut the leader in 14 to 20 s |

Smooth dogfish, skate, sea bass and flounder: 12 whole fights came out number for number as before.

### Known limits

- There are no small fish in the reef for the school to chase into the wreck.
- They don't jump on the hook.
- A long-shanked hook doesn't protect the leader yet. The rig has no shank length; the rod and line thread offered to add one.
- A school that sees a wrecked mate doesn't react to it, and fish of other kinds don't fear bluefish.

## The bottom a bait is seen against

`Senses.BottomColour` has the average colours of the drawn Jersey bottom since 2026-12-30 (docs/SEAFLOOR.md on branch jersey-seafloor): the sand is about a third darker than before. If the bottom's colours change again, change them here too. Casts among 40 fish, fish hooked per 32 casts, struck after 1 s:

| | Old colours | New colours |
|---|---|---|
| Flounder, old bottom | 17 | 19 |
| Flounder, new bottom | 22 | 23 |
| Sea bass, old bottom | 26 | 30 |
| Sea bass, new bottom | 29 | 27 |

These differences are within chance. Smooth dogfish, skate and bluefish: 12 of 12 each on the new bottom with either colours.

## How a fish holds itself, and the scrap on the sand

Two faults let fish stand on their heads. A fish that chewed measured its next aim from its own nose, a little lower each time. A free fish that turned round took the shortest way, over its nose. Now a fish turns sideways when it has more than 60 degrees to go, and one that chews stays near the level (`Fight.Level`). Steepest nose on the reef's own bottom, 40 trips: flounder up to 89 degrees before, 31 now. A sea bass that pushes into its hole may still stand steep for a moment (66 degrees seen).

Because of that the skate now swims the last half metre at its full pace, since it can't see a bait that is under it. A sea bass that has no hole carries its bait slowly when it is near its home.

`FishModule.SetClutter(ReadOnlySpan<float3>)` takes the pieces of scrap as x, z and radius. They are only drawn, so nothing else in the simulation knows them. Flounder and skates don't lie down on them, and one that finds itself on a piece shuffles off within 8 s. A fish after a bait takes no notice. The game has to call it before it stocks the reef. The pieces are the `Items` of the `ScatterData` on the objects named `Instanced SteelScrap0` to `2`: x, height, z, scale. Radius: 0.33, 0.48 and 0.25 m times the scale.

### How many bites get hooked

The automatic player of `-reeftest`, repeated outside Unity on the reef's own water with flounder: it strikes 1.1 s after the bite and lifts the rod from 43 to 78 degrees.

| Reel at the strike | Bites hooked |
|---|---|
| 70 rpm, as with the Lure Cam open | 21 of 42; before these changes 36 of 66 |
| 420 rpm, as without it | 22 of 27 |

At 70 rpm the drifting line is too slack for the lift alone, so the hook often doesn't get pressed in.

## Solid bodies

Fish push each other aside (`Bodies.cs`, `FishModule.Apart`). Each is a spindle with an oval section, thickest a third of the way back. Before, only a cruising school kept its distance, and fish after the same bait swam through each other. A hooked fish and a flat one that lies still don't give way; one under the sand isn't in the way. Eight schools of 12 round one bait: of the pairs within half a metre, 83 % were more than 2 cm in each other before, 3 % now (deepest 17 cm and 10 cm). `FishModule.Solid = false` switches it off for comparing.

A hooked fish could slip under a plate that stands on the sand, because the sand gives way under a fish that is pulled into it: 36 of 240 tries. A head pressed into the sand now meets the steel at the height of the sand: 0 of 240.

## Jigs: snaps that never counted

A fish closes its mouth on the middle of a bait. The rod code then put the hook, 5 to 7 cm further up on a long soft bait, into that mouth within one step. On a tight line that was a jerk of about 30 N, and the bait was out again in the same moment. Half to two thirds of all snaps at a worked jig were lost that way and nearly all at one held still. `TackleSim.SolveStep` now draws the hook in at 0.5 m/s [E].

Flounder that bite within 60 s, one fish at a time:

| | Before | Now |
|---|---|---|
| Six dressed jigs, worked, fish 1.5 m away | 81 of 360 | 143 of 360 |
| Three dressed jigs, worked, 1.5 m | 47 of 300 | 85 of 300 |
| The same three held still, 1.5 m | 9 of 300 | 75 of 300 |
| The same three, worked, 3.5 m | not measured | 82 of 180 |
| The same three held still, 3.5 m | not measured | 36 of 180 |
| Three-way rig as sold, worked, 1.5 m | 9 of 60 | 9 of 60 |

With the old way of turning, over the nose, fewer snaps were lost to the jerk (half instead of two thirds), so 112 of 360 bit. It was not better hunting: with the hook drawn in, the old way gives 162.

## Fish that jumped in the landing net

A netted fish sometimes moved 13 to 14 cm in a sixtieth of a second: 8 of 276 fights. Two causes, both in the mesh. A fish that lay folded in the bag was moved out of the mesh gently for 0.15 s and then put right all at once; now it is always moved no faster than 2.5 m/s on top of the net's own speed. And the mesh threw it back like steel, so that it bounced about in the bag at up to 10 m/s; now the mesh swallows most of the swing (`SpineInput.Swallow` [E]). 276 fights: no jump. 24 landings of 0.6 to 3 kg: no part more than 3 cm outside the bag, before in 3 frames.

### Fish that shot off when they fell back in

A fish that dropped back into the water could shoot off at 11 to 16 m/s for a moment. Dropping fish without rod or net showed it: 400 drops a kind in random positions with some muscle work made 52 flounder and 65 skates faster than their fall allows. Sea bass, dogfish and bluefish never did it.

Cause: water that has to move aside joins a body part's inertia when the part gets wet, but nothing slowed the part down for it, so the motion of that water was free. `Spine.Sub` now gives a part that is diving in the force that gets the water moving (only while the part is partly wet, so a fish under water moves exactly as before). `SpineTests.AFishThatFallsInDoesntComeOutFaster` checks it.

| | before | after |
|---|---|---|
| 400 swimming flounder / skates dropped in, faster than the fall allows | 52 / 65 | 0 / 0 |
| 400 limp flounder / skates | 14 / 8 | 0 / 2 (those two reach 2.6 to 4.1 m/s) |
| 24 flounder trips: bites, hooked | 26, 21 | 26, 21 |
| 120 whole fights, landed | 119 | 119 |
| middle fight: flounder 1 kg, flounder 2.5 kg, sea bass, dogfish, skate, bluefish | 28, 47, 16, 31, 79.5, 18.5 s | 26, 46, 16, 30, 79, 18 s |
| 227 net fights at close range: landed, middle, mean, slowest tenth from | 227, 35.2, 36.0, 48.0 s | 227, 35.8, 37.7, 52.6 s |
| time for a fish (cloud, no Burst) | about 0.035 ms a step | the same |

Known, not changed: a flounder thrashing in the lifted net, fully out of the water, can reach 6 to 7 m/s for a moment (2 of 227). It stays in the net.

## How a flounder travels, and how fish startle

In play the flounder seemed to hover, without a swimming motion or a startled burst. The cause: a free flounder went at one height (0.09 m) and one speed (0.40 m/s), started and stopped within a twentieth of a second, and fled at one steady speed. The picture bent it by a wave 1.75 body lengths long, so it looked like a plate.

**Now** (`FreeBody.Gait`, `FreeBody.Step`, `BodyPlan.Pose`):
- It beats its tail to rise, holds still, glides down, and does it again. Looking for food it stays 5 to 15 cm above the sand; on three of eight ways it goes up to 1.8 m. It gathers way over half a second and settles in about a second. Going into the sand it beats head and tail for 2.5 s.
- A startled fish bends into a C, shoots off and swims hard for a second. A flounder then goes on in bursts and glides that get slower. A sudden sight still makes it lie rigid first, as measured.
- It also darts away when a missed strike tears the bait out of its mouth (more than 5 N), and when a fish of three times its weight bumps into it.
- Free fish are bent by the same body wave as hooked ones, through `CopyJoints`. `FishDetail.Head` turns the head against the tail. Sea bass, dogfish and bluefish had about half the tail swing they should.
- `FishView.Ripple` lets the edge fins ripple while it crawls. The model has no fin bones, so four shapes are added to a copy of the mesh, which must be readable.

| Number | Kind | Source |
|---|---|---|
| Up to 1.8 m, glide 4.5 to 6.5 m at 34 to 64 cm/s; shuffles 5 to 15 cm up at 32 to 48 cm/s; buries in 1.5 to 3 s with 5 to 10 beats; crawls with waves of the edge fins | [M] | [Olla 1972](https://spo.nmfs.noaa.gov/sites/default/files/pdf-content/1972/704/olla.pdf) |
| Beats the tail going up, glides down without; 1.2 to 1.4 beats a second at 0.57 to 0.77 lengths a second | [R] Japanese flounder | [Kawabe](https://ouci.dntb.gov.ua/works/4NyqeEO7) |
| Body wave 0.74 lengths, tail tip about 0.12 lengths from side to side | [R] plaice | [Webb 2002](https://cob.silverchair.com/jeb/article-split/205/14/2125/9054/Kinematics-of-plaice-Pleuronectes-platessa-and-cod) |
| Fast start: first stage 63 ms, both 124 ms, 10 cm for a fish of 13.7 cm | [R] speckled sanddab | [Webb 1981](https://swfsc-publications.fisheries.noaa.gov/publications/CR/1981/8165.PDF) |
| How the start lengthens with size, top speeds, gentle start and stop, three of eight, size and pace of the fin ripple, 5 N, three times the weight | [E] | |

Results in the cloud: `SwimTests` (a glide carries it 3.2 m for each metre down at 0.47 m/s; startled it reaches 1.8 m/s in 0.25 s, a dogfish 2.4). Hook rate a bite with the fast reel 21 of 26 before, 23 of 25 now; with the slow one 24 of 58 and 24 of 52. Bites on the whole reef are in the table.

| Whole reef, 6 minutes, 500 fish, 16 rods | rounds | flounder bites a round before | now |
|---|---|---|---|
| first version of this change | 6 pairs | 19.5 | 13.3 (fewer in every pair) |
| with two faults fixed | 12 pairs | 17.6 | 16.6 (difference 1.0, uncertainty 0.9) |

The faults: a shuffling flounder tilted by up to 20 degrees, where plaice keep to about 4 (Webb 2002), and one that swam high up could not see a bait on the sand ahead of it, though real ones turn down to strike from there (Olla 1972). The gentle starts and the darts had no part in it.

In glass-clear water 5 m deep a boat overhead now costs a third of the bites (18 of 40, 27 without it, 23 before the fix). In New Jersey water it costs as little as before.

The packed fish changed: its mark is now `FSH7`, so every PC needs the same build.

Look at in Unity: a flounder crossing the sand (rises with beats, glides stiff, settles), its edge fins while it crawls slowly, a hull bang near one, and that the bend goes the right way: head and tail up off the sand in a flounder, to the side of the turn in the others.

## What a fish remembers of a bait it watches, 2026-12-31

A bait that pauses between two lifts used to be a dead thing at once, and one quick lift was "too fast" at once. A fish now carries two more numbers about the bait it watches: how alive it was, fading over 12 s [E], and how fast it goes, averaged over 1.2 s [E]. It knows a bait again that it left a moment ago. Both come only from what its senses reported. `LineShy` of the flounder is 0.5 instead of 1 [E]: anglers catch them on leaders of 30 lb and more. The table of baits for the flounder above has the new numbers; what moved is 1 m up (23 before), 3 m up (0) and murky water without scent (12).

The packed fish is 8 bytes longer and its mark is now `FSH8`, so every PC needs the same build. What it does to the pace of the fishing: "How many fish" in `REEF.md`.
