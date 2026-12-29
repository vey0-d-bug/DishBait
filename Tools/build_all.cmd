@echo off
rem Rebuilds everything from code: meshes, landscapes, textures, audio, scenes and the player.
setlocal
cd /d "%~dp0.."
if "%UNITY_EDITOR%"=="" set UNITY_EDITOR=C:\Program Files\Unity\Hub\Editor\7000.0.0b2\Editor\Unity.exe
if "%BLENDER%"=="" set BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe
if not exist Logs mkdir Logs
"%BLENDER%" -b --factory-startup --python Tools\blender\build.py -- GeneratedRaw || goto :fail
for %%S in (Configure Textures Assets Scenes Validate Player) do (
  echo == %%S
  python Tools\limited.py 36 "%UNITY_EDITOR%" -batchmode -quit -projectPath "%CD%" -logFile "%CD%\Logs\%%S.log" -executeMethod Leviathan.EditorTools.ProjectBuilder.%%S || goto :fail
)
echo Done: Builds\Leviathan\Leviathan.exe
exit /b 0
:fail
echo Failed. See the Logs folder.
exit /b 1
