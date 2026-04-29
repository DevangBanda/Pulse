namespace SignalBot.Core.Config;

public sealed record ScoringWeights(double Strength, double Absorption, double Liquidity, double Context);

public sealed record SignalThresholds
{
    public ScoringWeights Weights { get; init; } = new(0.35, 0.40, 0.15, 0.10);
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
