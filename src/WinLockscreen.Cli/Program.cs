using System;
using System.Threading.Tasks;
using WinLockscreen.Core;

// win-lockscreen-cli: prints the same status the lock screen and the widget show.
// Handy for checking config.json and the agent before installing anything.
//
//   win-lockscreen-cli               uses %USERPROFILE%\.win-lockscreen\config.json
//   win-lockscreen-cli --config x    uses another config file

string? configPath = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] is "--config" or "-c" && i + 1 < args.Length)
        configPath = args[++i];
    else if (args[i] is "--help" or "-h")
    {
        Console.WriteLine("Usage: win-lockscreen-cli [--config <path>]");
        return 0;
    }
}

var config = ConfigLoader.Load(configPath);
Console.WriteLine($"Config: {ConfigLoader.ResolveConfigPath(configPath)}");
Console.WriteLine();

using var collector = new StatusCollector(config);
var results = await collector.CollectAsync();

foreach (var s in results)
{
    var state = s.Online ? "ONLINE " : "OFFLINE";
    Console.ForegroundColor = s.Online ? ConsoleColor.Green : ConsoleColor.Red;
    Console.Write($"● {state} ");
    Console.ResetColor();
    Console.Write($"{s.Host.Name} ({s.Host.Address})");
    Console.WriteLine(s.PingMilliseconds is long ms ? $"  ping {ms} ms" : "  ping -");

    if (s.Metrics is { } m)
    {
        Console.WriteLine($"    CPU    {Format.Percent(m.CpuPercent)}");
        if (m.Memory is { } mem)
            Console.WriteLine($"    RAM    {Format.Percent(mem.Percent)}  ({Format.Bytes(mem.UsedBytes)} / {Format.Bytes(mem.TotalBytes)})");
        if (s.PrimaryDisk is { } disk)
            Console.WriteLine($"    Disk   {Format.Percent(disk.Percent)}  ({Format.Bytes(disk.UsedBytes)} / {Format.Bytes(disk.TotalBytes)}) {disk.Mount}");
        Console.WriteLine($"    Uptime {Format.Uptime(m.UptimeSeconds)}");
        if (m.TemperatureC is double temp)
            Console.WriteLine($"    Temp   {Format.Temperature(temp)}");
    }
    else if (s.AgentError is not null)
    {
        Console.WriteLine($"    agent: {s.AgentError}");
    }
    Console.WriteLine();
}

return 0;
