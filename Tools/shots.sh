#!/bin/bash
# Tools/shots.sh <list or all> <width> <height> <out folder>   Renders audit views from the built player.
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); mkdir -p "$4"
timeout ${LVN_TIMEOUT:-420} python Tools/limited.py 36 "$ROOT/Builds/Leviathan/Leviathan.exe" -screen-fullscreen 0 -screen-width 480 -screen-height 270 -shots "$1" -rw $2 -rh $3 -out "$ROOT/$4" -logFile "$ROOT/Logs/shots.log"; echo "exit $?"
grep -E "\[LVN\]|Exception|rror:|NullRef" Logs/shots.log | sort | uniq -c | sort -rn | head -n 25
