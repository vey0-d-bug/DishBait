#!/bin/bash
# Tools/cycle.sh <out folder> [views] [w h] [stages]   One look-dev round: rebuild the asked stages, then render the views.
cd "$(dirname "$0")/.."; for s in ${5:-Assets Scenes Player}; do Tools/unity.sh $s -quit -executeMethod Leviathan.EditorTools.ProjectBuilder.$s | grep -v VBCS || exit 1; done
bash Tools/shots.sh "${2:-all}" "${3:-1920}" "${4:-1080}" "$1"
