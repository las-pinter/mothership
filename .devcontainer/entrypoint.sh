#!/usr/bin/env bash
# Container entrypoint. Runs as root, then hands over to the unprivileged agent user.
set -euo pipefail

# 1. Firewall first. If it fails, the container exits instead of running open.
/opt/sandbox/init-firewall.sh init

# 2. Named volumes arrive root-owned; fix the top level only.
chown agent:agent /workspace /home/agent /opt/unity

# 3. Deploy key, copied from a root-only mount so the agent user can read its own copy.
install -d -m 700 -o agent -g agent /home/agent/.ssh
if [ -f /run/deploy_key ]; then
  install -m 600 -o agent -g agent /run/deploy_key /home/agent/.ssh/id_ed25519
fi
cat > /home/agent/.ssh/config <<'EOF'
Host github.com
  User git
  IdentityFile ~/.ssh/id_ed25519
  IdentitiesOnly yes
  StrictHostKeyChecking accept-new
EOF
chown agent:agent /home/agent/.ssh/config
chmod 600 /home/agent/.ssh/config

# 4. Drop to the agent user: no capabilities, no way to regain privileges.
exec setpriv --reuid=agent --regid=agent --init-groups \
  --bounding-set=-all --inh-caps=-all --no-new-privs \
  env HOME=/home/agent "$@"
