using System;
using System.Collections.Generic;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;

namespace SignalBot.IntegrationTests;

internal static class TestSignals
{
    private sealed class EmptyFeatures : IFeatureSet
    {
        public double Get(FeatureKey key) => 0d;
        public IEnumerable<FeatureKey> Keys => Array.Empty<FeatureKey>();
    }

    public static TradingSignal Make(Guid id, string symbol = "ES", double finalScore = 8.2) => new()
    {
        Id             = id,
        Symbol         = symbol,
        Direction      = SignalDirection.Short,
        SetupType      = SetupType.SellersNotRewarded,
        LevelPrice     = 6425.00m,
        LevelType      = "CALL_WALL",
        LevelStrength  = 9,
        LevelId        = Guid.NewGuid(),
        EntryReference = 6425.00m,
        Invalidation   = 6427.50m,
        Target1        = 6420.00m,
        Target2        = null,
        Features       = new EmptyFeatures(),
        AbsorptionScore      = 8.0,
        LiquidityScore       = 7.5,
        MarketContextScore   = 5.0,
        FinalScore           = finalScore,
        TimestampUtc         = new DateTime(2026, 6, 28, 20, 30, 0, DateTimeKind.Utc)
    };
}
