using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinLockscreen.Core;

namespace WinLockscreen.App;

/// <summary>
/// Draws the lock screen image: the background (yours or a built-in gradient) plus a
/// translucent "Homelab" card with one block per host.
///
/// WPF is used purely as a 2D drawing engine: everything is drawn into a DrawingVisual,
/// rasterised with RenderTargetBitmap and saved as JPEG. All sizes below are tuned for a
/// 2560x1440 canvas and multiplied by <see cref="LockScreenConfig.Scale"/>.
/// </summary>
public sealed class LockScreenRenderer
{
    private static readonly FontFamily UiFont = new("Segoe UI Variable Display, Segoe UI");

    private static readonly Color Green = Color.FromRgb(0x4A, 0xDE, 0x80);
    private static readonly Color Red = Color.FromRgb(0xF8, 0x71, 0x71);
    private static readonly Color Amber = Color.FromRgb(0xFB, 0xBF, 0x24);

    private readonly LockScreenConfig _cfg;
    private readonly double _s;
    private readonly Color _accent;
    private readonly Brush _white = Freeze(new SolidColorBrush(Colors.White));
    private readonly Brush _muted = Freeze(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)));
    private readonly Brush _divider = Freeze(new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)));
    private readonly Brush _track = Freeze(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)));

    public LockScreenRenderer(LockScreenConfig config)
    {
        _cfg = config;
        _s = Math.Clamp(config.Scale, 0.4, 3.0);
        _accent = ParseColor(config.Accent, Color.FromRgb(0x5E, 0xEA, 0xD4));
    }

    /// <summary>Renders the image and writes it to <paramref name="outputPath"/> as JPEG.</summary>
    public void RenderToFile(IReadOnlyList<HostStatus> hosts, string outputPath)
    {
        var width = Math.Max(640, _cfg.Width);
        var height = Math.Max(480, _cfg.Height);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            DrawBackground(dc, width, height);
            DrawCard(dc, hosts, width, height);
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var stream = File.Create(outputPath);
        encoder.Save(stream);
    }

    // ------------------------------------------------------------------ background

    private void DrawBackground(DrawingContext dc, int width, int height)
    {
        var full = new Rect(0, 0, width, height);
        var image = TryLoadBackground();

        if (image is null)
        {
            var gradient = new LinearGradientBrush(Color.FromRgb(10, 15, 30), Color.FromRgb(18, 23, 38), new Point(0, 0), new Point(1, 1));
            dc.DrawRectangle(gradient, null, full);
            dc.DrawRectangle(Glow(_accent, 0.25, 0.8, 0.6, 36), null, full);
            dc.DrawRectangle(Glow(Color.FromRgb(115, 90, 240), 0.85, 0.1, 0.5, 30), null, full);
            return;
        }

        // "Cover" fit: fill the whole canvas, crop the overflow, keep the aspect ratio.
        double iw = image.PixelWidth, ih = image.PixelHeight;
        var scale = Math.Max(width / iw, height / ih);
        double dw = iw * scale, dh = ih * scale;
        dc.PushClip(new RectangleGeometry(full));
        dc.DrawImage(image, new Rect((width - dw) / 2, (height - dh) / 2, dw, dh));
        dc.Pop();

        var dim = Math.Clamp(_cfg.Dim, 0, 1);
        if (dim > 0)
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(dim * 255), 0, 0, 0)), null, full);
    }

    private BitmapSource? TryLoadBackground()
    {
        var path = _cfg.BackgroundImage;
        if (string.IsNullOrWhiteSpace(path))
            return null;

        path = Environment.ExpandEnvironmentVariables(path);
        if (!File.Exists(path))
        {
            Log.Write($"Background image not found: {path}. Using the built-in background.");
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // read fully, don't keep the file locked
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Log.Write($"Could not load background image: {ex.Message}");
            return null;
        }
    }

    private static Brush Glow(Color color, double cx, double cy, double radius, byte alpha)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(cx, cy),
            GradientOrigin = new Point(cx, cy),
            RadiusX = radius,
            RadiusY = radius * 16.0 / 9.0,
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, color.R, color.G, color.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        return brush;
    }

    // ------------------------------------------------------------------ card

    private double HostHeight(HostStatus h) => h.Online && h.Metrics is not null
        ? (78 + 3 * 44 + 40) * _s
        : (78 + 34) * _s;

    private void DrawCard(DrawingContext dc, IReadOnlyList<HostStatus> hosts, int width, int height)
    {
        double pad = 40 * _s, cardW = 600 * _s, margin = 140 * _s;
        var cardH = pad * 2 + 64 * _s + hosts.Sum(HostHeight) + Math.Max(0, hosts.Count - 1) * 28 * _s;
        if (hosts.Count == 0)
            cardH += 40 * _s;

        var (cx, cy) = CardOrigin(width, height, cardW, cardH, margin);

        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromArgb(170, 13, 18, 26)),
            new Pen(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), 1.5),
            new Rect(cx, cy, cardW, cardH), 30 * _s, 30 * _s);

        double x = cx + pad, y = cy + pad, right = cx + cardW - pad, innerW = cardW - 2 * pad;

        // Header: accent dot, title, last update time.
        dc.DrawEllipse(new SolidColorBrush(_accent), null, new Point(x + 7 * _s, y + 14 * _s), 7 * _s, 7 * _s);
        Text(dc, _cfg.Title.ToUpperInvariant(), x + 26 * _s, y + 22 * _s, 20, _white, FontWeights.SemiBold);
        Text(dc, "Updated " + DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), right, y + 22 * _s, 17, _muted, FontWeights.Normal, TextAlign.Right);
        y += 44 * _s;
        dc.DrawRectangle(_divider, null, new Rect(x, y, innerW, 1.5));
        y += 20 * _s;

        if (hosts.Count == 0)
        {
            Text(dc, "No hosts in config.json", x, y + 24 * _s, 18, _muted, FontWeights.Normal);
            return;
        }

        for (var i = 0; i < hosts.Count; i++)
        {
            if (i > 0)
            {
                y += 14 * _s;
                dc.DrawRectangle(_divider, null, new Rect(x, y, innerW, 1.5));
                y += 14 * _s;
            }
            y = DrawHost(dc, hosts[i], x, y, right, innerW);
        }
    }

    private double DrawHost(DrawingContext dc, HostStatus h, double x, double y, double right, double innerW)
    {
        var stateColor = h.Online ? Green : Red;

        // Status dot with a soft halo.
        dc.DrawEllipse(new SolidColorBrush(WithAlpha(stateColor, 64)), null, new Point(x + 9 * _s, y + 28 * _s), 11 * _s, 11 * _s);
        dc.DrawEllipse(new SolidColorBrush(stateColor), null, new Point(x + 9 * _s, y + 28 * _s), 6 * _s, 6 * _s);

        Text(dc, h.Host.Name, x + 34 * _s, y + 38 * _s, 34, _white, FontWeights.SemiBold);

        // ONLINE / OFFLINE pill.
        var label = h.Online ? "ONLINE" : "OFFLINE";
        var labelText = MakeText(label, 15, new SolidColorBrush(stateColor), FontWeights.SemiBold);
        var pillW = labelText.WidthIncludingTrailingWhitespace + 28 * _s;
        dc.DrawRoundedRectangle(new SolidColorBrush(WithAlpha(stateColor, 41)), null,
            new Rect(right - pillW, y + 12 * _s, pillW, 32 * _s), 16 * _s, 16 * _s);
        dc.DrawText(labelText, new Point(right - pillW / 2 - labelText.WidthIncludingTrailingWhitespace / 2, y + 34 * _s - labelText.Baseline));

        var sub = h.Host.Address;
        if (!string.IsNullOrWhiteSpace(h.Host.Role)) sub += "  ·  " + h.Host.Role;
        if (h.PingMilliseconds is long ping) sub += $"  ·  {ping} ms";
        Text(dc, sub, x + 34 * _s, y + 70 * _s, 18, _muted, FontWeights.Normal);
        y += 78 * _s;

        if (h.Online && h.Metrics is { } m)
        {
            var cores = m.CpuCount is int c ? $"{c} cores" : "";
            var ram = m.Memory is { } mem ? Format.Bytes(mem.TotalBytes) : "";
            var disk = h.PrimaryDisk;

            y = DrawMetric(dc, "CPU", m.CpuPercent, cores, x, y, right, innerW);
            y = DrawMetric(dc, "RAM", m.Memory?.Percent ?? 0, ram, x, y, right, innerW);
            y = DrawMetric(dc, "Disk", disk?.Percent ?? 0, disk is null ? "" : Format.Bytes(disk.TotalBytes), x, y, right, innerW);

            var parts = new List<string> { "Up " + Format.Uptime(m.UptimeSeconds) };
            if (m.TemperatureC is double t) parts.Add(Format.Temperature(t));
            if (m.LoadAverage is { Length: > 0 } load) parts.Add("Load " + load[0].ToString("0.00", CultureInfo.InvariantCulture));
            y += 40 * _s;
            Text(dc, string.Join("   ·   ", parts), x, y - 6 * _s, 17, _muted, FontWeights.Normal);
        }
        else
        {
            y += 34 * _s;
            var reason = h.Online ? "Online · agent not reachable" : "Unreachable";
            var brush = h.Online ? _muted : new SolidColorBrush(WithAlpha(Red, 230));
            Text(dc, reason, x, y - 6 * _s, 17, brush, FontWeights.Normal);
        }

        return y;
    }

    private double DrawMetric(DrawingContext dc, string label, double percent, string detail, double x, double y, double right, double innerW)
    {
        y += 44 * _s;
        percent = Math.Clamp(percent, 0, 100);

        Text(dc, label, x, y - 8 * _s, 17, _muted, FontWeights.Medium);

        var barX = x + 78 * _s;
        var barW = innerW - 78 * _s - 150 * _s;
        var barRect = new Rect(barX, y - 20 * _s, barW, 10 * _s);
        dc.DrawRoundedRectangle(_track, null, barRect, 5 * _s, 5 * _s);
        var fill = new Rect(barX, y - 20 * _s, Math.Max(10 * _s, barW * percent / 100), 10 * _s);
        dc.DrawRoundedRectangle(new SolidColorBrush(BarColor(percent)), null, fill, 5 * _s, 5 * _s);

        Text(dc, Format.Percent(percent), right - 70 * _s, y - 8 * _s, 19, _white, FontWeights.SemiBold, TextAlign.Right);
        if (!string.IsNullOrEmpty(detail))
            Text(dc, detail, right, y - 8 * _s, 14, _muted, FontWeights.Normal, TextAlign.Right);
        return y;
    }

    private Color BarColor(double percent) => percent < 70 ? _accent : percent < 90 ? Amber : Red;

    private (double X, double Y) CardOrigin(int width, int height, double w, double h, double margin)
    {
        var position = (_cfg.Position ?? "Right").Trim().ToLowerInvariant();
        double left = margin, rightX = width - w - margin;
        double top = margin, bottom = height - h - margin, middle = (height - h) / 2;
        return position switch
        {
            "topleft" => (left, top),
            "topright" => (rightX, top),
            "bottomleft" => (left, bottom),
            "bottomright" => (rightX, bottom),
            "left" => (left, middle),
            _ => (rightX, middle),
        };
    }

    // ------------------------------------------------------------------ text helpers

    private enum TextAlign { Left, Right }

    private FormattedText MakeText(string text, double size, Brush brush, FontWeight weight) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(UiFont, FontStyles.Normal, weight, FontStretches.Normal),
            size * _s, brush, 1.0);

    /// <summary>Draws text with its baseline at <paramref name="baselineY"/>.</summary>
    private void Text(DrawingContext dc, string text, double x, double baselineY, double size, Brush brush,
        FontWeight weight, TextAlign align = TextAlign.Left)
    {
        var ft = MakeText(text, size, brush, weight);
        if (align == TextAlign.Right)
            x -= ft.WidthIncludingTrailingWhitespace;
        dc.DrawText(ft, new Point(x, baselineY - ft.Baseline));
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static Brush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    private static Color ParseColor(string? value, Color fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(value) && ColorConverter.ConvertFromString(value) is Color c)
                return c;
        }
        catch (FormatException)
        {
        }
        return fallback;
    }
}
