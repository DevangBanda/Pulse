using FluentAssertions;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using SignalBot.UnitTests.TestSupport;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public sealed class OrderBookTests
{
    private static OrderBook NewEs(int depth = 10) => new(tickSize: 0.25m, depthLevels: depth);

    [Fact]
    public void Snapshot_sets_best_bid_highest_and_best_ask_lowest()
    {
        var book = NewEs();
        book.ApplySnapshot(Ev.Snap(
            bids: new[] { (6400.00m, 10), (6399.75m, 20), (6400.25m, 5) },   // intentionally unsorted
            asks: new[] { (6400.75m, 7), (6400.50m, 9), (6401.00m, 3) }));

        book.BestBid.price.Should().Be(Px.FromPrice(6400.25m, 0.25m));
        book.BestBid.size.Should().Be(5);
        book.BestAsk.price.Should().Be(Px.FromPrice(6400.50m, 0.25m));
        book.BestAsk.size.Should().Be(9);
    }

    [Fact]
    public void Spread_ticks_is_ask_minus_bid_in_ticks()
    {
        var book = NewEs();
        book.ApplySnapshot(Ev.Snap(
            bids: new[] { (6400.00m, 10) },
            asks: new[] { (6400.50m, 10) }));   // 2 ticks apart at 0.25

        book.SpreadTicks.Should().Be(2);
    }

    [Fact]
    public void Snapshot_rebuild_replaces_prior_state()
    {
        var book = NewEs();
        book.ApplySnapshot(Ev.Snap(new[] { (6400.00m, 10) }, new[] { (6400.25m, 10) }));
        book.ApplySnapshot(Ev.Snap(new[] { (6390.00m, 1) }, new[] { (6390.25m, 1) }));

        book.BestBid.price.Should().Be(Px.FromPrice(6390.00m, 0.25m));
        book.BestAsk.price.Should().Be(Px.FromPrice(6390.25m, 0.25m));
    }

    [Fact]
    public void Empty_book_reports_zero_best_and_zero_spread()
    {
        var book = NewEs();
        book.BidsEmpty.Should().BeTrue();
        book.AsksEmpty.Should().BeTrue();
        book.BestBid.size.Should().Be(0);
        book.BestAsk.size.Should().Be(0);
        book.SpreadTicks.Should().Be(0);
    }

    [Fact]
    public void Snapshot_caps_depth_per_side()
    {
        var book = NewEs(depth: 2);
        book.ApplySnapshot(Ev.Snap(
            bids: new[] { (6400.00m, 1), (6399.75m, 1), (6399.50m, 1), (6399.25m, 1) },
            asks: new[] { (6400.25m, 1), (6400.50m, 1), (6400.75m, 1), (6401.00m, 1) }));

        // Best 2 bids kept (highest), best 2 asks kept (lowest).
        book.BestBid.price.Should().Be(Px.FromPrice(6400.00m, 0.25m));
        book.BestAsk.price.Should().Be(Px.FromPrice(6400.25m, 0.25m));
    }
}
