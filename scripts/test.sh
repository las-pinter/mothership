#!/usr/bin/env bash
# Run the Unity tests in batchmode and exit non-zero on any problem.
#
# Usage: scripts/test.sh [EditMode] [PlayMode]   (default: both)
#
# Environment:
#   UNITY_EDITOR   Path to the Unity Editor binary. Default: the Hub install of the
#                  version in ProjectSettings/ProjectVersion.txt.
#   TEST_TIMEOUT   Seconds per platform before the run counts as hung. Default: 600.
#   RESULTS_DIR    Where results XML and logs go. Default: <repo>/TestResults.
#
# A platform fails when Unity exits non-zero, when no results file is written
# (compile error, crash), when the run reports anything but Passed, or when it
# ran zero tests (a misconfigured test assembly would otherwise pass silently).
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")"
EDITOR="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/$VERSION/Editor/Unity}"
TIMEOUT="${TEST_TIMEOUT:-600}"
RESULTS="${RESULTS_DIR:-$ROOT/TestResults}"

if [ $# -eq 0 ]; then
  set -- EditMode PlayMode
fi

if [ ! -x "$EDITOR" ]; then
  echo "FAIL: Unity Editor not found at $EDITOR (version $VERSION). Set UNITY_EDITOR." >&2
  exit 1
fi
mkdir -p "$RESULTS"

status=0
for platform in "$@"; do
  case "$platform" in
    EditMode|PlayMode) ;;
    *) echo "FAIL: unknown test platform '$platform' (use EditMode or PlayMode)" >&2; exit 1 ;;
  esac

  xml="$RESULTS/$platform.xml"
  log="$RESULTS/$platform.log"
  rm -f "$xml"
  echo "== $platform: running (timeout ${TIMEOUT}s)"
  timeout "$TIMEOUT" "$EDITOR" -batchmode -nographics -projectPath "$ROOT" \
    -runTests -testPlatform "$platform" -testResults "$xml" -logFile "$log"
  code=$?

  if [ "$code" -eq 124 ]; then
    echo "FAIL: $platform hung for ${TIMEOUT}s; log: $log"
    status=1
    continue
  fi
  if [ ! -f "$xml" ]; then
    echo "FAIL: $platform wrote no results (exit $code); log: $log"
    grep -E 'error CS[0-9]+' "$log" | sort -u | head -20
    status=1
    continue
  fi

  run="$(grep -o '<test-run [^>]*>' "$xml" | head -1)"
  result="$(sed -n 's/.* result="\([^"]*\)".*/\1/p' <<<"$run")"
  total="$(sed -n 's/.* total="\([0-9]*\)".*/\1/p' <<<"$run")"
  passed="$(sed -n 's/.* passed="\([0-9]*\)".*/\1/p' <<<"$run")"
  failed="$(sed -n 's/.* failed="\([0-9]*\)".*/\1/p' <<<"$run")"
  echo "== $platform: result=$result total=$total passed=$passed failed=$failed (exit $code)"

  if [ "$code" -ne 0 ] || [ "$result" != "Passed" ]; then
    echo "FAIL: $platform; results: $xml"
    grep -o '<test-case [^>]*result="Failed"[^>]*>' "$xml" | sed -n 's/.* fullname="\([^"]*\)".*/  failed: \1/p'
    status=1
  elif [ "${total:-0}" -eq 0 ]; then
    echo "FAIL: $platform ran 0 tests; check the test assembly definitions"
    status=1
  fi
done

if [ "$status" -eq 0 ]; then
  echo "OK: all tests passed"
fi
exit "$status"
