@echo off
rem Living Server Mode: a private server with 16 AI anglers, and you.
setlocal
set EXE=%~dp0Builds\Leviathan\Leviathan.exe
if not exist "%EXE%" (echo Build the game first: Tools\build_all.cmd & exit /b 1)
start "" "%EXE%" -sector AlpineLake -name Angler %*
