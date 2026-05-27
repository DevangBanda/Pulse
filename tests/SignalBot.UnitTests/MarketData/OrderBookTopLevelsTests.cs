using FluentAssertions;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using SignalBot.UnitTests.TestSupport;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public sealed class OrderBookTopLevelsTests
{
    private static OrderBook NewEs(int depth = 10) => new(tickSize: 0.25m, depthLevels: depth);

    [Fact]
    public void TopBids_returns_best_first_and_caps_at_n()
    {
        var book = NewEs();
        book.ApplySnapshot(Ev.Snap(
            bids: new[] { (6400.00m, 10), (6399.75m, 20), (6399.50m, 30) },
            asks: new[] { (6400.25m, 5), (6400.50m, 6), (6400.75m, 7) }));

        var bids = book.TopBids(2);

        bids.Should().HaveCount(2);
        bids[0].price.Should().Be(Px.FromPrice(6400.00m, 0.25m)); // highest first
        bids[0].size.Should().Be(10);
        bids[1].price.Should().Be(Px.FromPrice(6399.75m, 0.25m));
    }

    [Fact]
    public void TopAsks_returns_best_first_lowest_price()
    {
        var book = NewEs();
        book.ApplySnapshot(Ev.Snap(
            bids: new[] { (6400.00m, 10) },
            asks: new[] { (6400.75m, 7), (6400.25m, 5), (6400.50m, 6) }));

        var asks = book.TopAsks(3);

        asks[0].price.Should().Be(Px.FromPrice(6400.25m, 0.25m)); // lowest first
        asks[0].size.Should().Be(5);
        asks[2].price.Should().Be(Px.FromPrice(6400.75m, 0.25m));
    }

    [Fact]
    public void Top_on_empty_side_returns_empty()
    {
        var book = NewEs();
        book.TopBids(5).Should().BeEmpty();
        book.TopAsks(5).Should().BeEmpty();
    }

    [Fact]
    public void Top_with_nonpositive_n_returns_empty()
    {
        var book = NewEs();
        book.ApplySnapshot(Ev.Snap(new[] { (6400.00m, 10) }, new[] { (6400.25m, 10) }));
        book.TopBids(0).Should().BeEmpty();
        book.TopAsks(-1).Should().BeEmpty();
    }
}
