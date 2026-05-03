namespace SignalBot.Journal.Rows;

// Dapper materialization target; columns mapped explicitly via SQL aliases.
internal sealed class LevelRow
{
    public string Id { get; init; } = "";
    public string Source { get; init; } = "";
    public string SourceSymbol { get; init; } = "";
    public string TradeSymbol { get; init; } = "";
    public double LevelPrice { get; init; }
    public string LevelType { get; init; } = "";
    public string Bias { get; init; } = "";
    public long Strength { get; init; }
    public string? Notes { get; init; }
    public string ValidFromUtc { get; init; } = "";
    public string? ValidUntilUtc { get; init; }
}
