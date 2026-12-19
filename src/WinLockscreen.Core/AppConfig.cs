using System.Collections.Generic;

namespace WinLockscreen.Core;

/// <summary>Root of config.json.</summary>
public sealed class AppConfig
{
    /// <summary>How often the lock screen image and the widget are refreshed.</summary>
    public int RefreshSeconds { get; set; } = 120;

    /// <summary>Timeout for a single ping or agent request.</summary>
    public int TimeoutMilliseconds { get; set; } = 2000;

    /// <summary>The machines to monitor.</summary>
    public List<HostConfig> Hosts { get; set; } = new();

    /// <summary>Lock screen image settings.</summary>
    public LockScreenConfig LockScreen { get; set; } = new();
}

public sealed class HostConfig
{
    /// <summary>Display name, e.g. "EliteDesk".</summary>
    public string Name { get; set; } = "";

    /// <summary>IP address or host name, e.g. "192.168.1.10".</summary>
    public string Address { get; set; } = "";

    /// <summary>Optional short description shown under the name, e.g. "Proxmox".</summary>
    public string? Role { get; set; }

    /// <summary>Port of homelab-agent. Set to 0 to only ping the host.</summary>
    public int AgentPort { get; set; } = 9123;

    /// <summary>Optional shared secret configured on the agent.</summary>
    public string? AgentToken { get; set; }
}

public sealed class LockScreenConfig
{
    /// <summary>
    /// Path to your own background image (jpg/png). Leave empty to use the built-in
    /// dark background.
    /// </summary>
    public string? BackgroundImage { get; set; }

    /// <summary>Output size used when no background image is set.</summary>
    public int Width { get; set; } = 2560;
    public int Height { get; set; } = 1440;

    /// <summary>Where the status card is drawn: TopLeft, TopRight, BottomLeft, BottomRight, Left, Right.</summary>
    public string Position { get; set; } = "Right";

    /// <summary>Card size multiplier. 1.0 is tuned for a 1440p screen.</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>Accent color as #RRGGBB.</summary>
    public string Accent { get; set; } = "#5EEAD4";

    /// <summary>Card title.</summary>
    public string Title { get; set; } = "Homelab";

    /// <summary>Darkens the background image (0 = none, 1 = black) so text stays readable.</summary>
    public double Dim { get; set; } = 0.25;
}
