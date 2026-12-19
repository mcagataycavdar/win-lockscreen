using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace WinLockscreen.Core;

/// <summary>Everything we know about one host after a check.</summary>
public sealed class HostStatus
{
    public required HostConfig Host { get; init; }
    public bool Online { get; init; }
    public long? PingMilliseconds { get; init; }
    public AgentMetrics? Metrics { get; init; }
    public string? AgentError { get; init; }
    public DateTimeOffset CheckedAt { get; init; } = DateTimeOffset.Now;

    public DiskMetrics? PrimaryDisk =>
        Metrics?.Disks?.FirstOrDefault(d => d.Mount == "/") ?? Metrics?.Disks?.FirstOrDefault();
}

/// <summary>JSON returned by homelab-agent on GET /metrics.</summary>
public sealed class AgentMetrics
{
    [JsonPropertyName("agent_version")] public string? AgentVersion { get; set; }
    [JsonPropertyName("hostname")] public string? Hostname { get; set; }
    [JsonPropertyName("cpu_percent")] public double CpuPercent { get; set; }
    [JsonPropertyName("cpu_count")] public int? CpuCount { get; set; }
    [JsonPropertyName("load_average")] public double[]? LoadAverage { get; set; }
    [JsonPropertyName("memory")] public MemoryMetrics? Memory { get; set; }
    [JsonPropertyName("disks")] public List<DiskMetrics>? Disks { get; set; }
    [JsonPropertyName("uptime_seconds")] public long UptimeSeconds { get; set; }
    [JsonPropertyName("temperature_c")] public double? TemperatureC { get; set; }
}

public sealed class MemoryMetrics
{
    [JsonPropertyName("total_bytes")] public long TotalBytes { get; set; }
    [JsonPropertyName("used_bytes")] public long UsedBytes { get; set; }
    [JsonPropertyName("percent")] public double Percent { get; set; }
}

public sealed class DiskMetrics
{
    [JsonPropertyName("mount")] public string Mount { get; set; } = "/";
    [JsonPropertyName("total_bytes")] public long TotalBytes { get; set; }
    [JsonPropertyName("used_bytes")] public long UsedBytes { get; set; }
    [JsonPropertyName("percent")] public double Percent { get; set; }
}
