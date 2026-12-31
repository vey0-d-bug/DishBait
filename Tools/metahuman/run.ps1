# Makes the test angler. Everything it writes goes to D:, and it stops only the Unreal it started itself.
param([string]$Name = "TestAngler", [string]$Preset = "Walter", [string]$Steps = "", [int]$Minutes = 60, [double]$MaxGB = 20,
      [string]$Engine = "$env:USERPROFILE\Epic Games\UE_5.9", [string]$Work = "D:\LeviathanBuilds\metahuman")
$ErrorActionPreference = "Stop"
if (Get-Process UnrealEditor, UnrealEditor-Cmd -ErrorAction SilentlyContinue) { throw "Unreal is already running. Not starting a second one." }
foreach ($d in "C", "D") { "{0}: {1:n0} GB free" -f $d, ((Get-PSDrive $d).Free / 1GB) }
if ((Get-PSDrive C).Free -lt 10GB) { throw "C: has less than 10 GB free." }
if ((Get-PSDrive D).Free -lt 40GB) { throw "D: has less than 40 GB free." }
$project = "$Work\project"; $out = "$Work\out\$Name"
New-Item -ItemType Directory -Force $project, $out, "$Work\cache", "$Work\zen" | Out-Null
Copy-Item "$PSScriptRoot\Anglers.uproject", "$PSScriptRoot\make_angler.py" $project -Force
Set-Item "env:UE-LocalDataCachePath" "$Work\cache"       # Unreal's caches would otherwise fill C:
Set-Item "env:UE-ZenSubprocessDataPath" "$Work\zen"
$env:ANGLER_NAME = $Name; $env:ANGLER_PRESET = $Preset; $env:ANGLER_OUT = $out
if ($Steps) { $env:ANGLER_STEPS = $Steps } else { Remove-Item env:ANGLER_STEPS -ErrorAction SilentlyContinue }
$log = "$out\unreal.log"
$arguments = "`"$project\Anglers.uproject`" -run=pythonscript -script=`"$project\make_angler.py`" -AllowCommandletRendering -nosplash -nosound -stdout -abslog=`"$log`""
$p = Start-Process "$Engine\Engine\Binaries\Win64\UnrealEditor-Cmd.exe" $arguments -PassThru -WindowStyle Hidden -RedirectStandardOutput "$out\stdout.txt"
$real = 0; $charged = 0; $end = (Get-Date).AddMinutes($Minutes)
while (-not $p.HasExited) {
    Start-Sleep 3; $p.Refresh(); if ($p.HasExited) { break }
    # Two numbers: memory that is really in use, and what Windows charges for, which can include graphics memory. The limit goes by the larger one.
    $real = [Math]::Max($real, $p.WorkingSet64 / 1GB); $charged = [Math]::Max($charged, $p.PrivateMemorySize64 / 1GB)
    if ([Math]::Max($real, $charged) -gt $MaxGB) { Stop-Process -Id $p.Id -Force; throw ("Stopped at the limit of {0} GB. Peaks: {1:n1} GB in use, {2:n1} GB charged by Windows." -f $MaxGB, $real, $charged) }
    if ((Get-Date) -gt $end) { Stop-Process -Id $p.Id -Force; throw "Stopped after $Minutes minutes." }
}
"Unreal ended with code {0}. Peaks: {1:n1} GB in use, {2:n1} GB charged by Windows." -f $p.ExitCode, $real, $charged
if (Test-Path "$out\report.json") { Get-Content "$out\report.json" -Raw } else { "No report was written. See $log" }
