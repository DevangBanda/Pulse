namespace SignalBot.Core.Config;

public sealed record AlertsConfig
{
    public bool Desktop { get; init; } = true;
    public bool Sound { get; init; } = true;
    public string? SoundPath { get; init; } = null;
    public bool Telegram { get; init; } = false;
    public bool Discord { get; init; } = false;
    // Convenience aliases used by plan Task 9 tests
    public bool DesktopEnabled { get => Desktop; init => Desktop = value; }
    public bool SoundEnabled { get => Sound; init => Sound = value; }
}
