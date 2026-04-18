using FluentAssertions;
using SignalBot.Absorption;
using SignalBot.Core.Config;
using Xunit;

namespace SignalBot.UnitTests.Absorption;

public sealed class LiquidityApproximatorTests
{
    private static LiquidityApproximator New() => new(new LiquidityConfig
    {
        DepthPersistenceWeight = 0.5,
        ReloadWeight = 0.3,
        ImbalanceWeight = 0.2,
        PullPenaltyWeight = 0.5
    });

    [Fact]
    public void Strong_persistence_and_reload_with_favoring_imbalance_scores_high()
    {
        var s = New().Compute(new LiquidityInputs(
            baselineRestingSize: 100,
            currentRestingSize: 110,     // depth held / grew despite aggression
            aggressiveVolumeIntoSide: 80,
            refilledSize: 70,            // most of what was hit refilled (reload)
            removedSize: 0,              // nothing pulled without trades
            favoringImbalance: 0.6m));   // resting side heavier near level

        s.DepthPersistence.Should().BeGreaterThan(7.0);
        s.Reload.Should().BeGreaterThan(7.0);
        s.Pull.Should().Be(0.0);
        s.Composite.Should().BeGreaterThan(7.0);
        s.Composite.Should().BeLessThanOrEqualTo(10.0);
    }

    [Fact]
    public void Pull_without_trades_lowers_composite()
    {
        var s = New().Compute(new LiquidityInputs(
            baselineRestingSize: 100,
            currentRestingSize: 20,      // depth collapsed
            aggressiveVolumeIntoSide: 5, // but almost no trades to explain it
            refilledSize: 0,
            removedSize: 75,             // pulled, not absorbed
            favoringImbalance: -0.3m));

        s.Pull.Should().BeGreaterThan(6.0);     // strong pull flag
        s.DepthPersistence.Should().BeLessThan(3.0);
        s.Composite.Should().BeLessThan(3.0);
        s.Composite.Should().BeGreaterThanOrEqualTo(0.0);
    }

    [Fact]
    public void Composite_is_always_clamped_to_0_10()
    {
        var s = New().Compute(new LiquidityInputs(
            baselineRestingSize: 1,
            currentRestingSize: 100000,
            aggressiveVolumeIntoSide: 1,
            refilledSize: 100000,
            removedSize: 0,
            favoringImbalance: 1m));
        s.Composite.Should().BeLessThanOrEqualTo(10.0);
        s.Composite.Should().BeGreaterThanOrEqualTo(0.0);
    }

    [Fact]
    public void Zero_activity_yields_neutral_low_composite_without_throwing()
    {
        var s = New().Compute(new LiquidityInputs(0, 0, 0, 0, 0, 0m));
        s.Reload.Should().Be(0.0);
        s.Pull.Should().Be(0.0);
        s.DepthPersistence.Should().Be(0.0);
        s.Composite.Should().BeGreaterThanOrEqualTo(0.0);
    }
}
