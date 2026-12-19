using System;
using System.IO;
using WinLockscreen.Core;

namespace WinLockscreen.App;

/// <summary>Tiny file logger: %USERPROFILE%\.win-lockscreen\lockscreen.log (rotated at 1 MB).</summary>
internal static class Log
{
    private static readonly object Gate = new();
    public static string LogPath => Path.Combine(ConfigLoader.DataDirectory, "lockscreen.log");

    public static bool EchoToConsole { get; set; }

    public static void Write(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}";
        if (EchoToConsole)
            Console.WriteLine(line);

        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(ConfigLoader.DataDirectory);
                var info = new FileInfo(LogPath);
                if (info.Exists && info.Length > 1_000_000)
                    File.Move(LogPath, LogPath + ".old", overwrite: true);
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
            catch (IOException)
            {
                // Logging must never take the app down.
            }
        }
    }
}
