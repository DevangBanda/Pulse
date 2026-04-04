namespace SignalBot.Core.Config;

public sealed record SignalEngineConfig
{
    public LevelsFilterConfig Filter { get; init; } = new();
    public AbsorptionConfig Absorption { get; init; } = new();
    public LiquidityConfig Liquidity { get; init; } = new();
    public SignalThresholds Thresholds { get; init; } = new();
}
