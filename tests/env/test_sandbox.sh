#!/usr/bin/env bash
# Run on the HOST after: scripts/run-sandbox.sh build && scripts/run-sandbox.sh up
# Usage: bash tests/env/test_sandbox.sh
set -uo pipefail

NAME=${NAME:-mothership}
REPO=${REPO:-las-pinter/mothership}
fail=0
ok() { echo "PASS: $1"; }
no() { echo "FAIL: $1"; fail=1; }
agent() { docker exec -u agent "$NAME" "$@"; }
must_pass() { local n=$1; shift; if "$@" >/dev/null 2>&1; then ok "$n"; else no "$n"; fi; }
must_fail() { local n=$1; shift; if "$@" >/dev/null 2>&1; then no "$n"; else ok "$n"; fi; }

inspect() { docker inspect -f "$1" "$NAME" 2>/dev/null; }

must_pass "docker daemon is rootless" bash -c "docker info 2>/dev/null | grep -qi rootless"
must_pass "container is running" bash -c "[ \"$(inspect '{{.State.Running}}')\" = true ]"
must_pass "container is not privileged" bash -c "[ \"$(inspect '{{.HostConfig.Privileged}}')\" = false ]"
must_pass "no-new-privileges is set" bash -c "echo '$(inspect '{{.HostConfig.SecurityOpt}}')' | grep -q no-new-privileges"
must_pass "only bind mount is the deploy key" \
  bash -c "[ \"$(inspect '{{range .Mounts}}{{if eq .Type "bind"}}{{.Destination}} {{end}}{{end}}' | xargs)\" = /run/deploy_key ]"

must_pass "GPU visible (RTX 4070)" bash -c "docker exec -u agent $NAME nvidia-smi | grep -q 'RTX 4070'"
must_pass "agent is not root" bash -c "[ \"\$(docker exec -u agent $NAME id -u)\" != 0 ]"
must_pass "agent has no capabilities" \
  bash -c "[ \"\$(docker exec -u agent $NAME awk '/CapEff/ {print \$2}' /proc/self/status)\" = 0000000000000000 ]"
must_fail "agent cannot change the firewall" agent iptables -F

must_pass "GitHub is reachable" agent curl -fsS --max-time 10 https://api.github.com/zen
must_fail "example.com is blocked" agent curl -fsS --max-time 5 https://example.com

must_pass "deploy key installed with mode 600" \
  bash -c "[ \"\$(docker exec -u agent $NAME stat -c %a /home/agent/.ssh/id_ed25519)\" = 600 ]"
must_pass "git over ssh reaches the repo" agent git ls-remote "git@github.com:${REPO}.git"

exit "$fail"
