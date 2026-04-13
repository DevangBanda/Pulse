using SignalBot.Core.Enums;
using SignalBot.Core.Features;

namespace SignalBot.Core.Models;

public sealed record TradingSignal
{
    public Guid Id { get; init; }
    public string Symbol { get; init; } = "";
    public SignalDirection Direction { get; init; }
    public SetupType SetupType { get; init; }
    public decimal LevelPrice { get; init; }
    public string LevelType { get; init; } = "";
    public int LevelStrength { get; init; }
    public Guid? LevelId { get; init; }
    public decimal EntryReference { get; init; }
    public decimal Invalidation { get; init; }
    public decimal? Target1 { get; init; }
    public decimal? Target2 { get; init; }
    public IFeatureSet Features { get; init; } = default!;
    public double AbsorptionScore { get; init; }
    public double LiquidityScore { get; init; }
    public double MarketContextScore { get; init; }
    public double FinalScore { get; init; }
    public DateTime TimestampUtc { get; init; }
    public string AlertText { get; init; } = "";
}
