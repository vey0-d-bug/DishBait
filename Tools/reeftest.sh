#!/bin/bash
# Tools/reeftest.sh [-oldreef]   Plays one trip with the new fishing of the Jersey reef in the built game, muted, takes pictures and measures. With -oldreef only the frame rate of the older fishing.
if tasklist | grep -qiE "^(Leviathan|deadlock|project8|cs2)"; then echo "a game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); timeout 900 python Tools/limited.py 20 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -reeftest -sector JerseyReef -name ReefTest -out "$ROOT/Logs/reef" -rw 2560 -rh 1440 $LVN_ARGS -logFile "$ROOT/Logs/reeftest.log" "$@"; echo "exit $?"; grep -E "\[LVN\] (reef|sonar)|Exception|rror" Logs/reeftest.log | cut -c1-260 | uniq -c | head -70
