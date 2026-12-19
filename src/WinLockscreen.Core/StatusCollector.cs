using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WinLockscreen.Core;

/// <summary>
/// Checks every configured host in parallel: an ICMP ping for reachability and latency,
/// plus an HTTP call to homelab-agent for CPU / RAM / disk / uptime.
/// A host counts as online if either the ping or the agent answers, so the card still
/// works on networks that block ICMP.
/// </summary>
public sealed class StatusCollector : IDisposable
{
    private readonly AppConfig _config;
    private readonly HttpClient _http;

    public StatusCollector(AppConfig config)
    {
        _config = config;
        _http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(config.TimeoutMilliseconds) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("win-lockscreen/1.0");
    }

    public async Task<IReadOnlyList<HostStatus>> CollectAsync(CancellationToken cancellationToken = default)
    {
        var tasks = _config.Hosts.Select(h => CheckHostAsync(h, cancellationToken));
        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    public async Task<HostStatus> CheckHostAsync(HostConfig host, CancellationToken cancellationToken = default)
    {
        var pingTask = PingAsync(host.Address);
        var agentTask = host.AgentPort > 0
            ? FetchMetricsAsync(host, cancellationToken)
            : Task.FromResult<(AgentMetrics?, string?)>((null, null));

        await Task.WhenAll(pingTask, agentTask).ConfigureAwait(false);

        var ping = pingTask.Result;
        var (metrics, error) = agentTask.Result;

        return new HostStatus
        {
            Host = host,
            PingMilliseconds = ping,
            Metrics = metrics,
            AgentError = error,
            Online = ping.HasValue || metrics is not null,
            CheckedAt = DateTimeOffset.Now,
        };
    }

    private async Task<long?> PingAsync(string address)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(address, _config.TimeoutMilliseconds).ConfigureAwait(false);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : null;
        }
        catch (Exception)
        {
            // Unknown host, no permission for raw sockets, etc. The agent check decides then.
            return null;
        }
    }

    private async Task<(AgentMetrics?, string?)> FetchMetricsAsync(HostConfig host, CancellationToken cancellationToken)
    {
        var url = $"http://{FormatHostForUrl(host.Address)}:{host.AgentPort}/metrics";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(host.AgentToken))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.AgentToken);

            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (null, $"agent returned HTTP {(int)response.StatusCode}");

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var metrics = await JsonSerializer.DeserializeAsync<AgentMetrics>(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return (metrics, metrics is null ? "empty agent response" : null);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, "agent timed out");
        }
        catch (HttpRequestException ex)
        {
            return (null, ex.Message);
        }
        catch (JsonException)
        {
            return (null, "agent sent invalid JSON");
        }
    }

    private static string FormatHostForUrl(string address) =>
        address.Contains(':') && !address.StartsWith('[') ? $"[{address}]" : address; // IPv6

    public void Dispose() => _http.Dispose();
}
