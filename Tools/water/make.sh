#!/bin/bash
# Works out the reef's currents and bottom types and puts them in Assets/_Project/Resources/Water. Needs the .NET 8 SDK or newer, and python3 with numpy. No Unity.
#   Tools/water/make.sh [heights.lvh] [cell size in metres] [averaging, in passes of the water through the box]
# Set WATER_WORK to a folder of your choice, and a run that was stopped goes on from its last save (every 5 minutes) when you start it again.
# The game's own build writes the heights to Assets/StreamingAssets/World/jersey.lvh. Rerun this when the Jersey seabed or a wreck's place or shape changes. 0.42 takes about 15 minutes on 4 cores, 0.3 about an hour.
set -e
here=$(cd "$(dirname "$0")" && pwd); root=$here/../..; heights=$(realpath "${1:-$root/Assets/StreamingAssets/World/jersey.lvh}"); out=$root/Assets/_Project/Resources/Water; work=${WATER_WORK:-$(mktemp -d)}; mkdir -p "$out" "$work"
cd "$work" # away from the repository's global.json, which asks for Unity 7's SDK
echo '<configuration><packageSources><clear /><add key="nuget" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>' > "$work/nuget.config"  # not the repository's, which looks for Unity's own packages
dotnet build "$here/water.csproj" -c Release -v q --nologo -o "$work/bin" -p:BaseIntermediateOutputPath="$work/obj/" -p:RestoreConfigFile="$work/nuget.config"
python3 "$here/bottom.py" "$out/jersey_bottom.bytes"
dotnet "$work/bin/water.dll" bake "$heights" "$work/jersey_flow.bytes" "${2:-0.3}" "${3:-2}"
cp "$work/jersey_flow.bytes" "$out/jersey_flow.bytes"
dotnet "$work/bin/water.dll" check "$heights" "$out"
