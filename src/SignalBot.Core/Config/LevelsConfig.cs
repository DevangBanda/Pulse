namespace SignalBot.Core.Config;

public sealed record LevelsConfig
{
    public string FilePath { get; init; } = "config/manual-levels.json";
    public bool HotReload { get; init; } = true;
}
