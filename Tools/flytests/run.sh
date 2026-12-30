#!/usr/bin/env bash
# Runs the fly line, fly cast and rod tests without Unity, with the real Unity.Mathematics source. Needs git and the .NET SDK 8 or newer.
# Extra arguments go to NUnitLite, for example --test=Leviathan.Tackle.Tests.FlyTests. Set MATHEMATICS to a checkout of Unity.Mathematics to skip the download.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; work="${FLYTESTS_DIR:-${TMPDIR:-/tmp}/leviathan-flytests}"; mkdir -p "$work"
maths="${MATHEMATICS:-$work/Unity.Mathematics}"; [ -d "$maths/src" ] || git clone -q --depth 1 https://github.com/Unity-Technologies/Unity.Mathematics "$maths"
P="$root/Assets/_Project"
cat > "$work/flytests.csproj" <<X
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><RollForward>Major</RollForward><LangVersion>9.0</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems><InvariantGlobalization>true</InvariantGlobalization><Optimize>true</Optimize><NoWarn>CS8981;NU1701;CS0618;CS1591;CS1587</NoWarn></PropertyGroup>
  <ItemGroup><PackageReference Include="NUnitLite" Version="3.14.0" />
    <Compile Include="$maths/src/Unity.Mathematics/**/*.cs" Exclude="$maths/src/Unity.Mathematics/Properties/**;$maths/src/Unity.Mathematics/PropertyAttributes.cs;$maths/src/Unity.Mathematics/math_unity_conversion.cs;$maths/src/Unity.Mathematics/obj/**" />
    <Compile Include="$P/Scripts/Contracts/*.cs;$P/Scripts/Tackle/*.cs;$P/Tests/EditMode/Tackle/*.cs;$root/Tools/fishtests/Program.cs;$root/Tools/landingtests/*.cs" /></ItemGroup>
</Project>
X
cd "$work"; dotnet build flytests.csproj -c Release -v q --nologo -o out > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -30; exit 1; }
exec dotnet out/flytests.dll --noresult --noheader "$@"
