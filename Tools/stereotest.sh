#!/bin/bash
# Tools/stereotest.sh   Plays test tones on the boat stereo in the built game. The game stays muted.
if tasklist | grep -qi "Leviathan.exe"; then echo "the game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); timeout 240 python Tools/limited.py 36 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -screen-fullscreen 0 -screen-width ${1:-1280} -screen-height ${2:-720} -stereotest -sector JerseyReef -name StereoTest -rw 2560 -rh 1440 -logFile "$ROOT/Logs/stereotest.log"; echo "exit $?"; grep -E "\[LVN\] stereo|Exception" Logs/stereotest.log | uniq -c
