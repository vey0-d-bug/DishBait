#!/usr/bin/env bash
# Runs the fish tests without Unity. Needs the .NET SDK 8 or newer. Extra arguments go to NUnitLite, for example --test=Leviathan.Tests.FishSim.BiteTests
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; work="${FISHTESTS_DIR:-${TMPDIR:-/tmp}/leviathan-fishtests}"; mkdir -p "$work"
cat > "$work/fishtests.csproj" <<P
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><RollForward>Major</RollForward><LangVersion>9.0</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems><InvariantGlobalization>true</InvariantGlobalization><Optimize>true</Optimize><NoWarn>CS8981;NU1701</NoWarn></PropertyGroup>
  <ItemGroup><PackageReference Include="NUnitLite" Version="3.14.0" /><Compile Include="$root/Assets/_Project/Scripts/Contracts/*.cs;$root/Assets/_Project/Scripts/FishSim/*.cs;$root/Assets/_Project/Tests/FishSim/*.cs;$root/Tools/fishtests/*.cs" /></ItemGroup>
</Project>
P
cd "$work"; dotnet build fishtests.csproj -c Release -v q --nologo -o out > build.txt 2>&1 || { grep -E "error" build.txt | sort -u | head -30; exit 1; }
exec dotnet out/fishtests.dll --noresult --noheader "$@"
