#!/usr/bin/env bash
# Usage: scripts/review-pull.sh <base-ref> <head-ref>
#
# Run on the host before pulling agent work. Lists changes between two refs that
# can execute code on your machine or leak secrets. Exit 1 if anything needs a
# human look, 0 otherwise. Secret values are never printed, only file names.
set -euo pipefail

[ $# -eq 2 ] || { echo "usage: $0 <base-ref> <head-ref>" >&2; exit 2; }
cd "$(git rev-parse --show-toplevel)"
base=$1
head=$2

# Paths that run code or change what runs: Unity packages and Editor scripts,
# assembly definitions, hooks, agent config, CI, and the sandbox itself.
risky_re='(^|/)Packages/(manifest|packages-lock)\.json$|(^|/)Editor/|^\.githooks/|^\.git(attributes|modules)$|^\.devcontainer/|^scripts/|^tests/|^\.github/|^\.claude/|^\.mcp\.json$|\.asmdef$|\.asmref$|\.dll$|\.so$|\.exe$|\.bat$|\.sh$|\.ps1$'

# Files that should never be committed.
secret_path_re='\.credentials\.json$|\.ulf$|(^|/)\.env(\.|$)|(^|/)id_(rsa|ed25519)|\.pem$'

# Token and key shapes.
secret_re='sk-ant-[A-Za-z0-9_-]{20,}|gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{20,}|AKIA[0-9A-Z]{16}|-----BEGIN [A-Z ]*PRIVATE KEY-----'

mapfile -t files < <(git diff --name-only --diff-filter=ACMRT "$base" "$head")
found=0

if [ "${#files[@]}" -eq 0 ]; then
  echo "No changes between $base and $head."
  exit 0
fi

echo "Changed files: ${#files[@]}"
git diff --stat "$base" "$head" | tail -n 1

risky=$(printf '%s\n' "${files[@]}" | grep -E "$risky_re" || true)
if [ -n "$risky" ]; then
  found=1
  echo
  echo "REVIEW NEEDED: paths that can run code or change the sandbox:"
  echo "$risky" | sed 's/^/  /'
fi

badpath=$(printf '%s\n' "${files[@]}" | grep -E "$secret_path_re" || true)
if [ -n "$badpath" ]; then
  found=1
  echo
  echo "SECRET FILES: these should not be committed:"
  echo "$badpath" | sed 's/^/  /'
fi

leaks=$(printf '%s\0' "${files[@]}" | xargs -0 git grep -I -l -E "$secret_re" "$head" -- 2>/dev/null | sed 's/^[^:]*://' || true)
if [ -n "$leaks" ]; then
  found=1
  echo
  echo "POSSIBLE SECRETS in file contents (values not shown):"
  echo "$leaks" | sed 's/^/  /'
fi

exit "$found"
