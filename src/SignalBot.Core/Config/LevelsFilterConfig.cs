namespace SignalBot.Core.Config;

public sealed record LevelsFilterConfig
{
    public int MaxDistanceTicks { get; init; } = 8;
    public int MinStrength { get; init; } = 1;
}
