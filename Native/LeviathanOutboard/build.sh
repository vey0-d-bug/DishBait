#!/bin/bash
# Tests the outboards and builds LeviathanOutboard.dll into the game. Needs g++ for Windows: "apt install g++-mingw-w64-x86-64", or MSYS2 on Windows.
set -e; cd "$(dirname "$0")"; OUT=../../Assets/_Project/Plugins/x86_64/LeviathanOutboard.dll; T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
g++ -std=c++17 -O2 -Wall -Wextra -pthread test.cpp -o "$T/test" && "$T/test"
${CXX_WIN:-x86_64-w64-mingw32-g++-posix} -std=c++17 -O3 -Wall -Wextra -DNDEBUG -D_WIN32_WINNT=0x0A00 -shared -static -s -Wl,--no-insert-timestamp plugin.cpp -o "$OUT"
sha256sum "$OUT"
