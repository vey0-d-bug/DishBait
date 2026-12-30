#!/usr/bin/env bash
# Runs the tests of the player's arms without Unity, with the real Unity.Mathematics source. Needs git and the .NET SDK 8 or newer.
# "run.sh --poses <file>" writes the arms in all their poses as text, for the cloth simulation and for pictures. Other arguments go to NUnitLite.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; work="${ARMTESTS_DIR:-${TMPDIR:-/tmp}/leviathan-armtests}"; mkdir -p "$work"
maths="${MATHEMATICS:-$work/Unity.Mathematics}"; [ -d "$maths/src" ] || git clone -q --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics "$maths"
P="$root/Assets/_Project"
cat > "$work/armtests.csproj" <<X
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><RollForward>Major</RollForward><LangVersion>9.0</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems><InvariantGlobalization>true</InvariantGlobalization><Optimize>true</Optimize><NoWarn>CS8981;NU1701;CS0618;CS1591;CS1587</NoWarn></PropertyGroup>
  <ItemGroup><PackageReference Include="NUnitLite" Version="3.14.0" />
    <Compile Include="$maths/src/Unity.Mathematics/**/*.cs" Exclude="$maths/src/Unity.Mathematics/Properties/**;$maths/src/Unity.Mathematics/PropertyAttributes.cs;$maths/src/Unity.Mathematics/math_unity_conversion.cs;$maths/src/Unity.Mathematics/obj/**" />
    <Compile Include="$P/Scripts/Client/ArmData.cs;$P/Scripts/Client/ArmSolver.cs;$P/Scripts/Client/ArmHold.cs;$P/Scripts/Client/FishHang.cs;$P/Tests/EditMode/ArmTests.cs;$root/Tools/armtests/*.cs;$root/Tools/landingtests/BurstStandIn.cs" /></ItemGroup>
</Project>
X
cd "$work"; dotnet build armtests.csproj -c Release -v q --nologo -o out > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -30; exit 1; }
exec dotnet out/armtests.dll "$@"
