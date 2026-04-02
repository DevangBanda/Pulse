using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class MarketDataEventTests
{
    private static readonly DateTime Feed = new(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime Recv = new(2026, 6, 28, 14, 30, 0, 5, DateTimeKind.Utc);

    [Fact]
    public void Level2Event_IsMarketDataEvent_AndCarriesBaseFields()
    {
        var ev = new Level2Event("ES", Feed, Recv, 7, DepthSide.Bid, 6424.75m, 120, DepthAction.Update);
        ev.Should().BeAssignableTo<MarketDataEvent>();
        ev.Symbol.Should().Be("ES");
        ev.FeedTimeUtc.Should().Be(Feed);
        ev.RecvTimeUtc.Should().Be(Recv);
        ev.Sequence.Should().Be(7);
        ev.Side.Should().Be(DepthSide.Bid);
        ev.Action.Should().Be(DepthAction.Update);
    }

    [Fact]
    public void TradeEvent_CarriesAggressorAndBbo()
    {
        var ev = new TradeEvent("NQ", Feed, Recv, 9, 18000.25m, 3, AggressorSide.Buy, 18000.00m, 18000.25m);
        ev.Aggressor.Should().Be(AggressorSide.Buy);
        ev.BestBid.Should().Be(18000.00m);
        ev.BestAsk.Should().Be(18000.25m);
    }

    [Fact]
    public void SnapshotEvent_CarriesBidAndAskLadders()
    {
        var bids = new List<DepthLevel> { new(6424.75m, 100), new(6424.50m, 80) };
        var asks = new List<DepthLevel> { new(6425.00m, 90) };
        var ev = new SnapshotEvent("ES", Feed, Recv, 1, bids, asks);
        ev.Bids.Should().HaveCount(2);
        ev.Asks.Should().ContainSingle();
        ev.Bids[0].Should().Be(new DepthLevel(6424.75m, 100));
    }

    [Fact]
    public void FeedStatusEvent_CarriesStateAndReason()
    {
        var ev = new FeedStatusEvent("ES", Feed, Recv, 2, FeedHealthState.Degraded, "no heartbeat");
        ev.State.Should().Be(FeedHealthState.Degraded);
        ev.Reason.Should().Be("no heartbeat");
    }

    [Fact]
    public void QuoteEvent_CarriesBboSizes()
    {
        var ev = new QuoteEvent("ES", Feed, Recv, 3, 6424.75m, 50, 6425.00m, 60);
        ev.BestBidSize.Should().Be(50);
        ev.BestAskSize.Should().Be(60);
    }
}
