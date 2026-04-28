using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class AbsoluteThresholdFeatureSourceTests
{
    private static readonly DateTime T = new(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);

    private static OptionsLevel Level() => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = 6000m,
        LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 9,
        ValidFromUtc = T.AddHours(-1)
    };

    private static AbsorptionEvent Abs(SetupType setup) => new()
    {
        Symbol = "ES",
        Level = Level(),
        SetupType = setup,
        Direction = setup == SetupType.BuyersNotRewarded ? SignalDirection.Short : SignalDirection.Long,
        AggBuyVolume5s = 1800, AggSellVolume5s = 200,
        AggBuyVolume30s = 5000, AggSellVolume30s = 1000,
        LargeBuyCount = 4, LargeSellCount = 1,
        MaxFavorableMoveTicks = 2, MaxAdverseMoveTicks = 5,
        BidDepthNear = 300, AskDepthNear = 900, BookImbalance = -0.5m,
        DistanceToLevelTicks = 3,
        ReloadApproximationScore = 7.0, PullApproximationScore = 1.0,
        DepthPersistenceScore = 8.0, LiquidityScore = 7.5,
        ReferencePrice = Px.FromPrice(6000m, 0.25m),
        FeedTimeUtc = T
    };

    private static AbsorptionContext Ctx(SetupType setup) =>
        new(Abs(setup), Level(), T);

    [Fact]
    public void Emits_all_decision_keys()
    {
        var sut = new AbsoluteThresholdFeatureSource();
        var fs = sut.Build(Ctx(SetupType.BuyersNotRewarded));

        fs.Keys.Should().BeEquivalentTo(new[]
        {
            FeatureKey.DistanceToLevelTicks, FeatureKey.LevelStrength,
            FeatureKey.AggBuyVolume5s, FeatureKey.AggSellVolume5s,
            FeatureKey.AggBuyVolume30s, FeatureKey.AggSellVolume30s,
            FeatureKey.LargeBuyCount, FeatureKey.LargeSellCount,
            FeatureKey.MaxFavorableMoveTicks, FeatureKey.MaxAdverseMoveTicks,
            FeatureKey.BidDepthNear, FeatureKey.AskDepthNear, FeatureKey.BookImbalance,
            FeatureKey.ReloadApproximation, FeatureKey.PullApproximation,
            FeatureKey.DepthPersistence, FeatureKey.RewardFailureRatio
        });
    }

    [Fact]
    public void Copies_raw_measurements_verbatim()
    {
        var sut = new AbsoluteThresholdFeatureSource();
        var fs = sut.Build(Ctx(SetupType.BuyersNotRewarded));

        fs.Get(FeatureKey.DistanceToLevelTicks).Should().Be(3);
        fs.Get(FeatureKey.LevelStrength).Should().Be(9);
        fs.Get(FeatureKey.AggBuyVolume5s).Should().Be(1800);
        fs.Get(FeatureKey.MaxFavorableMoveTicks).Should().Be(2);
        fs.Get(FeatureKey.BookImbalance).Should().BeApproximately(-0.5, 1e-9);
        fs.Get(FeatureKey.ReloadApproximation).Should().Be(7.0);
    }

    [Fact]
    public void RewardFailureRatio_uses_buy_volume_for_buyers_not_rewarded()
    {
        var sut = new AbsoluteThresholdFeatureSource();
        var fs = sut.Build(Ctx(SetupType.BuyersNotRewarded));
        // 1800 / max(1, 2) = 900
        fs.Get(FeatureKey.RewardFailureRatio).Should().Be(900.0);
    }

    [Fact]
    public void RewardFailureRatio_uses_sell_volume_for_sellers_not_rewarded()
    {
        var sut = new AbsoluteThresholdFeatureSource();
        var fs = sut.Build(Ctx(SetupType.SellersNotRewarded));
        // sell vol 200 / max(1, 2) = 100
        fs.Get(FeatureKey.RewardFailureRatio).Should().Be(100.0);
    }

    [Fact]
    public void RewardFailureRatio_guards_zero_favorable_move_with_one()
    {
        var sut = new AbsoluteThresholdFeatureSource();
        var abs = Abs(SetupType.BuyersNotRewarded) with { MaxFavorableMoveTicks = 0 };
        var fs = sut.Build(new AbsorptionContext(abs, Level(), T));
        // 1800 / max(1, 0) = 1800
        fs.Get(FeatureKey.RewardFailureRatio).Should().Be(1800.0);
    }

    [Fact]
    public void Never_emits_outcome_labels()
    {
        // The FeatureKey enum has no MFE/MAE/realized-R/time-to-target members at all,
        // so the structural guarantee is: every emitted key is a known decision key.
        var sut = new AbsoluteThresholdFeatureSource();
        var fs = sut.Build(Ctx(SetupType.BuyersNotRewarded));
        var forbiddenNames = new[]
        {
            "Mfe", "MFE", "Mae", "MAE", "RealizedR", "TimeToTarget", "TimeToMfe", "TimeToMae", "Outcome", "Result"
        };
        foreach (var key in fs.Keys)
            forbiddenNames.Should().NotContain(key.ToString());
    }
}
