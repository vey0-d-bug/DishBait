# Sonar outside Unity

`test.sh` builds the game's own sonar code (`Scripts/Electronics`, `Sonar.compute`) with the tests in `Tests/Electronics` and runs them without Unity or a graphics card. The shader is compiled by Microsoft's DirectX shader compiler and really runs, through Vulkan. `UnityStandIn.cs` and `UnityMath.cs` stand in for the parts of Unity it uses.

Needs .NET 8 or newer and Vulkan. Without a graphics card, install Mesa's software driver (`apt install mesa-vulkan-drivers`).

- `test.sh --filter Arch` runs the tests with that word in the name.
- `REEF=<folder> OUT=<folder> test.sh --filter ReefPicture` drifts a boat over the real reef and writes both pictures as raw numbers. `REEF` is the output of `Tools/blender/build.py` with the parts `terrain` and `reef`.

Times measured here say nothing about a graphics card.
