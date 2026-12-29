#!/usr/bin/env bash
# Builds the sonar with its tests outside Unity and runs them. Any arguments go to "dotnet test", such as --filter Arch.
set -uo pipefail; cd "$(dirname "$0")"; export XDG_RUNTIME_DIR="${XDG_RUNTIME_DIR:-/tmp}" TESTINGPLATFORM_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build --nologo -v q > /tmp/sonar-build.txt 2>&1 || { grep -E "error" /tmp/sonar-build.txt | sed 's/ \[.*//' | sort -u; exit 1; }
dotnet test --no-build --nologo -v q --logger "console;verbosity=normal" "$@" 2>&1 | tr -d "\000" | grep -avE "^\s+at (NUnit|System|InvokeStub)|^\s*$|NUnit|Test run|Starting|A total|Stack Trace" ; exit "${PIPESTATUS[0]}"
