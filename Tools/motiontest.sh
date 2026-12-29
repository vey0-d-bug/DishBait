#!/bin/bash
# Tools/motiontest.sh   Drops a rig and fights a fluke in the built game, and measures the drawn motion frame by frame.
if tasklist | grep -qi "Leviathan.exe"; then echo "the game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); timeout 150 python Tools/limited.py 36 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -motiontest -sector JerseyReef -name MotionTest -rw 1920 -rh 1080 -logFile "$ROOT/Logs/motiontest.log"; echo "exit $?"; grep -E "\[LVN\] motion|Exception" Logs/motiontest.log | uniq -c
