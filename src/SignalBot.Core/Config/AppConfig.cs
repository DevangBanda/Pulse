namespace SignalBot.Core.Config;

public sealed record AppConfig
{
    public MarketDataConfig MarketData { get; init; } = new();
    public LevelsConfig Levels { get; init; } = new();
    public SignalEngineConfig Engine { get; init; } = new();
    public AlertsConfig Alerts { get; init; } = new();
    public TuiConfig Tui { get; init; } = new();
    public IReadOnlyList<InstrumentConfig> Instruments { get; init; } = Array.Empty<InstrumentConfig>();
    public string DatabasePath { get; init; } = "data/signals.db";
    public string TimezoneId { get; init; } = "America/New_York";
}
