#!/bin/bash
# Makes everything about the water of Big Falls: the ground, the current at low, normal and high river, and the checks. Needs the .NET 8 SDK or newer, and python3 with numpy. No Unity.
#   Tools/water/bigfalls.sh
# About half an hour on 4 cores. Set WATER_WORK to a folder of your choice, and levels that are finished stay finished when you start it again; delete the folder after a change of the ground.
# The heights go to Assets/StreamingAssets/World/bigfalls.lvh, like those of the other places, and the rest to Assets/_Project/Resources/Water.
set -e
here=$(cd "$(dirname "$0")" && pwd); root=$here/../..; out=$root/Assets/_Project/Resources/Water; world=$root/Assets/StreamingAssets/World; work=${WATER_WORK:-$(mktemp -d)}; mkdir -p "$out" "$world" "$work"
cd "$work" # away from the repository's global.json, which asks for Unity 7's SDK
dotnet build "$here/water.csproj" -c Release -v q --nologo -o "$work/bin" -p:BaseIntermediateOutputPath="$work/obj/"
python3 "$here/bigfalls.py" "$world/bigfalls.lvh" "$out/bigfalls_bottom.bytes"
for q in 40 70 100; do [ -f "$work/level$q" ] || dotnet "$work/bin/water.dll" falls "$world/bigfalls.lvh" "$work" $q ${1:-180} ${2:-180}; done
dotnet "$work/bin/water.dll" falls-pack "$world/bigfalls.lvh" "$work" 40,70,100 "$out/bigfalls_river.bytes"
dotnet "$work/bin/water.dll" falls-method; dotnet "$work/bin/water.dll" falls-cube 8
dotnet "$work/bin/water.dll" falls-check "$world/bigfalls.lvh" "$out"
