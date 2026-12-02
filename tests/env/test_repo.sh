#!/usr/bin/env bash
# Tests for .gitattributes: binaries go to Git LFS, Unity text assets do not.
# Runs entirely in a temp repo. Usage: bash tests/env/test_repo.sh
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
fail=0
pass() { echo "PASS: $1"; }
bad() { echo "FAIL: $1"; fail=1; }

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

git init -q "$tmp/attr"
cp "$ROOT/.gitattributes" "$tmp/attr/" 2>/dev/null || true
for f in x.blend x.fbx x.glb x.psd x.png x.wav x.unitypackage; do
  if [ "$(git -C "$tmp/attr" check-attr filter -- "$f" | awk '{print $NF}')" = "lfs" ]; then
    pass "LFS tracks $f"
  else
    bad "LFS tracks $f"
  fi
done
for f in Assets/Foo.cs Assets/Foo.unity Assets/Foo.prefab; do
  if [ "$(git -C "$tmp/attr" check-attr filter -- "$f" | awk '{print $NF}')" != "lfs" ]; then
    pass "LFS leaves $f as text"
  else
    bad "LFS leaves $f as text"
  fi
done

exit "$fail"
