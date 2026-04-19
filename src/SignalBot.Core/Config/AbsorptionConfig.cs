namespace SignalBot.Core.Config;

public sealed record AbsorptionConfig
{
    // Legacy millisecond aliases kept for JSON-binding compatibility.
    public int ShortWindowSeconds { get; init; } = 5;
    public int LongWindowSeconds { get; init; } = 30;
    public int DepthNearTicks { get; init; } = 4;

    // Detector fields (03 §4). WindowMs / ContextWindowMs mirror Short/LongWindowSeconds
    // as millisecond values so callers can use either unit.
    public int WindowMs { get; init; } = 5_000;
    public int ContextWindowMs { get; init; } = 30_000;
    public int MaxRewardTicks { get; init; } = 4;

    // Per-symbol thresholds. Dictionary<string,int> so ES/NQ can differ.
    // LargeTradeThreshold replaces the old flat int of the same name.
    public Dictionary<string, int> MinAggressiveVolume { get; init; } = new();
    public Dictionary<string, int> LargeTradeThreshold { get; init; } = new();
}
