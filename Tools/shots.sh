#!/bin/bash
# Tools/shots.sh <list or all> <width> <height> <out folder>   Renders audit views from the built player.
if tasklist | grep -qi "Leviathan.exe"; then echo "the game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); mkdir -p "$4"
timeout ${LVN_TIMEOUT:-$([ "$1" = all ] && echo 420 || echo 90)} python Tools/limited.py 36 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -screen-fullscreen 0 -screen-width 480 -screen-height 270 -shots "$1" -rw $2 -rh $3 -out "$ROOT/$4" ${LVN_ARGS:--nodlss} -logFile "$ROOT/Logs/shots.log"; echo "exit $?"
grep -E "\[LVN\]|Exception|rror:|NullRef" Logs/shots.log | sort | uniq -c | sort -rn | head -n 25
