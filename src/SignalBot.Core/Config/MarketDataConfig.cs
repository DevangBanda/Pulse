namespace SignalBot.Core.Config;

public sealed record BackoffConfig
{
    public int BaseMs { get; init; } = 1000;
    public int MaxMs { get; init; } = 30000;
    public double JitterFraction { get; init; } = 0.2;
    public int Seed { get; init; } = 0;
}

public sealed record MarketDataConfig
{
    public string Source { get; init; } = "fake";
    public int DepthLevels { get; init; } = 10;
    public int HeartbeatSeconds { get; init; } = 10;
    public int StalenessMs { get; init; } = 4000;
    public int MaxSpreadTicks { get; init; } = 20;
    public BackoffConfig Backoff { get; init; } = new();
}
