#!/bin/bash
# Tools/bodytest.sh   Walks, jumps, swims and fishes in the built game with real key presses, and checks the body, the anchor and the Lure Cam.
if tasklist | grep -qi "Leviathan.exe"; then echo "the game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); timeout 400 python Tools/limited.py 36 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -oldreef -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -bodytest -sector JerseyReef -name BodyTest -out "$ROOT/Logs/body" -rw 1920 -rh 1080 -logFile "$ROOT/Logs/bodytest.log"; echo "exit $?"; grep -E "\[LVN\] body|Exception" Logs/bodytest.log | uniq -c
