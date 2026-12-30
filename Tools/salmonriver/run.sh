#!/usr/bin/env bash
# Salmon in the real Big Falls river, with the real fly rod, without Unity. Needs the .NET SDK 8, git, and Python with numpy for the ground.
# run.sh life [m3/s]     60 salmon for 15 minutes: where they lie, how they leap, whether anything goes wrong
# run.sh fights [m3/s]   whole fights from the places where an angler can stand
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; work="${SALMONRIVER_DIR:-${TMPDIR:-/tmp}/leviathan-salmonriver}"; mkdir -p "$work"
maths="${MATHEMATICS:-$work/Unity.Mathematics}"; [ -d "$maths/src" ] || git clone -q --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics "$maths"
[ -f "$work/bigfalls.lvh" ] || python3 "$root/Tools/water/bigfalls.py" "$work/bigfalls.lvh" "$work/bottom.bytes"
cp "$root/Tools/salmonriver/salmonriver.csproj" "$work/"; cd "$work"
dotnet build salmonriver.csproj -c Release -v q --nologo -o out -p:Root="$root" -p:Maths="$maths" > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -30; exit 1; }
exec dotnet out/salmonriver.dll "$work/bigfalls.lvh" "$root/Assets/_Project/Resources/Water" "$@"
