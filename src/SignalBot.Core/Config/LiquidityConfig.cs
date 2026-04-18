namespace SignalBot.Core.Config;

public sealed record LiquidityConfig
{
    public double DepthPersistenceWeight { get; init; } = 0.3;
    public double ReloadWeight { get; init; } = 0.4;
    public double ImbalanceWeight { get; init; } = 0.2;
    public double PullPenaltyWeight { get; init; } = 0.1;
}
