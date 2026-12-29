#!/bin/bash
# Usage: Tools/unity.sh <log name> <unity args...>   Runs the editor in batch mode, at low priority and with a memory ceiling.
cd "$(dirname "$0")/.."; ROOT=$(pwd -W); n=$1; shift; mkdir -p Logs
UNITY="${UNITY_EDITOR:-C:/Program Files/Unity/Hub/Editor/7000.0.0b2/Editor/Unity.exe}"
python Tools/limited.py "${LVN_MEM_GB:-36}" "$UNITY" -batchmode -projectPath "$ROOT" -logFile "$ROOT/Logs/$n.log" "$@"; r=$?
echo "exit $r"; grep -E "error CS|: error |Shader error|^\[LVN\]|Exception:|Crash!!!|Compilation failed|error\(s\)" "Logs/$n.log" | sort | uniq -c | sort -rn | head -${LINES_MAX:-60}
exit $r
