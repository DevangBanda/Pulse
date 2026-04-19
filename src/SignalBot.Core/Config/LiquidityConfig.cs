namespace SignalBot.Core.Config;

public sealed record LiquidityConfig
{
    public double DepthPersistenceWeight { get; init; } = 0.3;
    public double ReloadWeight { get; init; } = 0.4;
    public double ImbalanceWeight { get; init; } = 0.2;
    public double PullPenaltyWeight { get; init; } = 0.1;

    /// <summary>
    /// Minimum composite LiquidityScore (03 §6) for a detector to fire.
    /// Score is in [0, 10]; default 6.0 matches 03 §4.
    /// </summary>
    public double MinLiquidityScore { get; init; } = 6.0;
}
