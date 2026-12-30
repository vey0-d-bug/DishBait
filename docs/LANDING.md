# Landing the fish

The end of a fight, on top of `tackle-physics` 13913e3 and `fish-senses` d06ed6e. A tired fish that sees the boat, or feels the net, runs once more. The angler brings a long-handled net in under it with their free hand and lifts it aboard. The hook can come out until then.

Code: `Scripts/Landing/` (assembly `Leviathan.Landing`), `Scripts/FishSim/LandingNet.cs`, and small changes in `FishModule`, `FishState` and `Mouth`. Tests: `Tests/Landing/`. Contracts version 4, unchanged. **Not compiled in Unity.**

## What the player does

| | Mouse and keyboard | Gamepad |
|---|---|---|
| Take the net, hold | F | West button (X, square) |
| Move the hoop over the water | mouse | right stick |
| Lift | left button | right trigger |
| Raise and lower the rod | as before | as before |

One hand holds the net, so the reel stands still while it is out. Reel the fish close first, then net it. Letting go of F puts the net away; a fish in it slides back out and is still on the hook. An option gives the net to a mate, so the player keeps both hands on the rod. AI anglers use the same mate.

## How it works

- **No rule says when a fish is caught.** The hoop is a real opening with a mesh bag behind it. Mouth, middle and tail of the fish each count as inside only if they passed through the hoop, and count as outside again when they leave the same way. The mesh pushes on the fish's skeleton through the wall contacts that steel already uses. Head and middle inside and the bag at the rail for 0.4 s: landed.
- **The net has weight.** The hand pulls with at most 130 N, water holds the mesh back, and a fish in the bag weighs what it weighs out of the water. The bag hangs square to the handle, so its opening faces the fish while the net reaches down.
- **The last run.** Below 0.45 of its fast muscle, a hooked fish within 4 m of the surface looks for the boat and for people with the same sight as a free fish. When it makes one out, it finds a last reserve and runs. The hoop or mesh touching it from outside does the same. Four times at most, each weaker. No dice, and it isn't told where the net is.
- **A hooked fish is more easily alarmed than a free one.** Since d06ed6e a free fish ignores a boat that only drifts overhead. A hooked fish close to the surface is being pulled towards the hull, so seeing it is enough.
- **Losing it.** The hook rules are unchanged: slack line lets it fall out, too much pull tears it out. A line reset or a break frees the fish. Once head and middle are in the bag the hook can't fall out any more (a simplification).
- **The boat is only read.** The net is worked out from the angler's seat and the boat's state, so it also works on a boat that another PC runs, and on foot.

## Joining it

1. Create `new LandingModule(context, tackleModule, fishModule)`. `ILandingContext` is `IWorldContext` plus `Anglers`, `CopyBoats` and `TryGetNetInput`. Tackle's context already has the first two.
2. In each 60 Hz tick: water, tackle, fish, **then landing**, then the fine steps. Landing ends the cast and removes the fish in that same tick, as step 6 of FISH_SENSES.md asks. Nothing else may call `Landed()`.
3. Once per frame, fill `NetButtons` from the devices, call `NetHands.Read`, and return the result from `TryGetNetInput`. While `Held` is true: pass the rod input through `NetHands.OneHanded`, don't turn the camera with the mouse or right stick, and don't let the left button or right trigger reel. F and the west button must not do anything else then.
4. The rod needs a real height control. `PlayerRig` holds the lift at .45 unless a fish is on, and a player leads a fish by raising and lowering the tip.
5. `Mate(anglerId, true)` for every AI angler, and for a player with the option on. Their rod must be led to the boat by whoever controls it.
6. `Landed` gives a `LandedFish` with the packed fish. Keep: use its weight, length and species. Release: `LandingModule.LetGo`.
7. Online: the module runs only the seats of its own PC. Send the `LandedFish` to the host reliably. The host removes its copy of that fish id, or calls `LetGo` for a release. Send `NetView` with the pose so that others see the net.
8. Draw from `TryGetNet` or `CopyNets`: hoop centre, turn, grip.
9. The fish packet changed. Its mark is now `FSH4`, so every PC needs the same build.

`FishingSession.Fight` still lands lake, river and fjord fish by itself, as today. Those species have no numbers for the new fish code yet. When one gets them and moves over, the net works for it without changes here.

## For rumble and sound (05)

`Raised` reports, per angler: NetOut, NetAway, Splash, LastRun, Touched, InTheBag, SlippedOut, Lost, Landed. `NetView.LoadN` is the weight in the net.

## Wish for the contracts

A `LandingNetState` record: AnglerId, hoop position, velocity, rotation, grip position, in hand, fish inside. Written by landing. Read by drawing (06), feel (05) and the network. Until then `NetView` carries the same.

## What was checked, outside Unity

`Tools/landingtests/run.sh` runs landing, fish and rod tests together on .NET with the real `Unity.Mathematics` source.

115 tests pass: 53 fish, 39 rod, 23 landing. The landing tests start with a real bite on the real rod, in 14 m of water, and end in the boat.

| Check | Result |
|---|---|
| Player with one hand on the rod, mouse and right stick, scripted | landed, both |
| Without the net | never landed |
| 24 fights, boat heaving 0.35 m and rolling 7 degrees, 0.6 to 4 kg, a mate at the net | 15 landed, all within 30 s at the boat; 9 lost, all after more than 39 s there |
| Fish that sees the boat | runs again; in the dark it doesn't |
| Angler on a boat run by another PC, fish sent over | landed |
| Net put down with the fish in it | fish back on the line |
| Line reset beside the boat | fish swims off, not landed |
| Released | swims down |

Nothing sets those odds. A long stay at the boat wears the hook hole and brings more slack.

Found on the way, and since fixed in `fish-senses` d06ed6e: `SpineTests.cs` would not have compiled in Unity, and a free flounder fled from a drifting boat before it could bite.

## Estimates to tune in play

Net size, reach (3 m from the shoulder), hand strength and water drag; the last reserve (0.45) and how it shrinks; mouse and stick speed; 0.4 s at the rail. A tired 1.4 kg flounder pulls 11 to 16 N, so on a drag of 26 N it takes no line and thrashes within reach. A lighter drag lets it go. That is a choice to make while playing.

## To check in Unity

1. It compiles, all assemblies resolve, and the `.meta` files import without clashes.
2. The tests in `Tests/Landing` pass in the editor, with Burst on and off. Those fights are long chains, so rounding may change how one ends.
3. **Net model:** hoop 0.64 m across, bag 0.75 m deep, handle 2.3 m. The bag should hang and bulge with the fish, wet and dry.
4. **Hand animation:** the free hand on the grip point, the other on the rod, the body leaning as the hoop goes out.
5. The net against the real hull. The hoop doesn't collide with the boat here, and a fish can pass under the hull.
6. How it feels with a mouse and a gamepad, and whether the camera shows fish and hoop together.

## Not in this version

A gaff, lifting small fish by the line, the net catching on hook or line, the line wrapping round the hull, and fish seeing the net before it touches them.
