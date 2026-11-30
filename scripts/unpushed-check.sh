#!/usr/bin/env bash
# Usage: scripts/unpushed-check.sh
#
# Exit 1 if any local branch has commits that are not on the remote. Run inside
# the container before stopping or recreating it: the clone lives in a Docker
# volume that the agent (or a mistake) can wipe.
set -euo pipefail

cd "$(git rev-parse --show-toplevel)"
remote=${REMOTE:-origin}
git fetch -q "$remote" 2>/dev/null || echo "warning: could not fetch $remote, comparing against last known state" >&2

status=0
while read -r branch; do
  if git show-ref --verify --quiet "refs/remotes/$remote/$branch"; then
    count=$(git rev-list --count "$remote/$branch..$branch")
  else
    # Branch not on the remote: count commits not reachable from any remote branch.
    count=$(git rev-list --count "$branch" --not --remotes="$remote")
  fi
  if [ "$count" -gt 0 ]; then
    echo "UNPUSHED: $branch has $count commit(s) not on $remote"
    status=1
  fi
done < <(git for-each-ref --format='%(refname:short)' refs/heads)

[ "$status" -eq 0 ] && echo "All local branches are on $remote."
exit "$status"
