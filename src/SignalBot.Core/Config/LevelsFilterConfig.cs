namespace SignalBot.Core.Config;

public sealed record LevelsFilterConfig
{
    public Dictionary<string, int> MaxDistanceTicks { get; init; } = new();
    public int MinLevelStrength { get; init; } = 1;
    public int MaxLevelAgeMinutes { get; init; } = 0;
}
