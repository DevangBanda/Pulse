using FluentAssertions;
using SignalBot.Absorption;
using SignalBot.Core.Enums;
using SignalBot.UnitTests.TestSupport;
using Xunit;

namespace SignalBot.UnitTests.Absorption;

public sealed class RollingTradeWindowTests
{
    private static RollingTradeWindow W() => new(TimeSpan.FromSeconds(5));

    [Fact]
    public void Aggregates_buy_and_sell_volume_incrementally()
    {
        var w = W();
        w.Add(Ev.Trade(6400m, 10, AggressorSide.Buy,  atSec: 0), Ev.T(0));
        w.Add(Ev.Trade(6400m, 4,  AggressorSide.Sell, atSec: 1), Ev.T(1));
        w.Add(Ev.Trade(6400m, 6,  AggressorSide.Buy,  atSec: 2), Ev.T(2));

        w.AggBuyVolume.Should().Be(16);
        w.AggSellVolume.Should().Be(4);
        w.Count.Should().Be(3);
    }

    [Fact]
    public void Unknown_aggressor_counts_in_neither_total()
    {
        var w = W();
        w.Add(Ev.Trade(6400m, 9, AggressorSide.Unknown, atSec: 0), Ev.T(0));
        w.AggBuyVolume.Should().Be(0);
        w.AggSellVolume.Should().Be(0);
        w.Count.Should().Be(1);
    }

    [Fact]
    public void Expires_trades_older_than_window_on_add()
    {
        var w = W();
        w.Add(Ev.Trade(6400m, 10, AggressorSide.Buy, atSec: 0), Ev.T(0));
        // now = 6.0s; the 0s trade is 6s old > 5s window -> expired.
        w.Add(Ev.Trade(6400m, 3, AggressorSide.Buy, atSec: 6), Ev.T(6));

        w.AggBuyVolume.Should().Be(3);
        w.Count.Should().Be(1);
    }

    [Fact]
    public void Boundary_exactly_window_is_retained()
    {
        var w = W();
        w.Add(Ev.Trade(6400m, 10, AggressorSide.Buy, atSec: 0), Ev.T(0));
        // now = 5.0s exactly; age == window (not > window) -> retained.
        w.Add(Ev.Trade(6400m, 2, AggressorSide.Buy, atSec: 5), Ev.T(5));

        w.AggBuyVolume.Should().Be(12);
        w.Count.Should().Be(2);
    }

    [Fact]
    public void Large_counts_use_threshold_per_side()
    {
        var w = W();
        w.Add(Ev.Trade(6400m, 60, AggressorSide.Buy,  atSec: 0), Ev.T(0)); // >=50
        w.Add(Ev.Trade(6400m, 49, AggressorSide.Buy,  atSec: 1), Ev.T(1)); // <50
        w.Add(Ev.Trade(6400m, 55, AggressorSide.Sell, atSec: 2), Ev.T(2)); // >=50

        w.LargeBuyCount(50).Should().Be(1);
        w.LargeSellCount(50).Should().Be(1);
    }
}
