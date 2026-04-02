using SignalBot.Core.Enums;

namespace SignalBot.Core.Models;

public sealed record AbsorptionEvent
{
    public string Symbol { get; init; } = "";
    public OptionsLevel Level { get; init; } = default!;
    public SetupType SetupType { get; init; }
    public SignalDirection Direction { get; init; }
    public long AggBuyVolume5s { get; init; }
    public long AggSellVolume5s { get; init; }
    public long AggBuyVolume30s { get; init; }
    public long AggSellVolume30s { get; init; }
    public int LargeBuyCount { get; init; }
    public int LargeSellCount { get; init; }
    public int MaxFavorableMoveTicks { get; init; }
    public int MaxAdverseMoveTicks { get; init; }
    public int BidDepthNear { get; init; }
    public int AskDepthNear { get; init; }
    public decimal BookImbalance { get; init; }
    public int DistanceToLevelTicks { get; init; }
    public double ReloadApproximationScore { get; init; }
    public double PullApproximationScore { get; init; }
    public double DepthPersistenceScore { get; init; }
    public double LiquidityScore { get; init; }
    public Px ReferencePrice { get; init; }
    public DateTime FeedTimeUtc { get; init; }
}
