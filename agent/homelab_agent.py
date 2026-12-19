#!/usr/bin/env python3
"""
homelab-agent: a tiny, dependency-free metrics endpoint for Linux hosts.

It exposes CPU, memory, disk, uptime, load average and (when available)
CPU temperature as JSON on GET /metrics. It only uses the Python standard
library, so it runs on a fresh Raspberry Pi OS, Debian or Proxmox install
without pip.

Configuration (environment variables):
  HOMELAB_AGENT_BIND    Address to listen on        (default: 0.0.0.0)
  HOMELAB_AGENT_PORT    Port to listen on           (default: 9123)
  HOMELAB_AGENT_TOKEN   Optional shared secret. When set, requests must send
                        "Authorization: Bearer <token>".
  HOMELAB_AGENT_DISKS   Comma separated mount points to report (default: /)
"""

import hmac
import json
import os
import socket
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

VERSION = "1.0.0"

BIND = os.environ.get("HOMELAB_AGENT_BIND", "0.0.0.0")
PORT = int(os.environ.get("HOMELAB_AGENT_PORT", "9123"))
TOKEN = os.environ.get("HOMELAB_AGENT_TOKEN", "").strip()
DISKS = [d.strip() for d in os.environ.get("HOMELAB_AGENT_DISKS", "/").split(",") if d.strip()]

SAMPLE_INTERVAL_SECONDS = 2.0


class CpuSampler(threading.Thread):
    """Samples /proc/stat in the background so /metrics answers instantly."""

    def __init__(self):
        super().__init__(daemon=True)
        self._lock = threading.Lock()
        self._percent = 0.0
        self._previous = self._read()

    @staticmethod
    def _read():
        with open("/proc/stat", "r", encoding="ascii") as f:
            fields = [int(x) for x in f.readline().split()[1:]]
        idle = fields[3] + (fields[4] if len(fields) > 4 else 0)  # idle + iowait
        return idle, sum(fields)

    def run(self):
        while True:
            time.sleep(SAMPLE_INTERVAL_SECONDS)
            idle, total = self._read()
            prev_idle, prev_total = self._previous
            self._previous = (idle, total)
            delta_total = total - prev_total
            if delta_total <= 0:
                continue
            busy = 1.0 - (idle - prev_idle) / delta_total
            with self._lock:
                self._percent = round(max(0.0, min(1.0, busy)) * 100.0, 1)

    @property
    def percent(self):
        with self._lock:
            return self._percent


def read_memory():
    info = {}
    with open("/proc/meminfo", "r", encoding="ascii") as f:
        for line in f:
            key, value = line.split(":", 1)
            info[key] = int(value.split()[0]) * 1024  # kB -> bytes
    total = info.get("MemTotal", 0)
    available = info.get("MemAvailable", info.get("MemFree", 0))
    used = max(0, total - available)
    return {
        "total_bytes": total,
        "used_bytes": used,
        "percent": round(used / total * 100.0, 1) if total else 0.0,
    }


def read_disks():
    disks = []
    for mount in DISKS:
        try:
            st = os.statvfs(mount)
        except OSError:
            continue
        total = st.f_blocks * st.f_frsize
        free = st.f_bavail * st.f_frsize
        used = max(0, total - free)
        disks.append({
            "mount": mount,
            "total_bytes": total,
            "used_bytes": used,
            "percent": round(used / total * 100.0, 1) if total else 0.0,
        })
    return disks


def read_uptime():
    with open("/proc/uptime", "r", encoding="ascii") as f:
        return int(float(f.read().split()[0]))


def read_temperature():
    """Returns the highest thermal zone temperature in °C, or None."""
    base = "/sys/class/thermal"
    best = None
    try:
        zones = [z for z in os.listdir(base) if z.startswith("thermal_zone")]
    except OSError:
        return None
    for zone in zones:
        try:
            with open(os.path.join(base, zone, "temp"), "r", encoding="ascii") as f:
                value = int(f.read().strip()) / 1000.0
        except (OSError, ValueError):
            continue
        if 0 < value < 150 and (best is None or value > best):
            best = value
    return round(best, 1) if best is not None else None


def collect(cpu):
    return {
        "agent_version": VERSION,
        "hostname": socket.gethostname(),
        "timestamp": int(time.time()),
        "cpu_percent": cpu.percent,
        "cpu_count": os.cpu_count(),
        "load_average": [round(x, 2) for x in os.getloadavg()],
        "memory": read_memory(),
        "disks": read_disks(),
        "uptime_seconds": read_uptime(),
        "temperature_c": read_temperature(),
    }


class Handler(BaseHTTPRequestHandler):
    cpu = None  # set in main()
    server_version = "homelab-agent/" + VERSION

    def _send(self, status, payload):
        body = json.dumps(payload).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def _authorized(self):
        if not TOKEN:
            return True
        header = self.headers.get("Authorization", "")
        expected = "Bearer " + TOKEN
        return hmac.compare_digest(header.encode("utf-8"), expected.encode("utf-8"))

    def do_GET(self):
        path = self.path.split("?", 1)[0]
        if path == "/health":
            self._send(200, {"status": "ok"})
            return
        if path != "/metrics":
            self._send(404, {"error": "not found"})
            return
        if not self._authorized():
            self._send(401, {"error": "unauthorized"})
            return
        try:
            self._send(200, collect(self.cpu))
        except Exception as exc:  # never crash the server on a bad read
            self._send(500, {"error": str(exc)})

    def log_message(self, fmt, *args):
        pass  # keep the journal quiet; systemd already tracks the service


def main():
    cpu = CpuSampler()
    cpu.start()
    Handler.cpu = cpu
    server = ThreadingHTTPServer((BIND, PORT), Handler)
    print(f"homelab-agent {VERSION} listening on {BIND}:{PORT} (auth: {'on' if TOKEN else 'off'})", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
