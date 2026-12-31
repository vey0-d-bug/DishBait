#!/usr/bin/env bash
# run.sh <drops> <kind> ...: how long drops wait for their first tap. See README.md. Needs git, python3 with numpy and scipy, and the .NET SDK 8 or newer.
# SRC: the checkout to measure, this one if not set. HEIGHTS: a jersey.lvh, made here if not set. MATHEMATICS: a checkout of Unity.Mathematics, fetched if not set.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; export SRC="$(cd "${SRC:-$here/../..}" && pwd)"; work="${BITES_DIR:-${TMPDIR:-/tmp}/leviathan-bites/$(echo "$SRC" | cksum | cut -d' ' -f1)}"; mkdir -p "$work"
maths="${MATHEMATICS:-$work/../Unity.Mathematics}"; [ -d "$maths/src" ] || git clone -q --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics "$maths"
if [ -z "${HEIGHTS:-}" ]; then HEIGHTS="$work/heights/world/jersey.lvh"; [ -s "$HEIGHTS" ] || python3 "$here/heights.py" "$SRC" "$work/heights" > /dev/null; fi; export HEIGHTS
cd "$work"; cp "$here/bites.csproj" .; echo '<configuration><packageSources><clear/><add key="nuget" value="https://api.nuget.org/v3/index.json"/></packageSources></configuration>' > nuget.config # its own, because the repo's points at a folder of the Unity editor
dotnet build bites.csproj -c Release -v q --nologo -p:Src="$SRC" -p:Maths="$(cd "$maths/src" && pwd)" -p:Here="$here" -o out > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -30; exit 1; }
exec dotnet out/bites.dll "$@"
