# LEVIATHAN: The Living Waters

A fishing game for Windows PC, built in Unity 7 with the High Definition Render Pipeline. Fish live in a simulated ecosystem and remember the lures that hooked them. The line, rod, drag, tide and boats run on physics, and AI anglers fish next to you.

Every model, texture, landscape and sound is made by code in this repository or by our own Blender scripts. There are no bought or downloaded assets. The shape of the Jersey map comes from public-domain surveys by NOAA and the USGS, see [docs/MAP.md](docs/MAP.md).

![Jersey Shore: the drift rod in hand](docs/screenshots/11_jersey_drift_outfit.png)

## Places

| Place | What to fish for |
|---|---|
| Alpine Lake | Rainbow trout, grayling, char |
| Timberline Marina | Tackle shop, weigh-in table, fish market |
| Nordic Fjord | Cod, halibut and the Leviathan, in heavy seas |
| Chinook Run | Chinook salmon in fast water |
| Jersey Shore Reef | Summer flounder and black sea bass on the real Barnegat Light Reef, 3 miles off Barnegat Inlet, with its sunken tanks and boats, and with our own subway cars and steam locomotive in the middle |

## Play

You need Windows 10 or 11 and a graphics card with DirectX 12 ray tracing. It was developed on an RTX 5090, and nothing smaller has been tested.

| Script | What it does |
|---|---|
| `run_demo.cmd` | Starts the game with 16 AI anglers, open to your Steam friends |
| `run_server.cmd` | Starts a server on port 27960 that others on your network can join |
| `run_client.cmd <host> <name>` | Joins a server |

### With friends

Start Steam, then switch on "Steam friends" in the `Esc` menu. The game remembers the choice, and does not touch Steam before that. When a Steam friend is on the same map, your two games become one: there is no lobby and no invitation, and up to 8 people fit. The world with more people stays, or else the one that opened first. You keep your place, boat, gear and progress, and you only move over while your line is in. When the owner of the world leaves, everyone goes on in their own from the same spot.

`-nosteam` keeps Steam off whatever the menu says. Until the game has its own number on Steam, it shows up there as Valve's test game "Spacewar".

The game starts muted. Turn the sound on in the `Esc` menu, or start it with `-sound`.

### Controls

| Key | Action |
|---|---|
| Mouse | Look and aim |
| Hold and release left button | Cast. With the lure in the water, hold to reel. A held button soon reels fast, and eases off when a fish follows |
| Left button with a conventional reel | Drops the rig straight down. Hold to reel it back up |
| Right button | Strike. With no bite, a flick that hops the bait and draws fish. During a fight, hold to pump the rod. When hung up, tap to shake the rig loose |
| Mouse wheel, or `R` and `Shift`+`R` | Drag up and down |
| `W` `A` `S` `D` | Walk, also on deck. In the water: swim, and push against a dock to climb out |
| `Shift` / `Space` | Run / jump |
| Arrow keys | Drive the boat |
| `X` | Drop the anchor, or haul it back up |
| `T` | Tie up to a friend's boat next to yours, or cast off |
| `B` | Boat stereo on or off. `N` next song, `Shift`+`N` back, `-` and `=` volume. It plays your own MP3, OGG and WAV files; choose the folder in the Esc menu |
| `Q` | Reset the line. With a fish on, hold it to let the fish go |
| `C` | Lure camera, full screen: mouse looks round the lure, wheel zooms, and the reel turns slowly |
| `P` | Small picture of the lure in the corner, on or off |
| `V` | Third person |
| `Tab` | Tackle bench: rod, reel, line, lure, weight, leader |
| `M` | World atlas: travel, weather, market, leaderboard |
| `E` | Talk to somebody at the marina |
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
| `Esc` menu, Live marina chat | Answers made on your PC by a small language model (AI-generated dialogue), if the model is installed. Otherwise people say written lines |
| `-nodlss` | Starts without DLSS, which is on by default |
| `-rw 2560 -rh 1440` | Rendering size. The default is the window size |
| `-rtoff gi,refl,ao,shadow` | Turns single ray-traced effects off |
| `-oldmodels` | Shows the first versions of the rod, reel, lure, rig, trout and flounder |

DLSS Ray Reconstruction, DLSS 5 and live path tracing are **not** in this build.

## Pictures

All of these are 3840 x 2160, straight from the game, with ray tracing on and DLSS off.

| | |
|---|---|
| ![Alpine lake](docs/screenshots/01_alpine_lake_hero.png) Alpine lake | ![First-person casting](docs/screenshots/02_first_person_casting.png) First-person casting |
| ![Underwater bite](docs/screenshots/03_underwater_fish_bite.png) Underwater bite | ![Marina at dusk](docs/screenshots/04_mmo_hub_dock.png) Marina at dusk |
| ![Tackle bench](docs/screenshots/05_tackle_gear_workbench.png) Tackle bench | ![Storm at sea](docs/screenshots/06_stormy_deep_sea.png) Storm at sea |
| ![Trophy catch](docs/screenshots/07_trophy_catch_showcase.png) Trophy catch | ![Lake with gauges](docs/screenshots/08_fishing_mmo_hud.png) Lake with gauges |
| ![Jersey Shore](docs/screenshots/09_jersey_shore_reef.png) Jersey Shore | ![Subway car reef](docs/screenshots/10_subway_car_reef.png) Subway car reef |

They are compared with the reference pictures and scored in [docs/VISUAL_AUDIT.md](docs/VISUAL_AUDIT.md).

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
| `Tools/bodytest.sh` | Walks, jumps, swims, anchors and fishes with real key presses |
| `Tools/talktest.sh` | Talks to people at the marina, and measures frame time with the chat model off, idle and answering |
| `Tools/stereotest.sh` | Plays test tones in every format on the boat stereo, silently |
| `Tools/motiontest.sh` | Drops a rig and fights a fluke, and measures the drawn motion on every frame |
| `Tools/shots.sh all 2560 1440 <folder>` | Renders the audit views and measures frame rates |

Measurements and known problems are in [docs/BUILD_REPORT.md](docs/BUILD_REPORT.md).
