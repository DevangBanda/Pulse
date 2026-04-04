namespace SignalBot.Core.Config;

public sealed record AbsorptionConfig
{
    public int ShortWindowSeconds { get; init; } = 5;
    public int LongWindowSeconds { get; init; } = 30;
    public int LargeTradeThreshold { get; init; } = 25;
    public int DepthNearTicks { get; init; } = 4;
}
