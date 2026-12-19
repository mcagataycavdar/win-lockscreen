using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinLockscreen.Core;

public static class ConfigLoader
{
    /// <summary>Environment variable that overrides the config path.</summary>
    public const string ConfigPathVariable = "WIN_LOCKSCREEN_CONFIG";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// %USERPROFILE%\.win-lockscreen on Windows, ~/.win-lockscreen elsewhere.
    /// A plain folder in the user profile is used on purpose: packaged (MSIX) apps
    /// such as the widget see the same files as the normal desktop app.
    /// </summary>
    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".win-lockscreen");

    public static string DefaultConfigPath => Path.Combine(DataDirectory, "config.json");

    public static string ResolveConfigPath(string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return Path.GetFullPath(explicitPath);

        var fromEnv = Environment.GetEnvironmentVariable(ConfigPathVariable);
        if (!string.IsNullOrWhiteSpace(fromEnv))
            return Path.GetFullPath(fromEnv);

        return DefaultConfigPath;
    }

    /// <summary>
    /// Loads the config. If the file does not exist a starter config is written so the
    /// user has something to edit.
    /// </summary>
    public static AppConfig Load(string? explicitPath = null)
    {
        var path = ResolveConfigPath(explicitPath);

        if (!File.Exists(path))
        {
            var starter = CreateStarter();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(starter, JsonOptions));
            return starter;
        }

        var json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions)
                     ?? throw new InvalidDataException($"Could not read {path}");
        Validate(config, path);
        return config;
    }

    public static AppConfig CreateStarter() => new()
    {
        Hosts =
        {
            new HostConfig { Name = "EliteDesk", Address = "192.168.1.10", Role = "Proxmox" },
        },
    };

    private static void Validate(AppConfig config, string path)
    {
        if (config.RefreshSeconds < 15)
            config.RefreshSeconds = 15;
        if (config.TimeoutMilliseconds < 200)
            config.TimeoutMilliseconds = 200;

        for (var i = 0; i < config.Hosts.Count; i++)
        {
            var host = config.Hosts[i];
            if (string.IsNullOrWhiteSpace(host.Address))
                throw new InvalidDataException($"{path}: hosts[{i}] has no address.");
            if (string.IsNullOrWhiteSpace(host.Name))
                host.Name = host.Address;
        }
    }
}
