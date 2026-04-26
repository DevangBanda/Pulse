namespace SignalBot.Core.Config;

public sealed record InstrumentConfig
{
    public string Symbol { get; init; } = "";
    public decimal TickSize { get; init; }
    public decimal TickValue { get; init; }
    public int MaxDistanceTicks { get; init; }
    public double TargetRatio { get; init; }

    /// <summary>Sierra Chart DTC symbol string, e.g. "ESU26_FUT_CME".</summary>
    public string SierraSymbol { get; init; } = "";

    /// <summary>
    /// Alias for SierraSymbol for test-factory ergonomics; init writes through to
    /// SierraSymbol when non-empty so both names are interchangeable.
    /// </summary>
    public string DtcSymbol
    {
        get => SierraSymbol;
        init => SierraSymbol = value;
    }

    /// <summary>Exchange string sent in DTC subscription messages, e.g. "CME".</summary>
    public string Exchange { get; init; } = "";

    public string DtcHost { get; init; } = "";
    public int DtcPort { get; init; }
    public int DtcSymbolId { get; init; }
}
