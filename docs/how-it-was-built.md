# How it was built

Notes on the design decisions behind win-lockscreen, and the Windows quirks that shaped them.

## The goal

The Windows lock screen is the screen I see most often and use least. By default it shows a
clock, a Spotlight photo, a "fun fact" and a strip of news / weather / stock widgets. I wanted
to replace all of that with one thing: the status of my homelab (an HP EliteDesk running
Proxmox), at a glance, without logging in.

## Attempt 1: a lock screen widget

Windows 11 recently started letting users choose which widgets appear on the lock screen,
including third-party ones. That would be the cleanest solution: write a widget, pin it,
done.

The catch: the feature is rolling out gradually, and on my PC the *Your widgets* section
simply didn't exist yet. So the widget alone wasn't enough.

## Attempt 2: draw the information into the lock screen image

What every Windows 10 / 11 PC *does* support is a custom lock screen picture, and there is a
public API to set it: `UserProfilePersonalizationSettings.TrySetLockScreenImageAsync`
(with `LockScreen.SetImageFileAsync` as an older fallback).

These are WinRT APIs, but a normal desktop app can call them. Targeting
`net8.0-windows10.0.19041.0` in the `.csproj` pulls in the Windows SDK projection, and the
calls work from a plain `.exe`. No UWP, no packaging.

So the plan became:

1. Collect the status.
2. Draw it on top of a wallpaper.
3. Save it as an image and give it to Windows.
4. Repeat every couple of minutes.

The final project does **both**: the image approach works today on any PC, and the widget
is ready for when the lock screen widget picker arrives (it also works on the `Win + W`
board right now).

## Collecting the data

### The agent

I wanted CPU, RAM, disk and uptime, which means something has to run on the server. Options
were node_exporter, Glances, Netdata or the Proxmox API. All of them are either heavy,
Proxmox-only or need extra packages.

Instead, `agent/homelab_agent.py` is ~200 lines of standard-library Python:

- **CPU %**: `/proc/stat` is a set of ever-growing counters, so usage only makes sense as a
  difference between two samples. A background thread samples every 2 seconds and keeps the
  latest value, which means `/metrics` answers instantly instead of sleeping per request.
- **Memory**: `MemTotal - MemAvailable` from `/proc/meminfo`. `MemAvailable` (not `MemFree`)
  is what the kernel considers usable, including reclaimable cache. Using `MemFree` would make
  a healthy server look 95% full.
- **Disk**: `os.statvfs`, using `f_bavail` (space available to normal users) like `df` does.
- **Temperature**: the hottest `/sys/class/thermal/thermal_zone*`, if any.

It runs as a dedicated system user under systemd with `ProtectSystem=strict`,
`NoNewPrivileges` and friends, because it never needs to write anything.

### Online or offline?

`StatusCollector` checks every host in parallel with two independent signals:

- an ICMP ping (`System.Net.NetworkInformation.Ping`) for reachability and latency
- an HTTP call to the agent

A host is online if **either** succeeds. Some networks and firewalls drop ICMP; some devices
have no agent. Combining both avoids false "offline" states and also lets the card say
*"Online · agent not reachable"*, which is a much more useful hint than a red dot.

## Drawing the card

The lock screen image is drawn with **WPF**, used purely as a 2D graphics engine: a
`DrawingVisual`, `FormattedText` for text, rounded rectangles for the bars, then
`RenderTargetBitmap` and a `JpegBitmapEncoder`. No window is ever created.

Why WPF and not SkiaSharp or System.Drawing?

- It ships with .NET on Windows, so there are no extra packages.
- Text rendering is good and it uses the system's *Segoe UI Variable* font, so the card
  looks like it belongs next to the Windows clock.
- System.Drawing (GDI+) is in maintenance mode, and its text rendering is noticeably worse.

A few layout details:

- Everything is designed for a 2560×1440 canvas and multiplied by `scale`.
- The wallpaper is drawn "cover" style: scaled to fill, centered, and cropped.
- A configurable dim layer keeps white text readable on bright photos.
- The card sits on the right by default because Windows 11 draws its clock at the top center.
- Bar colors change at 70% (amber) and 90% (red).

## Windows quirks

- **Same file name = silent failure.** Setting a lock screen image whose file name matches the
  previous one fails, so every render gets a timestamped name
  (`lockscreen_20261219_231502_123.jpg`) and older files are cleaned up, keeping the last three.
- **STA thread.** WPF objects must be created on an STA thread, so `Main` is marked
  `[STAThread]`. The network work is async, but the drawing happens back on the main thread.
- **Spotlight wins.** If *Personalize your lock screen* is set to Windows Spotlight, Spotlight
  keeps replacing the picture. It has to be set to **Picture**.
- **No console, no problem.** The app is a `WinExe` started by Task Scheduler at logon, so
  logging goes to a file (`~/.win-lockscreen/lockscreen.log`) with simple size-based rotation.
- **Single instance.** A named mutex (`Local\WinLockscreen.Background`) stops duplicate
  background copies if the task is triggered twice.

## The widget

Windows widgets are built on two pieces:

1. **A COM server.** The widget host doesn't run your code in-process; it starts your exe and
   asks it, over COM, for an object implementing `IWidgetProvider`. `Program.cs` registers a
   class factory with `CoRegisterClassObject` and then simply waits until the last widget is
   removed.
2. **An Adaptive Card.** The provider never draws pixels. It sends a JSON *template* and a JSON
   *data* object via `WidgetManager.UpdateWidget`, and the host renders it with the system
   theme. That's why the widget automatically follows light / dark mode.

Things worth knowing:

- Widget providers must be **packaged (MSIX)**: Windows discovers them through the
  `com.microsoft.windows.widgets` app extension in `Package.appxmanifest`. The project uses
  single-project MSIX, so Visual Studio can build, package and register it with F5.
- The CLSID in `Program.cs` must match the one in the manifest in **two** places
  (`com:Class Id` and `CreateInstance ClassId`).
- The provider only polls the network while at least one widget is **active** (visible).
  `Activate` / `Deactivate` tell you when that changes, which keeps it from waking your
  server every 30 seconds while the board is closed.
- Per-size layouts are handled in the data, not the template: the small size hides the
  metrics line, the large size adds uptime and temperature.
- The config lives in `%USERPROFILE%\.win-lockscreen` and not in `%APPDATA%`, because packaged
  apps get a virtualized view of AppData. A plain folder in the profile is shared by the
  packaged widget and the unpackaged lock screen app.

## What I'd do next

- Docker and Proxmox guest status in the agent
- A signed MSIX release so the widget can be installed without Visual Studio
- An "alerts only" mode: hide the card when everything is fine and show it only when something is down
