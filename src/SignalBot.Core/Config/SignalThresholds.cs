namespace SignalBot.Core.Config;

public sealed record ScoringWeights
{
    public double Strength { get; init; } = 0.35;
    public double Absorption { get; init; } = 0.40;
    public double Liquidity { get; init; } = 0.15;
    public double Context { get; init; } = 0.10;
}

public sealed record SignalThresholds
{
    public ScoringWeights Weights { get; init; } = new();
    public double MinFinalScore { get; init; } = 7.5;
    public int CooldownSeconds { get; init; } = 120;
    public int MaxSignalsPerSymbolPerDay { get; init; } = 10;
    public LiquidityWeights Liquidity { get; init; } = new();
    public Dictionary<string, double> TargetRatio { get; init; } = new();
}

public sealed record LiquidityWeights
{
    public double ReloadWeight { get; init; } = 0.4;
    public double PullWeight { get; init; } = 0.3;
    public double PersistenceWeight { get; init; } = 0.3;
}
