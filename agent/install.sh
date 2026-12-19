#!/usr/bin/env bash
# Installs homelab-agent as a systemd service.
# Usage: sudo ./install.sh [--port 9123] [--token SECRET] [--disks /,/mnt/data]
set -euo pipefail

PORT=9123
TOKEN=""
DISKS="/"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --port)  PORT="$2";  shift 2 ;;
    --token) TOKEN="$2"; shift 2 ;;
    --disks) DISKS="$2"; shift 2 ;;
    *) echo "Unknown option: $1" >&2; exit 1 ;;
  esac
done

if [[ $EUID -ne 0 ]]; then
  echo "Please run as root (sudo ./install.sh)" >&2
  exit 1
fi

if ! command -v python3 >/dev/null 2>&1; then
  echo "python3 is required. Install it with: apt install python3" >&2
  exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

install -d -m 755 /opt/homelab-agent
install -m 755 "$SCRIPT_DIR/homelab_agent.py" /opt/homelab-agent/homelab_agent.py

# A dedicated, unprivileged system user keeps the agent read-only.
if ! id homelab-agent >/dev/null 2>&1; then
  useradd --system --no-create-home --shell /usr/sbin/nologin homelab-agent
fi

install -d -m 755 /etc/homelab-agent
cat > /etc/homelab-agent/agent.env <<EOF
HOMELAB_AGENT_PORT=$PORT
HOMELAB_AGENT_TOKEN=$TOKEN
HOMELAB_AGENT_DISKS=$DISKS
EOF
chmod 640 /etc/homelab-agent/agent.env
chgrp homelab-agent /etc/homelab-agent/agent.env

install -m 644 "$SCRIPT_DIR/homelab-agent.service" /etc/systemd/system/homelab-agent.service
systemctl daemon-reload
systemctl enable --now homelab-agent.service

sleep 1
echo
echo "homelab-agent is running. Test it with:"
if [[ -n "$TOKEN" ]]; then
  echo "  curl -H 'Authorization: Bearer $TOKEN' http://$(hostname -I | awk '{print $1}'):$PORT/metrics"
else
  echo "  curl http://$(hostname -I | awk '{print $1}'):$PORT/metrics"
fi
