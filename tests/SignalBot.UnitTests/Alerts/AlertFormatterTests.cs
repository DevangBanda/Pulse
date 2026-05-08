using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.Alerts;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests.Alerts;

public sealed class AlertFormatterTests
{
    private sealed class FakeFeatures : IFeatureSet
    {
        private readonly Dictionary<FeatureKey, double> _v;
        public FakeFeatures(Dictionary<FeatureKey, double> v) => _v = v;
        public double Get(FeatureKey key) => _v.TryGetValue(key, out var d) ? d : 0d;
        public IEnumerable<FeatureKey> Keys => _v.Keys;
    }

    private static TradingSignal Sample() => new()
    {
        Id = Guid.NewGuid(),
        Symbol = "ES",
        Direction = SignalDirection.Short,
        SetupType = SetupType.SellersNotRewarded,
        LevelPrice = 6425.00m,
        LevelType = "CALL_WALL",
        LevelStrength = 9,
        LevelId = Guid.NewGuid(),
        EntryReference = 6425.00m,
        Invalidation = 6427.50m,
        Target1 = 6420.00m,
        Target2 = null,
        Features = new FakeFeatures(new()
        {
            [FeatureKey.DistanceToLevelTicks] = 4,
            [FeatureKey.AggBuyVolume5s] = 1850,
            [FeatureKey.MaxFavorableMoveTicks] = 2
        }),
        AbsorptionScore = 8.0,
        LiquidityScore = 7.5,
        MarketContextScore = 5.0,
        FinalScore = 8.2,
        TimestampUtc = new DateTime(2026, 6, 28, 20, 30, 0, DateTimeKind.Utc)
    };

    [Fact]
    public void Format_ends_with_the_mandatory_disclaimer()
    {
        var text = new AlertFormatter().Format(Sample());
        text.TrimEnd().Should().EndWith("Manual confirmation required.");
    }

    [Fact]
    public void Format_includes_symbol_direction_score_and_level()
    {
        var text = new AlertFormatter().Format(Sample());
        text.Should().Contain("ES SHORT");
        text.Should().Contain("6425.00");
        text.Should().Contain("strength 9/10");
        text.Should().Contain("8.2");
        text.Should().Contain("Invalidation");
    }

    [Fact]
    public void Format_contains_no_actionable_order_verb()
    {
        var text = new AlertFormatter().Format(Sample()).ToLowerInvariant();
        text.Should().NotContain("sell now");
        text.Should().NotContain("buy now");
        text.Should().NotContain("submit");
        text.Should().NotContain("flatten");
        text.Should().NotContain("place order");
    }
}
