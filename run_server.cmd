@echo off
rem Dedicated server on port 27960, reachable from the local network. Add -localonly to stay on this PC.
setlocal
set EXE=%~dp0Builds\Leviathan\Leviathan.exe
if not exist "%EXE%" (echo Build the game first: Tools\build_all.cmd & exit /b 1)
echo Server log: %~dp0Builds\server.log
"%EXE%" -batchmode -nographics -server -port 27960 -bots 16 -logFile "%~dp0Builds\server.log" %*
