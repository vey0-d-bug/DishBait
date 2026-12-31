# The reef simulation in the game

`Scripts/Reef/ReefSim.cs` runs water, tackle, fish, landing net, sonar and feel on one clock. `Scripts/Client/ReefPlay.cs` connects it to the player. `Scripts/Reef/ReefAngler.cs` is the AI angler. **Not run in Unity yet.**

- **When it runs:** on the Jersey reef, alone or with friends in the same world, with the drift outfit and a sinker. Otherwise the older fishing runs and the screen says why. `-oldreef` switches it off.
- **Controls:** left button drops the rig and winds (on the way down a click slows the drop and holding stops it; a drop that is never slowed can tangle the reel), right button raises the rod, Ctrl lowers it, hold F for the net (mouse moves it, left button lifts), R and Shift+R drag, Q reset, Y replay of the last cast.
- **One sea:** `DrawnSea` looks up the drawn water round every boat once a frame, and rod, line, net and fish use it. `ReefWater`'s own waves only count without a picture, as in tests, and for how the swell stirs the bottom. If the lookup fails, they take over by themselves. Two PCs can draw waves that differ by about 9 cm. Each rod uses the sea its own player sees, so nobody's line is wrong for them; a friend's boat or net can sit that much off the water.
- **Clarity:** `ReefHaze` takes the distance a diver sees from `ReefWater` (`WaterClarity.DiverSight`), so rain and storms make the water murkier. Without it, `ReefHaze.SeeFeet` holds.
- **Server:** it repeats what the player's PC reports ten times a second (`FishingSession.Repeat`) and books the catch (`LandElsewhere`).
- **Friends:** see [Friends on one reef](#friends-on-one-reef).
- **Another kind of fish:** a `FishSpecies` with the number of its `SpeciesId` is enough. `ReefPlay.Stock` finds it by itself.

## Friends on one reef

Every PC runs its own player's rod, line, net and the fish on that hook, so a fight never waits for the network. One PC, the keeper, also runs the free fish and the AI anglers. It is whoever has fished this reef longest. The server says who it is, passes messages on without reading them, and books the catches.

| File | What it does |
| --- | --- |
| `Reef/ReefShare.cs` | everything the PCs tell each other, and who does what |
| `Reef/FriendLines.cs` | friends' baits, so that the keeper's fish sense them |
| `FishSim/FishModule.Friends.cs` | handing a fish over, taking it back, showing fish that run elsewhere |
| `Net/ReefRoom.cs` | the server's list of who fishes here, and its checks |
| `Client/ReefFriends.cs` | connects the two; `ReefPlay` only talks to this |

- **A bite:** a free fish takes a friend's bait on the keeper's PC and goes to the friend's PC at once, with its memory and tiredness. If the bait has moved more than 1 m by then, or a new cast has begun, the fish spits it out. When it gets off or is let go, it returns the same way.
- **What friends see:** fish within 32 m of you or of your bait (75 m near the surface or on a hook), friends' rods, lines, nets and hooked fish. A fish is only sent when the other PC would guess its place wrong by more than 3 cm.
- **The keeper leaves:** it hands every fish to the next in line. If its PC just dies, the next one keeps the fish it could see and fills up the rest. A keeper that says nothing for 6 s is replaced.
- **For other code:** `ReefShare.Moment` tells the others when a fish came aboard or was let go, where, and how heavy. Friends' splashes and sinkers arrive in the ordinary sound stream (`IFeedbackContext.Sounds`).
- **Network:** `Wire.Version` 20. Client messages 20 to 22, server messages 48 and 49, UDP 72 and 73.
- **The server trusts a player's PC about its own fight.** It checks who may speak for whom and that a catch is no heavier than its kind gets. That suits friends, not strangers.
- **Limits:** when the keeper's whole game quits in a fight, only the fish already on its catch screen is saved. A friend with the older tackle still fishes the older way beside you.

Tests: `Tests/Friends`, and `Tools/friendstests/run.sh` runs them without Unity, over the real server and client, with delay and loss. **Never run in Unity or on two PCs.**

## How many fish

`ReefPlay.Crowd` holds the numbers: 440 fish, in circles. Flounder: 150 within 40 m of the middle of the wrecks (4, 14), four patches of 40 on the sand (radius 30 m, 65 m out, turned by the world's seed) and 40 spread over 130 m. Sea bass: 90 at the wrecks. Goal: a first tap within about a minute of a good drop, and a clearly slower pace elsewhere.

Measured outside Unity in three worlds of eight minutes each, 1.1 NTU, boats drifting 0.3 m/s, one AI angler per boat:

| Where | Waiting per tap | Tap within a minute | Within two |
| --- | --- | --- | --- |
| over the wrecks | 2 minutes | 30 to 57 % of the drops | 73 to 84 % |
| on the sand, 60 m out | 3 to 5 minutes near a patch, none in the world where every boat missed them | 27 to 50 % near a patch | 50 to 72 % |
| 100 m out | no tap in 24 minutes | 0 | 0 |

- With the old numbers (44 flounder in a 130 m circle and 48 sea bass) 17 rods got 5 to 15 bites in ten minutes.
- Twice the fish gives only about a quarter more taps. A flounder can't keep up with a bait that drifts and hops, and fish that were pricked stay wary.
- Four rods on one boat get fewer taps each than one: the fish go back and forth between neighbouring baits.

## Known gaps

- Not measured: 17 rods (limit 1.5 ms on average, 4 ms at worst), the sonar on the graphics card (2.5 ms), the net model.
- To look at: hands on the raised and lowered rod, which way a hooked fish bends, net against hull, sonar screens on the console.
- Playing with friends has only been tested outside Unity: not how it looks, not two real PCs, not the frame time with a friend about.
