# How long until the first tap

Every drop is a world of its own with the real water, wrecks, rod, line, rig and fish of the game, without Unity. Scripted hands let the rig down, slow it once, lift it every 4 to 9 s, let line out when the sinker hangs, and tie on a new rig after a snag. The same seed always gives the same drop, so an old and a new build can be compared drop by drop. A script is not a person.

    bash Tools/bites/run.sh 40 spawn wreck                      # 40 drops of each kind
    FIRST=200 LIMIT=200 bash Tools/bites/run.sh 20 edge between # other seeds, stop a drop after 200 s
    SRC=<other checkout> bash Tools/bites/run.sh 40 spawn wreck # another branch, with its own map

Kinds, joined with `+` as in `wreck+rain`:

- Where: `spawn` where your boat starts, `wreck` 2 to 8 m from steel, `edge` 45 m from the middle, `patch` on a patch of flounder, `between` on the sand between two patches, `far` 100 m out.
- How: `still` never lifted, `high` 3 m up, `busy` lifted every 2 s, `jig` a bucktail.
- When and who: `rain`, `dusk`, `night`, `slack` no tide, `crew` sixteen AI anglers fish too.

Settings: `LIST=1` a line for every drop, `WHY=1` what the fish said, `WHY=2` every thought with its time and distance, `THREADS=2`. `MORE=SummerFlounder=1.5` puts in more fish and `TRY=SummerFlounder.LineShy=0.8` tries a number of a `FishSpecies`, both without a build.

It needs git, the .NET SDK 8 or newer and python3 with numpy and scipy, and fetches Unity.Mathematics. `HEIGHTS=<jersey.lvh>` skips making the heights. A drop costs about 0.17 s of one core for each simulated second. Results: "How many fish" in `docs/REEF.md`.
