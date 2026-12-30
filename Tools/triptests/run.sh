#!/usr/bin/env bash
# Whole salmon trips on the real Big Falls river, cast to net, without Unity. Needs git and the .NET SDK 8 or newer.
# TRIP_BED is the river's bed file, bigfalls.lvh, which is not in git: make it with Tools/water/bigfalls.py. MATHEMATICS can point to a checkout of Unity.Mathematics.
# run.sh build; run.sh one KG SEED FLOW [print] [strip] [tight]; run.sh all [SEEDS] [KG ...]
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; work="${TRIPTESTS_DIR:-${TMPDIR:-/tmp}/leviathan-triptests}"; mkdir -p "$work"; export TRIP_ROOT="$root"; export TRIP_BED="${TRIP_BED:-$root/Assets/StreamingAssets/World/bigfalls.lvh}"
maths="${MATHEMATICS:-$work/Unity.Mathematics}"; [ -d "$maths/src" ] || git clone -q --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics "$maths"; P="$root/Assets/_Project/Scripts"
cat > "$work/triptests.csproj" <<X
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><RollForward>Major</RollForward><LangVersion>10.0</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems><InvariantGlobalization>true</InvariantGlobalization><Optimize>true</Optimize><NoWarn>CS8981;CS0618;CS0649;CS1591;CS1587</NoWarn></PropertyGroup>
  <ItemGroup><Compile Include="$maths/src/Unity.Mathematics/**/*.cs" Exclude="$maths/src/Unity.Mathematics/Properties/**;$maths/src/Unity.Mathematics/PropertyAttributes.cs;$maths/src/Unity.Mathematics/math_unity_conversion.cs;$maths/src/Unity.Mathematics/obj/**" />
    <Compile Include="$P/Contracts/*.cs;$P/Tackle/*.cs;$P/FishSim/*.cs;$P/Landing/*.cs;$P/Water/*.cs;$P/Core/Bathymetry.cs;$P/Core/Environment.cs;$P/Core/WorldLayout.cs;$P/Core/Rng.cs;$root/Tools/landingtests/BurstStandIn.cs;$root/Tools/triptests/*.cs" Exclude="$P/Water/WaterGpu.cs;$P/Water/RiverGpu.cs" /></ItemGroup>
</Project>
X
(cd "$work"; dotnet build triptests.csproj -c Release -v q --nologo -o out > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -30; exit 1; })
case "${1:-all}" in
  build) ;;
  one) shift; exec dotnet "$work/out/triptests.dll" "$@" ;;
  all) shift || true; n="${1:-4}"; shift || true; for kg in ${@:-1.5 2.5 4 6 10}; do for ((i = 1; i <= n; i++)); do echo "$kg $i 70"; done; done | DOTNET_TieredPGO=0 xargs -P "$(nproc)" -L 1 dotnet "$work/out/triptests.dll" | sort -n ;;
esac
