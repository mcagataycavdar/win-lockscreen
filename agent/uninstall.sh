#!/usr/bin/env bash
# Removes the homelab-agent service and its files.
set -euo pipefail

if [[ $EUID -ne 0 ]]; then
  echo "Please run as root (sudo ./uninstall.sh)" >&2
  exit 1
fi

systemctl disable --now homelab-agent.service 2>/dev/null || true
rm -f /etc/systemd/system/homelab-agent.service
systemctl daemon-reload
rm -rf /opt/homelab-agent /etc/homelab-agent
userdel homelab-agent 2>/dev/null || true
echo "homelab-agent removed."
