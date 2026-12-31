#!/usr/bin/env bash
# Runs the tests of the rules, the shop, the server and online play without Unity, on a stand-in for UnityEngine. Needs git and the .NET SDK 8 or newer.
# Extra arguments go to NUnitLite, for example --test=Leviathan.Tests.LimitTests. Set MATHEMATICS to a checkout of Unity.Mathematics to skip the download.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; work="${CORETESTS_DIR:-${TMPDIR:-/tmp}/leviathan-coretests}"; mkdir -p "$work"
maths="${MATHEMATICS:-$work/Unity.Mathematics}"; [ -d "$maths/src" ] || git clone -q --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics "$maths"
P="$root/Assets/_Project"
cat > "$work/coretests.csproj" <<C
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><RollForward>Major</RollForward><LangVersion>11.0</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems><InvariantGlobalization>true</InvariantGlobalization><Optimize>true</Optimize><NoWarn>CS8981;NU1701;CS0618;CS1591;CS1587;CS0649;CS0414;CS0169</NoWarn></PropertyGroup>
  <ItemGroup><PackageReference Include="NUnitLite" Version="3.14.0" />
    <Compile Include="$maths/src/Unity.Mathematics/**/*.cs" Exclude="$maths/src/Unity.Mathematics/Properties/**;$maths/src/Unity.Mathematics/PropertyAttributes.cs;$maths/src/Unity.Mathematics/math_unity_conversion.cs;$maths/src/Unity.Mathematics/obj/**" />
    <Compile Include="$P/Scripts/Contracts/*.cs;$P/Scripts/Tackle/*.cs;$P/Scripts/Core/*.cs;$P/Scripts/Net/*.cs;$P/Tests/EditMode/CoreTests.cs;$P/Tests/EditMode/DriftTackleTests.cs;$P/Tests/EditMode/MultiplayerTests.cs;$P/Tests/EditMode/BoatAndLimitTests.cs;$root/Tools/fishtests/Program.cs;$root/Tools/landingtests/BurstStandIn.cs;$root/Tools/coretests/UnityStandIn.cs" /></ItemGroup>
</Project>
C
export STREAMING_ASSETS="$root/Assets/StreamingAssets"
cd "$work"; dotnet build coretests.csproj -c Release -v q --nologo -o out > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -30; exit 1; }
exec dotnet out/coretests.dll --noresult --noheader "$@"
