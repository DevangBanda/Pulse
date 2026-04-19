using FluentAssertions;
using SignalBot.Absorption;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests.Absorption;

public sealed class AbsorptionEngineTests
{
    private static AbsorptionConfig Absorb() => new()
    {
        WindowMs = 5000,
        ContextWindowMs = 30000,
        MaxRewardTicks = 4,
        MinAggressiveVolume = new Dictionary<string, int> { ["ES"] = 500 },
        LargeTradeThreshold = new Dictionary<string, int> { ["ES"] = 50 }
    };

    private static LiquidityConfig Liq() => new() { MinLiquidityScore = 6.0 };

    private static OptionsLevel Resistance(decimal price = 6400.00m) => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = price,
        LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 8
    };

    [Fact]
    public void BuyersNotRewarded_fires_when_aggression_high_reward_low_liquidity_strong()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs(
            Symbol: "ES", DistanceToLevelTicks: 1,
            AggBuyVolume5s: 800, AggSellVolume5s: 50,
            MaxFavorableMoveTicks: 2, LiquidityScore: 7.5);

        d.Fires(Resistance(), inputs, maxDistanceTicks: 8).Should().BeTrue();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_when_buyers_rewarded_price_moved()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs(
            Symbol: "ES", DistanceToLevelTicks: 1,
            AggBuyVolume5s: 800, AggSellVolume5s: 50,
            MaxFavorableMoveTicks: 6,   // > MaxRewardTicks(4) -> buyers WERE rewarded
            LiquidityScore: 7.5);

        d.Fires(Resistance(), inputs, maxDistanceTicks: 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_below_min_aggressive_volume()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, AggBuyVolume5s: 300, AggSellVolume5s: 10,
            MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(Resistance(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_when_too_far_from_level()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", DistanceToLevelTicks: 12,
            AggBuyVolume5s: 800, AggSellVolume5s: 0, MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(Resistance(), inputs, maxDistanceTicks: 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_when_liquidity_weak()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, 800, 0, MaxFavorableMoveTicks: 1, LiquidityScore: 4.0);
        d.Fires(Resistance(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_on_support_level()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var support = Resistance() with { Bias = LevelBias.Support };
        var inputs = new DetectorInputs("ES", 1, 800, 0, MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(support, inputs, 8).Should().BeFalse();
    }

    private static OptionsLevel Support(decimal price = 6380.00m) => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = price,
        LevelType = "GAMMA_SUPPORT", Bias = LevelBias.Support, Strength = 7
    };

    [Fact]
    public void SellersNotRewarded_fires_when_sell_aggression_high_reward_low_liquidity_strong()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", DistanceToLevelTicks: 1,
            AggBuyVolume5s: 30, AggSellVolume5s: 900,
            MaxFavorableMoveTicks: 2, LiquidityScore: 8.0);
        d.Fires(Support(), inputs, 8).Should().BeTrue();
    }

    [Fact]
    public void SellersNotRewarded_does_not_fire_when_sellers_rewarded_price_dropped()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, AggBuyVolume5s: 0, AggSellVolume5s: 900,
            MaxFavorableMoveTicks: 7,   // > MaxRewardTicks -> sellers WERE rewarded (price fell)
            LiquidityScore: 8.0);
        d.Fires(Support(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void SellersNotRewarded_does_not_fire_below_min_sell_volume()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, 0, AggSellVolume5s: 200, MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(Support(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void SellersNotRewarded_does_not_fire_on_resistance_level()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, 0, 900, 1, 9.0);
        d.Fires(Resistance(), inputs, 8).Should().BeFalse();
    }
}
