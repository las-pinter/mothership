# Mothership sandbox

Rootless Docker container for the coding agent, with the GPU, a default-deny
firewall and no host mounts except the read-only deploy key.

## Firewall approach (Plan Task 2, step 3)
- The entrypoint runs as root with only NET_ADMIN, NET_RAW, CHOWN, DAC_OVERRIDE, FOWNER,
  SETUID, SETGID and SETPCAP, applies the firewall, installs the deploy key, then drops to
  the `agent` user with an empty capability set and no-new-privileges. If the firewall
  fails, the container exits. (`docker exec -u root`, used only for `firewall-refresh`,
  has those capabilities too; the agent user never does.)
- Allowed destinations are IPv4 addresses resolved from `allowlist.txt` plus GitHub's
  published ranges. Everything else is rejected. IPv6 is dropped.
- Update the list with `scripts/run-sandbox.sh firewall-refresh` (needed when a
  CDN-backed host changes address).

## Known limits
- IP allowlists go stale for CDN hosts (claude.ai, Unity downloads). Symptom: random
  timeouts. Fix: `firewall-refresh`. Upgrade path if it keeps biting: an HTTPS proxy
  sidecar with a domain allowlist.
- DNS to the configured resolver is allowed, so slow DNS tunneling is possible in theory.
- The Claude Code install line and the Unity hosts in `allowlist.txt` are unverified.

## First start
1. On the host, clone the repo, copy this scaffold into it, commit and push.
2. `scripts/run-sandbox.sh build && scripts/run-sandbox.sh up`
3. `bash tests/env/test_sandbox.sh`
4. `scripts/run-sandbox.sh shell`, then inside:
   `git clone git@github.com:las-pinter/mothership.git /workspace/mothership`
   and run `claude`, then `/login` and finish in your host browser.
5. Before stopping or recreating the container, run
   `scripts/unpushed-check.sh` inside the clone.

## Pulling agent work onto the host
`git fetch origin <branch> && scripts/review-pull.sh main origin/<branch>`
Read everything it lists before merging.
