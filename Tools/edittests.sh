#!/bin/bash
# Tools/edittests.sh [EditMode|PlayMode]   Runs one test platform and prints the totals. Old results are removed first, so a compile error cannot look like a pass.
cd "$(dirname "$0")/.."; P="${1:-EditMode}"; R="Logs/$P.xml"; rm -f "$R"
bash Tools/unity.sh "$P" -runTests -testPlatform "$P" -testResults "$(pwd -W)/$R"; [ -f "$R" ] && python Tools/testreport.py "$R" || echo "NO RESULTS: the run did not finish"
