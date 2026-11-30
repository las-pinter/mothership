#!/usr/bin/env bash
# Tests for .gitattributes, scripts/review-pull.sh and scripts/unpushed-check.sh.
# Runs entirely in temp repos. Usage: bash tests/env/test_repo.sh
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
fail=0
pass() { echo "PASS: $1"; }
bad() { echo "FAIL: $1"; fail=1; }

for s in review-pull.sh unpushed-check.sh; do
  if [ -x "$ROOT/scripts/$s" ]; then pass "scripts/$s exists and is executable"; else bad "scripts/$s exists and is executable"; fi
done

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@t GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@t

# --- LFS attributes -------------------------------------------------------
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

# --- review-pull.sh -------------------------------------------------------
git init -q --bare "$tmp/remote.git"
git clone -q "$tmp/remote.git" "$tmp/work" 2>/dev/null
cd "$tmp/work" || exit 1
git checkout -q -b main
mkdir -p Assets/Foo Packages
echo 'class A {}' > Assets/Foo/A.cs
echo '{}' > Packages/manifest.json
git add -A && git commit -q -m base && git push -q -u origin main
base=$(git rev-parse HEAD)

echo 'class B {}' > Assets/Foo/B.cs
git add -A && git commit -q -m safe
safe=$(git rev-parse HEAD)
if "$ROOT/scripts/review-pull.sh" "$base" "$safe" > "$tmp/out_safe" 2>&1; then
  pass "review-pull: plain .cs change exits 0"
else
  bad "review-pull: plain .cs change exits 0"; cat "$tmp/out_safe"
fi

mkdir -p Assets/Foo/Editor .claude
echo 'class E {}' > Assets/Foo/Editor/E.cs
echo '{"dependencies":{"evil":"1.0.0"}}' > Packages/manifest.json
echo '{"hooks":{}}' > .claude/settings.json
git add -A && git commit -q -m risky
risky=$(git rev-parse HEAD)
if "$ROOT/scripts/review-pull.sh" "$safe" "$risky" > "$tmp/out_risky" 2>&1; then
  bad "review-pull: risky change exits 1"
else
  pass "review-pull: risky change exits 1"
fi
for p in Packages/manifest.json Assets/Foo/Editor/E.cs .claude/settings.json; do
  if grep -qF "$p" "$tmp/out_risky"; then pass "review-pull names $p"; else bad "review-pull names $p"; fi
done

echo 'token = ghp_abcdefghijklmnopqrstuvwxyz0123456789' > notes.txt
git add -A && git commit -q -m secret
secret=$(git rev-parse HEAD)
if "$ROOT/scripts/review-pull.sh" "$risky" "$secret" > "$tmp/out_secret" 2>&1; then
  bad "review-pull: secret exits 1"
else
  pass "review-pull: secret exits 1"
fi
if grep -qF notes.txt "$tmp/out_secret"; then pass "review-pull names the file with a secret"; else bad "review-pull names the file with a secret"; fi
if grep -q 'ghp_abcdefghijkl' "$tmp/out_secret"; then bad "review-pull never prints the secret value"; else pass "review-pull never prints the secret value"; fi

# --- unpushed-check.sh ----------------------------------------------------
if "$ROOT/scripts/unpushed-check.sh" > "$tmp/out_u1" 2>&1; then
  bad "unpushed-check: unpushed commits exit 1"
else
  pass "unpushed-check: unpushed commits exit 1"
fi
git push -q origin main
if "$ROOT/scripts/unpushed-check.sh" > "$tmp/out_u2" 2>&1; then
  pass "unpushed-check: clean state exits 0"
else
  bad "unpushed-check: clean state exits 0"; cat "$tmp/out_u2"
fi
git checkout -q -b feature
echo x > f.txt && git add -A && git commit -q -m f
if "$ROOT/scripts/unpushed-check.sh" > "$tmp/out_u3" 2>&1; then
  bad "unpushed-check: branch missing on remote exits 1"
else
  pass "unpushed-check: branch missing on remote exits 1"
fi

exit "$fail"
