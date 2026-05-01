using FluentAssertions;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class SignalScorerTests
{
    private static readonly DateTime T = new(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);

    private static OptionsLevel Level(int strength) => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = 6000m,
        LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = strength,
        ValidFromUtc = T.AddHours(-1)
    };

    private static IFeatureSet Features(double rewardFailureRatio) =>
        new ImmutableFeatureSet(new Dictionary<FeatureKey, double>
        {
            [FeatureKey.LevelStrength] = 0, // unused by scorer; strength comes from level
            [FeatureKey.RewardFailureRatio] = rewardFailureRatio
        });

    private static SignalThresholds Thresholds(double targetRatio = 50.0) => new()
    {
        Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
        MinFinalScore = 7.5,
        TargetRatio = new Dictionary<string, double> { ["ES"] = targetRatio }
    };

    [Fact]
    public void MarketContext_is_neutral_five()
    {
        var sut = new SignalScorer();
        var (_, _, context, _) = sut.Score(Features(50.0), Level(9), liquidityScore: 8.0, Thresholds(), "ES");
        context.Should().Be(5.0);
    }

    [Theory]
    // reward_failure_ratio, target_ratio → expected absorption (clamped 0..10)
    [InlineData(50.0, 50.0, 10.0)]   // exactly target → 10
    [InlineData(25.0, 50.0, 5.0)]    // half target → 5
    [InlineData(0.0, 50.0, 0.0)]     // no failure → 0
    [InlineData(100.0, 50.0, 10.0)]  // double target → clamps at 10
    [InlineData(10.0, 50.0, 2.0)]    // 10*10/50 = 2
    public void AbsorptionScore_clamps_to_0_10(double rfr, double target, double expected)
    {
        var sut = new SignalScorer();
        var (absorption, _, _, _) = sut.Score(Features(rfr), Level(9), liquidityScore: 8.0, Thresholds(target), "ES");
        absorption.Should().BeApproximately(expected, 1e-9);
    }

    [Fact]
    public void FinalScore_is_weighted_sum()
    {
        var sut = new SignalScorer();
        // strength 8, absorption: rfr 50/target 50 → 10, liquidity 7, context 5
        var (absorption, liquidity, context, final) =
            sut.Score(Features(50.0), Level(8), liquidityScore: 7.0, Thresholds(50.0), "ES");

        absorption.Should().Be(10.0);
        liquidity.Should().Be(7.0);
        context.Should().Be(5.0);
        // 0.35*8 + 0.40*10 + 0.15*7 + 0.10*5 = 2.8 + 4.0 + 1.05 + 0.5 = 8.35
        final.Should().BeApproximately(8.35, 1e-9);
    }

    [Fact]
    public void Uses_per_symbol_target_ratio_and_falls_back_to_one_if_missing()
    {
        var sut = new SignalScorer();
        var th = Thresholds(50.0); // only ES present
        // NQ missing → fallback target_ratio = 1.0 → 10*rfr/1 clamps at 10 for any rfr>=1
        var (absorption, _, _, _) = sut.Score(Features(0.5), Level(9), liquidityScore: 5.0, th, "NQ");
        // 10 * 0.5 / 1.0 = 5.0
        absorption.Should().BeApproximately(5.0, 1e-9);
    }

    [Fact]
    public void Scorer_does_not_read_any_clock()
    {
        // Purity guard: the scorer has no IClock field/parameter.
        var ctors = typeof(SignalScorer).GetConstructors();
        ctors.Should().OnlyContain(c => c.GetParameters().Length == 0);
        typeof(SignalScorer).GetFields(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Should().BeEmpty();
    }
}
