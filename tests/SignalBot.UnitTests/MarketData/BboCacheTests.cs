using FluentAssertions;
using SignalBot.MarketData;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class BboCacheTests
{
    [Fact]
    public void Get_UnseenSymbol_ReturnsNone()
    {
        var cache = new BboCache();
        cache.Get("ES").Should().Be(Bbo.None);
    }

    [Fact]
    public void Trade_PairsWith_MostRecentBbo_InStreamOrder()
    {
        var cache = new BboCache();

        // BBO #1 arrives, then a trade would be classified against it.
        cache.UpdateBidAsk("ES", bid: 6424.75m, bidSize: 50m, ask: 6425.00m, askSize: 40m);
        var atTrade1 = cache.Get("ES");

        // BBO moves up; a later trade pairs with the NEW book, not the old one.
        cache.UpdateBidAsk("ES", bid: 6425.00m, bidSize: 30m, ask: 6425.25m, askSize: 20m);
        var atTrade2 = cache.Get("ES");

        atTrade1.BestBid.Should().Be(6424.75m);
        atTrade1.BestAsk.Should().Be(6425.00m);
        atTrade2.BestBid.Should().Be(6425.00m);
        atTrade2.BestAsk.Should().Be(6425.25m);
    }

    [Fact]
    public void UpdateBid_Only_KeepsExistingAsk()
    {
        var cache = new BboCache();
        cache.UpdateBidAsk("NQ", 23000.00m, 5m, 23000.25m, 6m);
        cache.UpdateBid("NQ", 23000.25m, 4m); // bid steps up, ask unchanged

        var b = cache.Get("NQ");
        b.BestBid.Should().Be(23000.25m);
        b.BestAsk.Should().Be(23000.25m);
        b.HasBoth.Should().BeTrue();
    }
}
