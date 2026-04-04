namespace SignalBot.Core.Config;

public sealed record LiquidityConfig
{
    public double ReloadWeight { get; init; } = 0.4;
    public double PullWeight { get; init; } = 0.3;
    public double PersistenceWeight { get; init; } = 0.3;
}
