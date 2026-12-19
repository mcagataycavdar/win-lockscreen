<p align="center">
  <img src="docs/images/icon.png" width="96" alt="win-lockscreen icon">
</p>

<h1 align="center">win-lockscreen</h1>

<p align="center">
  Replace the news and tips on your Windows lock screen with something useful:<br>
  <b>the live status of your homelab.</b>
</p>

<p align="center">
  <img src="docs/images/lockscreen-preview.jpg" width="820" alt="Windows lock screen with a homelab status card on the right">
  <br>
  <sub>Actual output on a 3440×1440 monitor (<code>WinLockscreen.exe --preview</code>). Windows draws its own clock and date on top.</sub>
</p>

---

Every time I locked my PC, Windows showed me stock prices, celebrity news and "fun facts".
What I actually wanted to know was simpler: **is my server up?**

win-lockscreen draws a clean status card for your machines (online / offline, ping, CPU, RAM,
disk, uptime, temperature) onto your lock screen and keeps it fresh in the background. It also
ships a native **Windows widget** with the same data for the Widgets board (`Win` + `W`), and for
the lock screen on Windows builds that allow third-party lock screen widgets.

## Features

- **Lock screen card** rendered on top of your own wallpaper (or a built-in dark background), refreshed every 2 minutes.
- **Windows widget** (small / medium / large) with a one-click refresh.
- **Tiny Linux agent** for CPU, RAM, disk, uptime, load and temperature. Pure Python standard library, no `pip install`, runs on Proxmox, Debian, Ubuntu and Raspberry Pi OS.
- **Ping-only mode** for devices where you can't or don't want to install anything.
- **Optional token auth** between Windows and the agent.
- **One config file** shared by the lock screen app, the widget and the CLI.
- Clean-up script that turns off Windows Spotlight tips on the lock screen.

## How it works

```mermaid
flowchart LR
    subgraph LAN["Your network"]
        A["homelab-agent<br/>(Python, port 9123)<br/>EliteDesk / Pi / ..."]
    end

    subgraph PC["Windows PC"]
        C["WinLockscreen.Core<br/>ping + GET /metrics"]
        L["WinLockscreen.exe<br/>draws the card (WPF)<br/>sets lock screen image"]
        W["Widget provider<br/>(Windows App SDK)<br/>Adaptive Card"]
        CFG[("~/.win-lockscreen/<br/>config.json")]
    end

    A -- "JSON over HTTP" --> C
    CFG --> C
    C --> L
    C --> W
    L -- "TrySetLockScreenImageAsync" --> LS["Lock screen"]
    W -- "WidgetManager.UpdateWidget" --> WB["Widgets board /<br/>lock screen widgets"]
```

1. **homelab-agent** runs on each Linux machine and answers `GET /metrics` with JSON read from `/proc` and `statvfs`.
2. **WinLockscreen.Core** pings every host and calls its agent in parallel. A host is *online* if either answers, so it still works on networks that block ICMP.
3. **WinLockscreen.exe** (starts at logon, no window) draws the card with WPF, saves a JPEG and hands it to Windows as the lock screen image.
4. **WinLockscreen.Widget** is a packaged COM server that Windows Widgets starts on demand. It pushes an Adaptive Card with the same data.

More detail, including the quirks found along the way, is in [docs/how-it-was-built.md](docs/how-it-was-built.md).

## Requirements

| Part | Needs |
| --- | --- |
| Agent | Linux with Python 3.8+ and systemd |
| Lock screen app | Windows 10 (2004+) or Windows 11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build |
| Widget (optional) | Windows 11, Visual Studio 2022 with the *Windows application development* workload, Developer Mode on |

## Quick start

### 1. Install the agent on your server

```bash
git clone https://github.com/mcagataycavdar/win-lockscreen.git
cd win-lockscreen/agent
sudo ./install.sh                       # open access on your LAN
# or
sudo ./install.sh --token "change-me"   # require a token
```

Check it from any machine on the network:

```bash
curl http://192.168.1.10:9123/metrics
```

<details>
<summary>Example response</summary>

```json
{
  "agent_version": "1.0.0",
  "hostname": "elitedesk",
  "timestamp": 1797711137,
  "cpu_percent": 14.2,
  "cpu_count": 4,
  "load_average": [0.42, 0.37, 0.31],
  "memory": { "total_bytes": 16624738304, "used_bytes": 7647092736, "percent": 46.0 },
  "disks": [{ "mount": "/", "total_bytes": 161061273600, "used_bytes": 101468602368, "percent": 63.0 }],
  "uptime_seconds": 1051200,
  "temperature_c": 48.0
}
```
</details>

Options: `--port 9123`, `--token SECRET`, `--disks /,/mnt/data`. Remove it with `sudo ./uninstall.sh`.

### 2. Install the lock screen app on Windows

In PowerShell, from the repository folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

The script builds the app into `%LOCALAPPDATA%\WinLockscreen`, creates
`%USERPROFILE%\.win-lockscreen\config.json` and registers a task that starts it at logon.
Edit the config (see below), then press `Win` + `L`.

> If Windows asks *"Personalize your lock screen"*, keep it on **Picture**. Windows Spotlight replaces the image with its own.

### 3. Hide Windows' own lock screen clutter (optional)

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\disable-lockscreen-clutter.ps1
```

This turns off Spotlight tips and opens **Settings > Personalization > Lock screen**, where you
set *Lock screen status* (or *Your widgets*) to **None**.

### 4. Add the widget (optional)

1. Turn on **Developer Mode** (Settings > System > For developers).
2. Open `WinLockscreen.sln` in Visual Studio 2022.
3. Set **WinLockscreen.Widget** as the startup project, platform **x64**, and press **F5**. Visual Studio packages and registers it.
4. Press `Win` + `W`, choose **+ Add widgets** and pick **Homelab status**.

<p align="center">
  <img src="docs/images/widget-preview.png" width="300" alt="Homelab status widget">
</p>

On Windows builds where *Settings > Personalization > Lock screen* has a **Your widgets** section,
you can add the same widget to the lock screen from there.

## Configuration

`%USERPROFILE%\.win-lockscreen\config.json` (comments allowed). Full example: [config/config.example.json](config/config.example.json).

```jsonc
{
  "refreshSeconds": 120,
  "hosts": [
    { "name": "EliteDesk", "address": "192.168.1.10", "role": "Proxmox" },
    { "name": "Router", "address": "192.168.1.1", "agentPort": 0 }   // ping only
  ],
  "lockScreen": {
    "backgroundImage": "C:\\Users\\you\\Pictures\\wallpaper.jpg",
    "width": 2560, "height": 1440,
    "position": "Right",
    "scale": 1.0
  }
}
```

| Key | Default | Description |
| --- | --- | --- |
| `refreshSeconds` | `120` | Refresh interval for the lock screen and the widget (min 15). |
| `timeoutMilliseconds` | `2000` | Timeout per ping / agent call. |
| `hosts[].name` | | Display name. |
| `hosts[].address` | | IP address or host name. |
| `hosts[].role` | | Optional label shown under the name. |
| `hosts[].agentPort` | `9123` | Agent port. `0` = ping only. |
| `hosts[].agentToken` | | Token if the agent was installed with `--token`. |
| `lockScreen.backgroundImage` | built-in | Your wallpaper (jpg / png). Cropped to fill the screen. |
| `lockScreen.width` / `height` | `2560` / `1440` | Output size. Use your screen resolution. |
| `lockScreen.position` | `Right` | `TopLeft`, `TopRight`, `BottomLeft`, `BottomRight`, `Left`, `Right`. |
| `lockScreen.scale` | `1.0` | Card size. Try `0.75` on 1080p, `1.5` on 4K. |
| `lockScreen.accent` | `#5EEAD4` | Accent color for bars and the header dot. |
| `lockScreen.title` | `Homelab` | Card title. |
| `lockScreen.dim` | `0.25` | Darkens your wallpaper so the card stays readable. |

The config is re-read on every refresh, so changes apply without a restart.

## Command line

`WinLockscreen.Cli` prints what the card will show. Handy for testing the config and the agent:

```powershell
dotnet run --project src\WinLockscreen.Cli
```

```
● ONLINE  EliteDesk (192.168.1.10)  ping 2 ms
    CPU    14%
    RAM    46%  (7.1 GB / 15.5 GB)
    Disk   63%  (94.5 GB / 150 GB) /
    Uptime 12d 4h
```

`WinLockscreen.exe` also has a few switches:

| Command | What it does |
| --- | --- |
| `WinLockscreen.exe` | Background mode (what the logon task runs). |
| `WinLockscreen.exe --once` | Render and set the lock screen once, then exit. |
| `WinLockscreen.exe --preview card.jpg` | Only render to a file. |
| `WinLockscreen.exe --config path.json` | Use another config file. |

Logs go to `%USERPROFILE%\.win-lockscreen\lockscreen.log`.

## Project structure

```
agent/                      Linux metrics agent + systemd service and installer
config/                     Example config
scripts/                    install / uninstall / clutter clean-up (PowerShell)
src/
  WinLockscreen.Core/       Config, ping + agent client, formatting (net8.0, cross-platform)
  WinLockscreen.Cli/        Console status check
  WinLockscreen.App/        Lock screen renderer and setter (WPF + WinRT)
  WinLockscreen.Widget/     Windows widget provider (Windows App SDK, MSIX)
docs/                       Build notes and images
```

## Security notes

- The agent is **read-only**: it reads `/proc`, `/sys` and disk usage, and has no endpoints that change anything.
- It runs as an unprivileged `homelab-agent` user with systemd hardening (`ProtectSystem=strict`, `NoNewPrivileges`, ...).
- Traffic is plain HTTP and meant for your **local network**. Don't expose port 9123 to the internet. Use `--token` if other people share your LAN.
- Nothing is sent anywhere except between your PC and your own machines.

## Troubleshooting

| Problem | Fix |
| --- | --- |
| Lock screen doesn't change | Check `lockscreen.log`. Make sure *Personalize your lock screen* is **Picture**, not Spotlight. Work PCs may lock this with group policy. |
| Host shows *Online · agent not reachable* | The ping works but port 9123 doesn't. Check `systemctl status homelab-agent` and the server's firewall. |
| Host shows *Unreachable* | Wrong address, machine off, or a different network. Try `ping` and the CLI. |
| Card is too big / small | Change `lockScreen.scale` and set `width` / `height` to your resolution. |
| Widget missing from the list | Developer Mode must be on, and the package must be deployed from Visual Studio (F5). Sign out and in once if it still doesn't show. |
| `install.ps1` says *Access denied* when registering the task | Run PowerShell as administrator once. |

## Roadmap

- Docker container status from the agent
- Proxmox VM / LXC list
- Click-to-open dashboard links in the widget
- Signed MSIX release so the widget installs without Visual Studio

## Credits

Built by [Mehmed Çağatay Çavdar](https://www.cagataycavdar.com) with the help of Claude (Anthropic).
Widget COM plumbing is adapted from Microsoft's
[widget provider walkthrough](https://learn.microsoft.com/windows/apps/develop/widgets/implement-widget-provider-cs).

## License

[MIT](LICENSE)
