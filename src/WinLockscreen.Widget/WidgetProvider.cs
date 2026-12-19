using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;
using WinLockscreen.Core;

namespace WinLockscreen.Widget;

/// <summary>
/// Implements IWidgetProvider: the widget host calls these methods when a widget is pinned,
/// removed, shown, hidden, resized or clicked. We answer by pushing an Adaptive Card
/// template plus a small JSON data object through WidgetManager.UpdateWidget.
/// </summary>
internal sealed class WidgetProvider : IWidgetProvider
{
    private const string DefinitionId = "Homelab_Status";

    private sealed class TrackedWidget
    {
        public required string Id { get; init; }
        public required string DefinitionId { get; init; }
        public string Size { get; set; } = "medium";
        public bool IsActive { get; set; }
    }

    private static readonly ConcurrentDictionary<string, TrackedWidget> Widgets = new();
    private static readonly SemaphoreSlim RefreshGate = new(1, 1);
    private static Timer? _timer;
    private static IReadOnlyList<HostStatus> _lastStatus = Array.Empty<HostStatus>();
    private static DateTime _lastRefresh = DateTime.MinValue;

    /// <summary>Signalled when the last widget is removed so the process can exit.</summary>
    public static ManualResetEvent EmptyWidgetListEvent { get; } = new(false);

    public WidgetProvider()
    {
        // Recover widgets that were pinned before this process started.
        foreach (var info in WidgetManager.GetDefault().GetWidgetInfos())
        {
            var context = info.WidgetContext;
            Widgets.TryAdd(context.Id, new TrackedWidget
            {
                Id = context.Id,
                DefinitionId = context.DefinitionId,
                Size = SizeName(context.Size),
                IsActive = context.IsActive,
            });
        }

        _timer ??= new Timer(state => { _ = RefreshAllAsync(force: false); }, null, TimeSpan.Zero, TimeSpan.FromSeconds(30));
    }

    // ------------------------------------------------------------------ IWidgetProvider

    public void CreateWidget(WidgetContext widgetContext)
    {
        var info = new TrackedWidget
        {
            Id = widgetContext.Id,
            DefinitionId = widgetContext.DefinitionId,
            Size = SizeName(widgetContext.Size),
            IsActive = true,
        };
        Widgets[info.Id] = info;
        EmptyWidgetListEvent.Reset();

        Push(info); // show the last known data immediately
        _ = RefreshAllAsync(force: true);
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        Widgets.TryRemove(widgetId, out _);
        if (Widgets.IsEmpty)
            EmptyWidgetListEvent.Set();
    }

    public void OnActionInvoked(WidgetActionInvokedArgs actionInvokedArgs)
    {
        if (actionInvokedArgs.Verb == "refresh")
            _ = RefreshAllAsync(force: true);
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs contextChangedArgs)
    {
        var context = contextChangedArgs.WidgetContext;
        if (Widgets.TryGetValue(context.Id, out var info))
        {
            info.Size = SizeName(context.Size);
            Push(info);
        }
    }

    public void Activate(WidgetContext widgetContext)
    {
        if (Widgets.TryGetValue(widgetContext.Id, out var info))
        {
            info.IsActive = true;
            Push(info);
            _ = RefreshAllAsync(force: false);
        }
    }

    public void Deactivate(string widgetId)
    {
        if (Widgets.TryGetValue(widgetId, out var info))
            info.IsActive = false;
    }

    // ------------------------------------------------------------------ refresh

    private static async Task RefreshAllAsync(bool force)
    {
        if (!await RefreshGate.WaitAsync(0).ConfigureAwait(false))
            return; // a refresh is already running

        try
        {
            var config = ConfigLoader.Load();
            var due = DateTime.UtcNow - _lastRefresh >= TimeSpan.FromSeconds(config.RefreshSeconds);

            // Only poll the network when someone can actually see the widget.
            if (!force && (!due || !Widgets.Values.Any(w => w.IsActive)))
                return;

            using var collector = new StatusCollector(config);
            _lastStatus = await collector.CollectAsync().ConfigureAwait(false);
            _lastRefresh = DateTime.UtcNow;

            foreach (var info in Widgets.Values)
                Push(info);
        }
        catch (Exception)
        {
            // Never let a network or config problem kill the provider; the next tick retries.
        }
        finally
        {
            RefreshGate.Release();
        }
    }

    private static void Push(TrackedWidget info)
    {
        if (info.DefinitionId != DefinitionId)
            return;

        var options = new WidgetUpdateRequestOptions(info.Id)
        {
            Template = WidgetTemplates.HomelabStatus,
            Data = BuildData(info.Size),
        };
        WidgetManager.GetDefault().UpdateWidget(options);
    }

    // ------------------------------------------------------------------ data

    private static string BuildData(string size)
    {
        var showDetails = size != "small";
        var showFooter = size == "large";
        var hosts = _lastStatus;

        var data = new
        {
            title = "Homelab",
            updated = _lastRefresh == DateTime.MinValue
                ? "Loading…"
                : _lastRefresh.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture),
            empty = hosts.Count == 0,
            hosts = hosts.Select(h => new
            {
                name = h.Host.Name,
                subtitle = Subtitle(h),
                online = h.Online,
                statusText = h.Online ? "● Online" : "● Offline",
                statusColor = h.Online ? "Good" : "Attention",
                hasMetrics = h.Online && h.Metrics is not null && showDetails,
                metricsLine = MetricsLine(h),
                showFooter = h.Online && h.Metrics is not null && showFooter,
                footer = Footer(h),
                showSubtitle = showDetails,
            }).ToArray(),
        };
        return JsonSerializer.Serialize(data);
    }

    private static string Subtitle(HostStatus h)
    {
        var parts = new List<string> { h.Host.Address };
        if (!string.IsNullOrWhiteSpace(h.Host.Role)) parts.Add(h.Host.Role!);
        if (h.PingMilliseconds is long ms) parts.Add($"{ms} ms");
        return string.Join(" · ", parts);
    }

    private static string MetricsLine(HostStatus h)
    {
        if (h.Metrics is not { } m) return "";
        var parts = new List<string> { "CPU " + Format.Percent(m.CpuPercent) };
        if (m.Memory is { } mem) parts.Add("RAM " + Format.Percent(mem.Percent));
        if (h.PrimaryDisk is { } disk) parts.Add("Disk " + Format.Percent(disk.Percent));
        return string.Join("  ·  ", parts);
    }

    private static string Footer(HostStatus h)
    {
        if (h.Metrics is not { } m) return "";
        var parts = new List<string> { "Up " + Format.Uptime(m.UptimeSeconds) };
        if (m.TemperatureC is double t) parts.Add(Format.Temperature(t));
        return string.Join("  ·  ", parts);
    }

    private static string SizeName(WidgetSize size) => size switch
    {
        WidgetSize.Small => "small",
        WidgetSize.Large => "large",
        _ => "medium",
    };
}
