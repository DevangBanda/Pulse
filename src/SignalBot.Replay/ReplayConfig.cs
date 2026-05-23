using SignalBot.Core.Config;

namespace SignalBot.Replay;

/// <summary>
/// Production-strength engine config for NQ replay. Mirrors appsettings.json Engine
/// section; MinLevelStrength=1 and MaxLevelAgeMinutes=0 (no age gating across a session).
/// </summary>
public static class ReplayConfig
{
    public static (SignalEngineConfig cfg, InstrumentConfig inst) Build(
        string symbol, decimal tickSize, int maxDistanceTicks)
    {
        var inst = new InstrumentConfig
        {
            Symbol = symbol, TickSize = tickSize,
            MaxDistanceTicks = maxDistanceTicks, TargetRatio = 2.0
        };

        var absorption = new AbsorptionConfig
        {
            WindowMs = 5_000, ContextWindowMs = 30_000, MaxRewardTicks = 4, DepthNearTicks = 4,
            MinAggressiveVolume = new Dictionary<string, int> { ["ES"] = 500, ["NQ"] = 200 },
            LargeTradeThreshold = new Dictionary<string, int> { ["ES"] = 50, ["NQ"] = 25 },
        };
        var liquidity = new LiquidityConfig
        {
            ReloadWeight = 0.4, PullPenaltyWeight = 0.1, DepthPersistenceWeight = 0.3,
            ImbalanceWeight = 0.2, MinLiquidityScore = 6.0,
        };

        var cfg = new SignalEngineConfig
        {
            Absorption = absorption,
            Liquidity = liquidity,
            Thresholds = new SignalThresholds
            {
                Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
                MinFinalScore = 7.5, CooldownSeconds = 120, MaxSignalsPerSymbolPerDay = 1000,
            },
            LevelsFilter = new LevelsFilterConfig
            {
                MaxDistanceTicks = new Dictionary<string, int> { [symbol] = maxDistanceTicks },
                MinLevelStrength = 1, MaxLevelAgeMinutes = 0,
            },
            Instruments = new Dictionary<string, InstrumentConfig> { [symbol] = inst },
            TimezoneId = "America/New_York",
        };
        return (cfg, inst);
    }
}
