namespace SignalBot.Core.Config;

public sealed record InstrumentConfig
{
    public string Symbol { get; init; } = "";
    public decimal TickSize { get; init; }
    public decimal TickValue { get; init; }
    public int MaxDistanceTicks { get; init; }
    public double TargetRatio { get; init; }
    public string SierraSymbol { get; init; } = "";
    public string DtcHost { get; init; } = "";
    public int DtcPort { get; init; }
    public int DtcSymbolId { get; init; }
}
