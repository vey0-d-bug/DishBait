#!/bin/bash
# Tools/talktest.sh   Talks to people at the marina in the built game, and measures the frame time with the chat helper off, idle and answering.
if tasklist | grep -qi "Leviathan.exe"; then echo "the game is open: not starting a test next to it"; exit 3; fi
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); timeout 420 python Tools/limited.py 36 "$ROOT/Builds/${LVN_BUILD:-Leviathan}/Leviathan.exe" -nosteam -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -talktest -sector TimberlineMarina -name TalkTest -out "$ROOT/Logs/talk" -rw 2560 -rh 1440 -logFile "$ROOT/Logs/talktest.log"; echo "exit $?"; grep -E "\[LVN\] (talk|marina)|Exception" Logs/talktest.log | uniq -c
