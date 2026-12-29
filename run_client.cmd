@echo off
rem run_client.cmd [host] [name]
setlocal
set EXE=%~dp0Builds\Leviathan\Leviathan.exe
if not exist "%EXE%" (echo Build the game first: Tools\build_all.cmd & exit /b 1)
set HOST=%1
if "%HOST%"=="" set HOST=127.0.0.1
set NAME=%2
if "%NAME%"=="" set NAME=Angler
start "" "%EXE%" -client %HOST% -port 27960 -name %NAME%
