#!/usr/bin/env bash
# Friends on one reef, without Unity: real server, real clients and two or three real reef simulations in one process. Needs git, the .NET SDK 8 or newer, and numpy for the heights.
# Extra arguments go to NUnitLite, for example --test=Leviathan.Tests.FriendsTests. HEIGHTS: a jersey.lvh, made here if not set. MATHEMATICS: a checkout of Unity.Mathematics, fetched if not set.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; work="${FRIENDSTESTS_DIR:-${TMPDIR:-/tmp}/leviathan-friendstests}"; mkdir -p "$work"
maths="${MATHEMATICS:-$work/Unity.Mathematics}"; [ -d "$maths/src" ] || git clone -q --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics "$maths"
if [ -z "${HEIGHTS:-}" ]; then
  export HEIGHTS="$work/heights/world/jersey.lvh"
  [ -s "$HEIGHTS" ] || PYTHONDONTWRITEBYTECODE=1 python3 - "$root" "$work/heights" <<'PY' > /dev/null
import os, sys
sys.path.insert(0, sys.argv[1] + '/Tools/blender'); os.makedirs(sys.argv[2] + '/world', exist_ok=True)
import lvlib; lvlib.OUT = sys.argv[2]
import terrain; terrain.write_field('jersey')
PY
fi
P="$root/Assets/_Project"; S="$P/Scripts"; M="$maths/src/Unity.Mathematics"; export RESOURCES="$P/Resources"
cat > "$work/friendstests.csproj" <<C
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><RollForward>Major</RollForward><LangVersion>11.0</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems><InvariantGlobalization>true</InvariantGlobalization><Optimize>true</Optimize><NoWarn>CS8981;NU1701;CS0618;CS1591;CS1587;CS0649;CS0414;CS0169;CS0162;CS0219;CS0436;CS0108;CS0659;CS0660;CS0661</NoWarn></PropertyGroup>
  <ItemGroup><PackageReference Include="NUnitLite" Version="3.14.0" />
    <Compile Include="$M/**/*.cs" Exclude="$M/Properties/**;$M/PropertyAttributes.cs;$M/math_unity_conversion.cs;$M/obj/**" />
    <Compile Include="$S/Contracts/*.cs;$S/FishSim/*.cs;$S/Tackle/*.cs;$S/Landing/*.cs;$S/Reef/*.cs;$S/Core/*.cs;$S/Net/*.cs" />
    <Compile Include="$S/Water/*.cs" Exclude="$S/Water/WaterGpu.cs" />
    <Compile Include="$S/Feel/*.cs" Exclude="$S/Feel/FeelDevices.cs;$S/Feel/ReplayView.cs;$S/Feel/PadDevice.cs;$S/Feel/Sheet.cs" />
    <Compile Include="$P/Tests/Friends/*.cs;$S/Client/ReefFriends.cs;$P/Tests/EditMode/MultiplayerTests.cs;$root/Tools/fishtests/Program.cs;$root/Tools/landingtests/BurstStandIn.cs;$root/Tools/coretests/UnityStandIn.cs;$root/Tools/friendstests/StandIn.cs" /></ItemGroup>
</Project>
C
export STREAMING_ASSETS="$root/Assets/StreamingAssets"
cd "$work"; dotnet build friendstests.csproj -c Release -v q --nologo -o out > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -40; exit 1; }
exec dotnet out/friendstests.dll --noresult --noheader "$@"
