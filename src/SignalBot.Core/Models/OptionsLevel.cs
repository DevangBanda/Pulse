using SignalBot.Core.Enums;

namespace SignalBot.Core.Models;

public sealed record OptionsLevel
{
    public Guid Id { get; init; }
    public string Source { get; init; } = "manual";
    public string SourceSymbol { get; init; } = "";
    public string TradeSymbol { get; init; } = "";
    public decimal LevelPrice { get; init; }
    public string LevelType { get; init; } = "";
    public LevelBias Bias { get; init; }
    public int Strength { get; init; }
    public string Notes { get; init; } = "";
    public DateTime ValidFromUtc { get; init; }
    public DateTime? ValidUntilUtc { get; init; }
}
