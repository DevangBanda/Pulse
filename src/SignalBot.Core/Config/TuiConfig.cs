namespace SignalBot.Core.Config;

/// <summary>
/// Terminal live-monitoring UI settings (bound from SignalBot:Tui). Disabled by
/// default so headless + web behavior is unchanged unless explicitly enabled.
/// </summary>
public sealed record TuiConfig
{
    /// <summary>Master switch. When false, no TUI services are registered.</summary>
    public bool Enabled { get; init; } = false;

    /// <summary>Symbol whose book/trades/signals are shown. Null → first configured instrument.</summary>
    public string? Symbol { get; init; } = null;

    /// <summary>Redraw frequency (frames/sec). Clamped to ≥ 1 at use.</summary>
    public int RefreshHz { get; init; } = 7;

    /// <summary>Depth levels shown per side in the ladder.</summary>
    public int DepthLevels { get; init; } = 10;

    /// <summary>Recent trades retained for the Time &amp; Sales panel.</summary>
    public int RecentTrades { get; init; } = 30;

    /// <summary>Recent signals retained for the Signals panel.</summary>
    public int RecentSignals { get; init; } = 12;

    /// <summary>Minimum gap between snapshot builds on the hot path (ms).</summary>
    public int SnapshotThrottleMs { get; init; } = 100;

    /// <summary>Serilog file sink path used when the TUI owns the console.</summary>
    public string LogFilePath { get; init; } = "logs/signalbot-tui-.log";
}
