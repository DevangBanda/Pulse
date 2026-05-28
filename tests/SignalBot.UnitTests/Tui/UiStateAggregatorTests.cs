using FluentAssertions;
using SignalBot.App.Tui;
using SignalBot.Core.Enums;
using SignalBot.UnitTests.TestSupport;
using Xunit;

namespace SignalBot.UnitTests.Tui;

public sealed class UiStateAggregatorTests
{
    private static UiStateAggregator NewEs(int depth = 10, int trades = 5) =>
        new(symbol: "ES", tickSize: 0.25m, depthLevels: depth, tradeCapacity: trades);

    [Fact]
    public void Snapshot_reflects_best_bid_ask_and_ladder()
    {
        var agg = NewEs();
        agg.Observe(Ev.Snap(
            bids: new[] { (6400.00m, 10), (6399.75m, 20) },
            asks: new[] { (6400.25m, 5), (6400.50m, 6) }));

        var s = agg.BuildSnapshot();

        s.Symbol.Should().Be("ES");
        s.BestBidPrice.Should().Be(6400.00m);
        s.BestBidSize.Should().Be(10);
        s.BestAskPrice.Should().Be(6400.25m);
        s.SpreadTicks.Should().Be(1);
        s.Bids[0].Price.Should().Be(6400.00m);
        s.Asks[0].Price.Should().Be(6400.25m);
    }

    [Fact]
    public void Trade_ring_keeps_newest_and_drops_oldest()
    {
        var agg = NewEs(trades: 2);
        agg.Observe(Ev.Trade(6400.00m, 1, AggressorSide.Buy, atSec: 0, seq: 1));
        agg.Observe(Ev.Trade(6400.25m, 2, AggressorSide.Sell, atSec: 1, seq: 2));
        agg.Observe(Ev.Trade(6400.50m, 3, AggressorSide.Buy, atSec: 2, seq: 3));

        var s = agg.BuildSnapshot();

        s.RecentTrades.Should().HaveCount(2);
        s.RecentTrades[0].Price.Should().Be(6400.25m); // oldest surviving
        s.RecentTrades[1].Price.Should().Be(6400.50m); // newest last
        s.RecentTrades[1].Aggressor.Should().Be(AggressorSide.Buy);
    }

    [Fact]
    public void Events_for_other_symbols_are_ignored()
    {
        var agg = NewEs();
        agg.Observe(Ev.Snap(new[] { (5000.00m, 9) }, new[] { (5000.25m, 9) }, sym: "NQ"));

        var s = agg.BuildSnapshot();

        s.BestBidPrice.Should().BeNull();
        s.Bids.Should().BeEmpty();
        s.EventCount.Should().Be(0);
    }

    [Fact]
    public void Feed_status_updates_health()
    {
        var agg = NewEs();
        agg.Observe(new SignalBot.Core.Models.FeedStatusEvent(
            "ES", Ev.T(0), Ev.T(0), 1, FeedHealthState.Degraded, "test"));

        agg.BuildSnapshot().Health.Should().Be(FeedHealthState.Degraded);
    }

    [Fact]
    public void Event_count_increments_for_relevant_events()
    {
        var agg = NewEs();
        agg.Observe(Ev.Snap(new[] { (6400.00m, 1) }, new[] { (6400.25m, 1) }));
        agg.Observe(Ev.Trade(6400.00m, 1, AggressorSide.Buy, atSec: 1, seq: 2));

        agg.BuildSnapshot().EventCount.Should().Be(2);
    }
}
