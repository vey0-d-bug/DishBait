#!/bin/bash
# Builds LeviathanPad.dll into the game. Needs g++ for Windows: "apt install g++-mingw-w64-x86-64", or MSYS2 on Windows.
set -e; cd "$(dirname "$0")"; OUT=../../Assets/_Project/Plugins/x86_64/LeviathanPad.dll; mkdir -p "$(dirname $OUT)"; T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
g++ -std=c++17 -O2 -Wall -Wextra -pthread test.cpp -o "$T/test" && "$T/test"
${CXX_WIN:-x86_64-w64-mingw32-g++} -std=c++17 -O2 -Wall -Wextra -Wno-missing-field-initializers -Wno-misleading-indentation -DNDEBUG -D_WIN32_WINNT=0x0A00 -fno-exceptions -fno-rtti -shared -static -s -Wl,--no-insert-timestamp pad.cpp -o "$OUT" -lsetupapi -lhid -lole32 -lavrt -luuid -lcfgmgr32
sha256sum "$OUT"
