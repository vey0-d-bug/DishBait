# Landing the fish

The end of a fight, on top of `tackle-physics` 13913e3 and `fish-senses` d06ed6e. A tired fish that sees the boat, or feels the net, runs once more. The angler brings a long-handled net in under it with their free hand and lifts it aboard. The hook can come out until then.

Code: `Scripts/Landing/` (assembly `Leviathan.Landing`), `Scripts/FishSim/LandingNet.cs`, and small changes in `FishModule`, `FishState` and `Mouth`. Tests: `Tests/Landing/`. Contracts version 6, which adds `LandingNetState`. Tackle and fish still only use what version 4 has. **Not compiled in Unity.**

## What the player does

| | Mouse and keyboard | Gamepad |
|---|---|---|
| Take the net, hold | F | West button (X, square) |
| Move the hoop over the water | mouse | right stick |
| Lift | left button | right trigger |
| Raise and lower the rod | as before | as before |

One hand holds the net, so the reel stands still while it is out. Reel the fish close first, then net it. Letting go of F puts the net away; a fish in it slides back out and is still on the hook. An option gives the net to a mate, so the player keeps both hands on the rod. AI anglers use the same mate.

## How it works

- **No rule says when a fish is caught.** The hoop is a real opening with a mesh bag behind it. Mouth, middle and tail of the fish each count as inside only if they passed through the hoop, and count as outside again when they leave the same way. The mesh pushes on the fish's skeleton through the wall contacts that steel already uses. Middle and one end inside and the bag at the rail for 0.4 s: landed. Out of the water a rim can't hold a fish by one end, so a fish with only its head or tail in falls out. What is in the bag but not held is free to leave through the hoop; it counts again as soon as the middle and one end are in, and the mesh never moves a fish faster than a hand does.
- **The net has weight.** The hand pulls with at most 130 N, water holds the mesh back, and a fish in the bag weighs what it weighs out of the water. The bag hangs square to the handle, so its opening faces the fish while the net reaches down. Hands swing the hoop at 2 m/s at most, which is two hands 0.8 m apart moving 0.55 m/s on a 3 m lever; under water the drag of the mesh stops an arm at about the same speed. Held further out, it can't reach as deep.
- **The hoop bumps against the hull**, from the shape in `TryGetHull`, and reports `Knock`. The bag, the handle and the fish don't collide with the hull.
- **The last run.** Once it is tired (0.25 of its fast muscle left for a small fish, 0.6 for a trophy), a hooked fish within 4 m of the surface looks for the boat and for people with the same sight as a free fish. When it makes one out, it finds a last reserve and runs. The hoop or mesh touching it from outside does the same (`Fight.JabRuns`). The boat: once for a small fish, up to four times for a trophy, each weaker (`FishSpecies.LastRuns`, `LastReserve`). A fish that got more than 2.5 m down again can take fright at the boat again. The hoop gives a small fish one run more, so careful netting is quicker. No dice, and it isn't told where the net is.
- **A hooked fish is more easily alarmed than a free one.** Since d06ed6e a free fish ignores a boat that only drifts overhead. A hooked fish close to the surface is being pulled towards the hull, so seeing it is enough.
- **Losing it.** Slack line lets the hook fall out, too much pull tears it out, a worn line breaks. New: a swinging head works the hole wider. In the water only the pull above 0.4 of what the lip can carry does that (`Mouth.Rough`, `Mouth.Easy`), so a careful line costs next to nothing. Out of the water the fish hangs on the hook with its weight and every swing counts (`Mouth.Working`), so hauling it up without a net loses it. Also new: a hoop that hits the line or the head knocks on the hook (`LandingNet.Knock`). A hook that was swallowed holds far better than one in the lip. In the bag the hook no longer matters: when the line breaks or is reset, the fish stays in the net (`HookedView.LineGone`), can still be landed, and is free when it leaves the bag. Landing it then leaves the next cast alone.
- **The boat is only read.** The net is worked out from the angler's seat and the boat's state, so it also works on a boat that another PC runs, and on foot.

## Joining it

1. Create `new LandingModule(context, tackleModule, fishModule)`. `ILandingContext` is `IWorldContext` plus `Anglers`, `CopyBoats`, `TryGetNetInput` and `TryGetHull`. Tackle's context already has the first two. For the hull: `Length` and `Beam` are `WorldLayout.BoatLength` and `BoatBeam`, and the outline is the one in `DeckShape.Inside` without its 0.26 m of gunwale. Take `Gunwale` and `Keel` from the model.
2. In each 60 Hz tick: water, tackle, fish, **then landing**, then the fine steps. Landing ends the cast and removes the fish in that same tick, as step 6 of FISH_SENSES.md asks. Nothing else may call `Landed()`.
3. Once per frame, fill `NetButtons` from the devices, call `NetHands.Read`, and return the result from `TryGetNetInput`. While `Held` is true: pass the rod input through `NetHands.OneHanded`, don't turn the camera with the mouse or right stick, and don't let the left button or right trigger reel. F and the west button must not do anything else then.
4. The rod needs a real height control. `PlayerRig` holds the lift at .45 unless a fish is on, and a player leads a fish by raising and lowering the tip.
5. `Mate(anglerId, true)` for every AI angler, and for a player with the option on. Their rod must be led to the boat by whoever controls it.
6. `Landed` gives a `LandedFish` with the packed fish. Keep: use its weight, length and species. Release: `LandingModule.LetGo`.
7. Online (done by `ReefShare`): the module runs only the seats of its own PC. Send the `LandedFish` to the host reliably. The host removes its copy of that fish id, or calls `LetGo` for a release. `LandingModule` is an `ILandingNetSource`; send its `LandingNetState` with the pose so that others see the net. A net that is put away is in there for one more tick with `InHand` 0.
8. Draw from `LandingNetState`, or from `TryGetNet` for the player's own net in world space. See "The model".
   Whoever implements `IFeedbackContext` or `IRenderContext` gets the new member `Nets`.
9. The fish packet changed. Its mark was `FSH4` then and is `FSH7` now, so every PC needs the same build.

`FishingSession.Fight` still lands lake, river and fjord fish by itself, as today. Those species have no numbers for the new fish code yet. When one gets them and moves over, the net works for it without changes here.

## The model

![A flounder of 3 kg in the net](screenshots/12_landing_net_flounder.png)
![The wet yoke](screenshots/13_landing_net_yoke.png)

`Tools/blender/landing_net.py` builds everything from scratch, to the sizes in the code: hoop 0.64 m across, handle 2.3 m from hoop to grip, bag 0.75 m deep. No bought parts. It also runs without Blender installed, with `pip install bpy`.

```
python3 Tools/blender/landing_net.py -- GeneratedRaw/items/LandingNet      maps and model, about 10 minutes on 4 cores
python3 Tools/blender/landing_net_look.py <maps> <poses> <out.png> whole|yoke|grip|knots|fish
```

- **Parts:** hoop with the twine lashed round it, cast yoke with bolts, dented handle with a worn inch scale, foam grip, and a bag of diamond mesh where every knot is modelled, with one mended patch.
- **Maps:** 4096 x 4096 for each of the five materials, dry and wet: `NetHandle`, `NetFrame`, `NetGrip`, `NetTwine`, `NetCard`.
- **Detail levels:** 738,000, 176,000 and 5,400 triangles. In the last one the mesh is a cut-out picture.
- **Bones:** `Root` for hoop and handle, and `Bag_1_0` to `Bag_6_11`, one for each knot of `BagCloth`.
- **Getting it into the game:** `ItemForge` makes the prefab `NewLandingNet` from `GeneratedRaw/items/LandingNet`. It stops with a message if a bone isn't where `BagCloth` expects it, so wrong axes can't slip through. Fetch the built files from the project's shared folder, `landing-net/`, or run the script.
- **Drawing it:** `LandingNetModel` is on the prefab. Call `Show` once per drawn frame with the `NetView`, the fish from `TryGetCatch` while `Hold.Any`, the height of the water and the current; call `Hide` when the net is put away. It moves the bag and swaps dry for wet materials: wet from the first dip until 90 s after the last.
- **The drawn bag is only for the eye.** The fish feels the mesh in `LandingNet`. `BagCloth` hangs, trails in the current, and is pushed out wherever a part of the fish would stick through. With a fish in it, one net takes 0.4 ms a frame on one cloud core without Burst, 0.15 ms empty.

## For rumble and sound (05)

`Raised` reports, per angler: NetOut, NetAway, Splash, LastRun, Touched, InTheBag, SlippedOut, Lost, Landed, Knock (hoop against hull). `LandingNetState.LoadN` is the weight in the net.

## What was checked, outside Unity

`Tools/landingtests/run.sh` runs landing, fish and rod tests together on .NET with the real `Unity.Mathematics` source.

130 tests pass: 53 fish, 39 rod, 38 landing. The landing tests start with a real bite on the real rod, in 14 m of water, and end in the boat.

| Check | Result |
|---|---|
| Player with one hand on the rod, mouse and right stick, scripted | landed, both |
| Without the net | never landed |
| 24 fights, boat heaving 0.35 m and rolling 7 degrees, 0.6 to 4 kg, a mate at the net and a patient angler | 23 hooked, all 23 landed |
| The same with hands at 2.5 m/s and at 1.7 m/s, before the hook hole was softened | 20 landed and 3 lost (hook out, line worn through); 23 landed. The catch doesn't depend on a fast net |
| 5 fish with the hook in the lip, hauled out of the water on a locked drag, no net | all 5 lost, after 18 to 119 s |
| The same 5, the net swept at them | 3 lost, 2 still on after 120 s, none landed |
| Fastest hoop in the 24 fights | 3.2 m/s past the deck, with the boat's roll and the spring of the arm in it |
| Longest time a fish hung in a raised net without being landed | 1.0 s |
| The architecture review's fights on the real reef water: calm, storm, guest, with and without a solid hull | 29 of 33 landed. Hoop at most 3.8 m/s past the boat, fish hung for 1.4 s at most (these two measured on 056431b) |
| Its flounder of 3.5 to 7 kg, hook in the lip, brought up from 23 to 25 m | careful angler 6 of 7 up to the boat, rough one 5 of 7; whole fight with the net 6 of 9 landed |
| Hoop swept along a 3 m wide hull | never inside it, and the fish is still landed |
| Fish that sees the boat | runs again; in the dark it doesn't |
| Angler on a boat run by another PC, fish sent over | landed |
| Net put down with the fish in it | fish back on the line, or free if the line is gone |
| Line gone with the fish in the bag, with and without a new cast | landed, the new cast untouched |
| Line reset beside the boat | fish swims off, not landed |
| Released | swims down |

Nothing sets those odds. An earlier version of this page said 15 landed and 9 lost. That was wrong: the net was swinging at up to 9 m/s and more, a fish could hang in it by its tail for half a minute, and every test fish had swallowed the hook.

Found on the way, and since fixed in `fish-senses` d06ed6e: `SpineTests.cs` would not have compiled in Unity, and a free flounder fled from a drifting boat before it could bite.

## Estimates to tune in play

Net size, reach (3 m from the shoulder), hand strength, hand speed and water drag; how fast a swinging head widens the hole (0.04 out of the water; 0.1 above 0.4 of the lip's strength in it; watch the loss rate in the first fights in Unity) and how hard a hoop knocks (45 N per m/s); the last reserve (0.45) and how it shrinks; mouse and stick speed; 0.4 s at the rail. A tired 1.4 kg flounder pulls 11 to 16 N, so on a drag of 26 N it takes no line and thrashes within reach. A lighter drag lets it go. That is a choice to make while playing.

## To check in Unity

1. It compiles, all assemblies resolve, and the `.meta` files import without clashes.
2. The tests in `Tests/Landing` pass in the editor, with Burst on and off. Those fights are long chains, so rounding may change how one ends.
3. **Net model:** `ItemForge` runs through; the bag hangs and bulges with the fish; wet and dry; the picture-mesh of the last level doesn't flicker; what 738,000 skinned triangles cost up close.
4. **Hand animation:** the free hand on the grip point, the other on the rod, the body leaning as the hoop goes out.
5. The net against the real hull. A fish can still pass under and through it.
6. How it feels with a mouse and a gamepad, and whether the camera shows fish and hoop together.

## Not in this version

Netting a friend's fish, a gaff, lifting small fish by the line, the net catching on hook or line, the line wrapping round the hull, and fish seeing the net before it touches them.

## Pace of a fight

Small fish are quick, big ones are a battle. All of it is in `FishSpecies`, by weight against `TrophyKg` (flounder 4.5 kg, sea bass 2.3 kg), and counts only on the hook, so free fish and bites don't change.

- `Stamina`: how long the fast muscle lasts, 0.35 to 1.9 times `WhiteSeconds`.
- `LastRuns`, `LastReserve`: runs from the boat or the net.
- `TackleAssist.StopForNet`, on by default: with a fish on, winding stops with 1.3 rod lengths of line out. With less line, a raised rod lifts the fish out of the water and a lowered one holds it out of the net's reach.
- **For the game:** start the player's drag at .28 (about 5.5 lb) instead of .35, in `ReefPlay`. At .35 a trophy never takes line for long.

Checked with `Tools/fightbench`: the real reef water at 50 ft and a scripted player who reels, eases off when the drag slips and nets the fish alone. It isn't a person. The results are in its README.
