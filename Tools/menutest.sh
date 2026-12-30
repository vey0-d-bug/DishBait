#!/bin/bash
# Tools/menutest.sh   Opens and closes every menu in the built game with real key and mouse events.
if tasklist | grep -qi "Leviathan.exe"; then echo "the game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); timeout 240 python Tools/limited.py 36 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -screen-fullscreen 0 -screen-width ${1:-1280} -screen-height ${2:-720} -menutest -sector JerseyReef -name MenuTest -rw 2560 -rh 1440 -out "$ROOT/Logs/menus" -logFile "$ROOT/Logs/menutest.log"; echo "exit $?"; grep -E "\[LVN\] menu|Exception" Logs/menutest.log | uniq -c
