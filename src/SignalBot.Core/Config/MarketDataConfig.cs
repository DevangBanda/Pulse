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

    // DTC connection settings (live Sierra Chart adapter).
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 11099;
    public string? Username { get; init; }
    public string? Password { get; init; }

    public int DepthLevels { get; init; } = 10;
    public int HeartbeatSeconds { get; init; } = 10;
    public int StalenessMs { get; init; } = 4000;
    public int MaxSpreadTicks { get; init; } = 20;

    // Nested backoff config (canonical form, used by appsettings).
    public BackoffConfig Backoff { get; init; } = new();

    // Flat backoff accessors for test-factory ergonomics; write through to Backoff.
    public int BackoffBaseMs
    {
        get => Backoff.BaseMs;
        init => Backoff = Backoff with { BaseMs = value };
    }

    public int BackoffMaxMs
    {
        get => Backoff.MaxMs;
        init => Backoff = Backoff with { MaxMs = value };
    }

    public double BackoffJitterFraction
    {
        get => Backoff.JitterFraction;
        init => Backoff = Backoff with { JitterFraction = value };
    }

    public int BackoffSeed
    {
        get => Backoff.Seed;
        init => Backoff = Backoff with { Seed = value };
    }
}
