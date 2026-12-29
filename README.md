# LEVIATHAN: The Living Waters

A fishing game for Windows PC, built in Unity 7 with the High Definition Render Pipeline. Fish live in a simulated ecosystem and remember the lures that hooked them. The line, rod, drag, tide and boats run on physics, and AI anglers fish next to you.

Every model, texture, landscape and sound is made by code in this repository or by our own Blender scripts. There are no bought or downloaded assets.

## Places

| Place | What to fish for |
|---|---|
| Alpine Lake | Rainbow trout, grayling, char |
| Timberline Marina | Tackle shop, weigh-in table, fish market |
| Nordic Fjord | Cod, halibut and the Leviathan, in heavy seas |
| Chinook Run | Chinook salmon in fast water |
| Jersey Shore Reef | Summer flounder and black sea bass over sunken subway cars and a steam locomotive |

## Play

You need Windows 10 or 11 and a graphics card with DirectX 12 ray tracing. It was developed on an RTX 5090, and nothing smaller has been tested.

| Script | What it does |
|---|---|
| `run_demo.cmd` | Starts the game with a private server and 16 AI anglers |
| `run_server.cmd` | Starts a server on port 27960 that others on your network can join |
| `run_client.cmd <host> <name>` | Joins a server |

The game starts muted. Turn the sound on in the `Esc` menu, or start it with `-sound`.

### Controls

| Key | Action |
|---|---|
| Mouse | Look and aim |
| Hold and release left button | Cast. With the lure in the water, hold to reel |
| Left button with a conventional reel | Drops the rig straight down. Hold to reel it back up |
| Right button | Strike. During a fight, hold to pump the rod. When hung up, tap to shake the rig loose |
| Mouse wheel, or `R` and `Shift`+`R` | Drag up and down |
| `W` `A` `S` `D` | Walk, also on deck |
| Arrow keys | Drive the boat |
| `C` | Lure camera |
| `V` | Third person |
| `Tab` | Tackle bench: rod, reel, line, lure, weight, leader |
| `M` | World atlas: travel, weather, market, leaderboard |
| `K` / `L` | Keep and sell, or release a landed fish |
| `G` | Help another angler with the Leviathan |
| `H` | Gauges on or off |
| `Esc` | Close a menu, or open the pause menu |

### Bottom fishing in short

- The Jersey boat lends you a 7 ft boat rod with a conventional reel. Your own rod is back in hand when you leave.
- One click lets the rig down. When the sinker lands, the boat's drift drags it along the sand.
- The tide pushes on your line, and a thick line catches more of it. The tackle bench shows how many ounces hold bottom right now.
- Too light and the rig lifts off the sand, away from the flounder. Too heavy and you feel fewer bites.
- Braid is strong and easy to see. A fluoro leader hides it and takes the wear near the hook.
- Steel saws through line. A rig that hangs up can be shaken loose, or lost if you pull too hard.

## Graphics

Ray-traced global illumination, reflections, ambient occlusion and sun shadows; simulated water with caustics; volumetric clouds and fog; subsurface scattering; rain on the lens; DLSS upscaling.

| Option | Effect |
|---|---|
| `Esc` menu | Ray tracing on or off, DLSS on or off |
| `-nodlss` | Starts without DLSS, which is on by default |
| `-rw 2560 -rh 1440` | Rendering size. The default is the window size |
| `-rtoff gi,refl,ao,shadow` | Turns single ray-traced effects off |
| `-oldmodels` | Shows the first versions of the rod, reel, lure, rig, trout and flounder |

DLSS Ray Reconstruction, DLSS 5 and live path tracing are **not** in this build.

## How it is made

```
Assets/_Project/Scripts/Core    Simulation without graphics: fish, tackle, line, sea, boats, weather, economy
Assets/_Project/Scripts/Net     Server, client, protocol and the AI anglers
Assets/_Project/Scripts/Client  Rendering, camera, menus, audio
Assets/_Project/Scripts/Editor  The forge: builds textures, materials, meshes, scenes and the game
Assets/_Project/Tests           EditMode and PlayMode tests
Tools/blender                   Landscapes, plants, buildings, boats, fish and people
```

The server decides everything that matters: bites, tension, catches and prices. Clients send what the player does and draw what comes back, over TCP for events and UDP for movement. Single player runs the same server inside the game.

### Build it yourself

You need Unity 7000.0.0b2, Blender 5.2, Python 3 and about 40 GB of free disk space. The build used up to 27 GB of memory and was made on a PC with 64 GB.

```
Tools\build_all.cmd
```

The result is `Builds\Leviathan\Leviathan.exe`. The generated files are several gigabytes and are not in the repository.

The newer rod, reel, lure, rig, trout and flounder come from a separate set of Blender scripts that is not in this repository yet. Without their files in `GeneratedRaw/items`, the build uses the first versions of those models.

### Checks

| Script | What it checks |
|---|---|
| `Tools/edittests.sh EditMode` | Simulation, tackle, sea, boats, economy, server rules |
| `Tools/edittests.sh PlayMode` | Two clients and a server staying in step |
| `Tools/menutest.sh` | Every menu, with real key presses and clicks |
| `Tools/motiontest.sh` | Drops a rig and fights a fluke, and measures the drawn motion on every frame |
| `Tools/shots.sh all 2560 1440 <folder>` | Renders the audit views and measures frame rates |

Measurements and known problems are in [docs/BUILD_REPORT.md](docs/BUILD_REPORT.md).
