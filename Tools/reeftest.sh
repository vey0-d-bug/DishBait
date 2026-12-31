#!/bin/bash
# Tools/reeftest.sh [-oldreef]   Plays one trip with the new fishing of the Jersey reef in the built game, muted, takes pictures and measures. With -oldreef only the frame rate of the older fishing.
if tasklist | grep -qiE "^(Leviathan|deadlock|project8|cs2)"; then echo "a game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); 
# Silent twice over: the game mutes itself, and this mutes it in Windows and notes the loudest level it sent out. The limits: 10 GB of PC memory in use, 26 GB on the whole graphics card, and 40 seconds of hanging.
rm -f Logs/reefsound.log; pwsh -NoProfile -File Tools/quiet.ps1 Leviathan 900 "$ROOT/Logs/reefsound.log" 1 & QUIET=$!; trap 'kill $QUIET 2>/dev/null' EXIT; sleep 3
LVN_MEMLOG="$ROOT/Logs/reefmem.csv" timeout 900 python Tools/gamelimit.py 10 26 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -reeftest -sector JerseyReef -name ReefTest -out "$ROOT/Logs/reef" -rw 2560 -rh 1440 $LVN_ARGS -logFile "$ROOT/Logs/reeftest.log" "$@"; echo "exit $?"; grep -E "\[LVN\] (reef|sonar)|Exception|rror" Logs/reeftest.log | cut -c1-260 | uniq -c | head -70
echo "sound the game sent out, before Windows muted it:"; tail -1 Logs/reefsound.log
