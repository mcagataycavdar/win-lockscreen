using System;
using System.Globalization;

namespace WinLockscreen.Core;

/// <summary>Small, culture-independent formatting helpers shared by the image and the widget.</summary>
public static class Format
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Percent(double value) =>
        Math.Round(Math.Clamp(value, 0, 100)).ToString("0", Invariant) + "%";

    public static string Bytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return value.ToString(value >= 100 || unit == 0 ? "0" : "0.0", Invariant) + " " + units[unit];
    }

    /// <summary>"12d 4h", "5h 12m", "8m".</summary>
    public static string Uptime(long seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays}d {t.Hours}h";
        if (t.TotalHours >= 1) return $"{t.Hours}h {t.Minutes}m";
        return $"{Math.Max(1, t.Minutes)}m";
    }

    public static string Temperature(double celsius) =>
        Math.Round(celsius).ToString("0", Invariant) + "°C";
}
