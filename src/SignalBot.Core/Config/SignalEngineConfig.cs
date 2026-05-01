namespace SignalBot.Core.Config;

public sealed record SignalEngineConfig
{
    /// <summary>Legacy: used by AbsorptionEngine registered in the App layer.</summary>
    public LevelsFilterConfig Filter { get; init; } = new();
    public AbsorptionConfig Absorption { get; init; } = new();
    public LiquidityConfig Liquidity { get; init; } = new();
    public SignalThresholds Thresholds { get; init; } = new();

    // ── M0.5 additions ──────────────────────────────────────────────────────
    /// <summary>IANA/Windows timezone id for daily-cap session boundaries.</summary>
    public string TimezoneId { get; init; } = "America/New_York";

    /// <summary>
    /// Per-symbol instrument configs (tick size, max distance, target ratio).
    /// Keyed by the canonical trade symbol (e.g. "ES", "NQ").
    /// </summary>
    public Dictionary<string, InstrumentConfig> Instruments { get; init; } = new();

    /// <summary>
    /// Level proximity and strength filter used by the SignalEngine (M0.5+).
    /// Mirrors <see cref="Filter"/> but surfaced under the name the engine tests use.
    /// </summary>
    public LevelsFilterConfig LevelsFilter { get; init; } = new();
}
