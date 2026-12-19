using System;
using System.Threading;
using WinLockscreen.Core;

namespace WinLockscreen.App;

/// <summary>
/// WinLockscreen.exe
///
///   (no arguments)      run in the background: refresh the lock screen every RefreshSeconds
///   --once              render and set the lock screen one time, then exit
///   --preview out.jpg   only render to a file (does not touch the lock screen)
///   --config path       use another config.json
///
/// The app is a WinExe, so it never shows a console window. Use the log file
/// (%USERPROFILE%\.win-lockscreen\lockscreen.log) to see what it is doing.
/// </summary>
internal static class Program
{
    [STAThread] // WPF drawing objects need an STA thread.
    private static int Main(string[] args)
    {
        string? configPath = null;
        string? previewPath = null;
        var once = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--config" when i + 1 < args.Length: configPath = args[++i]; break;
                case "--preview" when i + 1 < args.Length: previewPath = args[++i]; break;
                case "--once": once = true; break;
            }
        }

        try
        {
            if (previewPath is not null)
                return RenderOnce(configPath, previewPath, setLockScreen: false) ? 0 : 1;

            if (once)
                return RenderOnce(configPath, null, setLockScreen: true) ? 0 : 1;

            return RunLoop(configPath);
        }
        catch (Exception ex)
        {
            Log.Write("Fatal: " + ex);
            return 1;
        }
    }

    private static int RunLoop(string? configPath)
    {
        // Only one background instance per user.
        using var mutex = new Mutex(true, @"Local\WinLockscreen.Background", out var createdNew);
        if (!createdNew)
        {
            Log.Write("Another instance is already running. Exiting.");
            return 0;
        }

        Log.Write("Background mode started.");
        while (true)
        {
            var refresh = 120;
            try
            {
                // Re-read the config every cycle so edits apply without a restart.
                refresh = ConfigLoader.Load(configPath).RefreshSeconds;
                RenderOnce(configPath, null, setLockScreen: true);
            }
            catch (Exception ex)
            {
                Log.Write("Refresh failed: " + ex.Message);
            }
            Thread.Sleep(TimeSpan.FromSeconds(refresh));
        }
    }

    private static bool RenderOnce(string? configPath, string? outputPath, bool setLockScreen)
    {
        var config = ConfigLoader.Load(configPath);

        using var collector = new StatusCollector(config);
        var hosts = collector.CollectAsync().GetAwaiter().GetResult();

        var path = outputPath ?? LockScreenSetter.NextImagePath();
        new LockScreenRenderer(config.LockScreen).RenderToFile(hosts, path);

        if (!setLockScreen)
        {
            Log.Write($"Preview written to {path}");
            return true;
        }

        var ok = LockScreenSetter.SetAsync(path).GetAwaiter().GetResult();
        LockScreenSetter.Cleanup();

        var summary = string.Join(", ", System.Linq.Enumerable.Select(hosts, h => $"{h.Host.Name}={(h.Online ? "up" : "down")}"));
        Log.Write(ok ? $"Lock screen updated ({summary})" : "Windows refused the lock screen image.");
        return ok;
    }
}
