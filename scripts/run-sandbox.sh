#!/usr/bin/env bash
# Usage: scripts/run-sandbox.sh <build|up|down|recreate|shell|firewall-refresh|status>
#
# Run on the host (rootless Docker). The container has no host mounts except the
# read-only deploy key. State lives in the mothership-* named volumes.
set -euo pipefail
cd "$(dirname "$0")/.."

NAME=${NAME:-mothership}
IMAGE=${IMAGE:-mothership-dev:latest}
KEY=${DEPLOY_KEY:-$HOME/.config/mothership/deploy_key}
INPUT_PORTS=${ALLOW_INPUT_TCP_PORTS:-8444}   # inbound: streamed desktop (KasmVNC)
STREAM_PORT=${STREAM_PORT:-8444}              # published on host loopback ONLY

run_container() {
  [ -f "$KEY" ] || { echo "Deploy key not found at $KEY" >&2; exit 1; }
  docker run -d --name "$NAME" --hostname mothership --restart unless-stopped --init \
    -p "127.0.0.1:${STREAM_PORT}:8444" \
    --gpus all -e NVIDIA_DRIVER_CAPABILITIES=all \
    --cap-drop=ALL --cap-add=NET_ADMIN --cap-add=NET_RAW \
    --cap-add=CHOWN --cap-add=SETUID --cap-add=SETGID --cap-add=SETPCAP \
    --cap-add=DAC_OVERRIDE --cap-add=FOWNER \
    --security-opt no-new-privileges \
    -v mothership-work:/workspace \
    -v mothership-home:/home/agent \
    -v mothership-unity:/opt/unity \
    -v "$KEY":/run/deploy_key:ro \
    -e ALLOW_INPUT_TCP_PORTS="$INPUT_PORTS" \
    -e GIT_AUTHOR_NAME="${GIT_AUTHOR_NAME:-mothership-agent}" \
    -e GIT_AUTHOR_EMAIL="${GIT_AUTHOR_EMAIL:-mothership-agent@users.noreply.github.com}" \
    -e GIT_COMMITTER_NAME="${GIT_AUTHOR_NAME:-mothership-agent}" \
    -e GIT_COMMITTER_EMAIL="${GIT_AUTHOR_EMAIL:-mothership-agent@users.noreply.github.com}" \
    "$IMAGE"
}

exists() { docker container inspect "$NAME" >/dev/null 2>&1; }

case "${1:-help}" in
  build)
    docker build -t "$IMAGE" -f .devcontainer/Containerfile .devcontainer ;;
  up)
    if exists; then docker start "$NAME"; else run_container; fi ;;
  down)
    docker stop "$NAME" ;;
  recreate)
    # Removes the container only. Volumes (clone, Unity install, home) are kept.
    exists && { docker stop "$NAME" || true; docker rm "$NAME"; }
    run_container ;;
  shell)
    docker exec -it -u agent -w /workspace "$NAME" bash ;;
  firewall-refresh)
    docker exec -u root "$NAME" /opt/sandbox/init-firewall.sh refresh ;;
  status)
    docker ps -a --filter "name=^${NAME}$" ;;
  *)
    sed -n '2,3p' "$0"; exit 2 ;;
esac
