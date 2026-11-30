#!/usr/bin/env bash
# Default-deny egress firewall for the sandbox. Runs as root.
#
# Usage: init-firewall.sh [init|refresh]
#   init     (default) build rules and the allowed-address chain, then self-test
#   refresh  re-resolve the allowlist and refill the allowed-address chain
#
# Env: ALLOWLIST (default /opt/sandbox/allowlist.txt)
#      ALLOW_INPUT_TCP_PORTS  space-separated inbound ports, e.g. "6901" for the desktop
set -euo pipefail

ALLOWLIST=${ALLOWLIST:-/opt/sandbox/allowlist.txt}
ALLOW_INPUT_TCP_PORTS=${ALLOW_INPUT_TCP_PORTS:-}
mode=${1:-init}

resolve_ipv4() { getent ahostsv4 "$1" | awk '{print $1}' | sort -u; }

collect_ips() {
  local line ips
  while IFS= read -r line; do
    line=${line%%#*}
    line=$(printf '%s' "$line" | sed 's/^[[:space:]]*//;s/[[:space:]]*$//')
    [ -z "$line" ] && continue
    if [ "$line" = "@github-meta" ]; then
      curl -fsS --max-time 15 https://api.github.com/meta \
        | jq -r '(.git + .web + .api)[]' | grep -v ':' \
        || echo "WARN: could not fetch GitHub address ranges" >&2
    else
      ips=$(resolve_ipv4 "$line" || true)
      if [ -z "$ips" ]; then echo "WARN: could not resolve $line" >&2; else echo "$ips"; fi
    fi
  done < "$ALLOWLIST" | grep -E '^[0-9]' | sort -u
}

# Resolve while the network is still open (init) or reachable through the allowed chain (refresh).
ips=$(collect_ips || true)
[ -n "$ips" ] || { echo "ERROR: no addresses resolved; refusing to continue" >&2; exit 1; }

if [ "$mode" = init ]; then
  iptables -P INPUT ACCEPT; iptables -P FORWARD ACCEPT; iptables -P OUTPUT ACCEPT
  iptables -F; iptables -X

  iptables -A INPUT  -i lo -j ACCEPT
  iptables -A OUTPUT -o lo -j ACCEPT
  iptables -A INPUT  -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT
  iptables -A OUTPUT -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT

  # DNS only to the configured resolvers.
  for ns in $(awk '/^nameserver/ {print $2}' /etc/resolv.conf | grep -E '^[0-9]+\.' || true); do
    iptables -A OUTPUT -p udp -d "$ns" --dport 53 -j ACCEPT
    iptables -A OUTPUT -p tcp -d "$ns" --dport 53 -j ACCEPT
  done

  for port in $ALLOW_INPUT_TCP_PORTS; do
    iptables -A INPUT -p tcp --dport "$port" -j ACCEPT
  done

  iptables -N ALLOWED_OUT
  iptables -A OUTPUT -j ALLOWED_OUT
  iptables -A OUTPUT -j REJECT --reject-with icmp-admin-prohibited
fi

# (Re)fill the allowed-address chain.
iptables -F ALLOWED_OUT
for ip in $ips; do iptables -A ALLOWED_OUT -d "$ip" -j ACCEPT; done

if [ "$mode" = init ]; then
  iptables -P INPUT DROP; iptables -P FORWARD DROP; iptables -P OUTPUT DROP
  # IPv6 off entirely, where the kernel supports it.
  if command -v ip6tables >/dev/null 2>&1; then
    ip6tables -P INPUT DROP 2>/dev/null || true
    ip6tables -P FORWARD DROP 2>/dev/null || true
    ip6tables -P OUTPUT DROP 2>/dev/null || true
    ip6tables -A INPUT -i lo -j ACCEPT 2>/dev/null || true
    ip6tables -A OUTPUT -o lo -j ACCEPT 2>/dev/null || true
  fi

  # Self-test: fail closed.
  if curl -fsS --max-time 5 https://example.com >/dev/null 2>&1; then
    echo "ERROR: firewall self-test failed, example.com is reachable" >&2; exit 1
  fi
  if ! curl -fsS --max-time 10 https://api.github.com/zen >/dev/null 2>&1; then
    echo "ERROR: firewall self-test failed, api.github.com is unreachable" >&2; exit 1
  fi
fi

echo "firewall $mode ok: $(echo "$ips" | wc -l) allowed addresses"
