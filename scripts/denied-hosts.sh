#!/usr/bin/env bash
# Usage (inside the container): scripts/denied-hosts.sh [host ...]
#
# Probes each host over HTTPS and reports whether the firewall lets it through.
# With no arguments it probes every hostname in the allowlist. Use it when Unity
# or Claude Code hangs: probe the host you suspect, then add it to
# .devcontainer/allowlist.txt, rebuild, and run "run-sandbox.sh recreate".
set -uo pipefail

ALLOWLIST=${ALLOWLIST:-/opt/sandbox/allowlist.txt}

if [ $# -gt 0 ]; then
  hosts=("$@")
else
  mapfile -t hosts < <(sed 's/#.*//;s/^[[:space:]]*//;s/[[:space:]]*$//' "$ALLOWLIST" | grep -vE '^$|^@')
fi

status=0
for h in "${hosts[@]}"; do
  # Any HTTP answer (even 403/404) means the connection got through.
  if curl -sS -o /dev/null --max-time 6 "https://$h" 2>/dev/null; then
    printf 'OK       %s\n' "$h"
  else
    code=$?
    if [ "$code" -eq 6 ]; then printf 'NO DNS   %s\n' "$h"; else printf 'BLOCKED  %s\n' "$h"; fi
    status=1
  fi
done
exit "$status"
