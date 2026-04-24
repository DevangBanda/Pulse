using FluentAssertions;
using SignalBot.Core.Enums;          // AggressorSide
using SignalBot.MarketData;          // TradeClassifier, Bbo
using SignalBot.MarketData.Dtc;      // AtBidOrAsk
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class TradeClassifierTests
{
    private static readonly Bbo Book = new(BestBid: 6424.75m, BestAsk: 6425.00m, HasBid: true, HasAsk: true);

    [Theory]
    // feed flag present -> trust it regardless of price
    [InlineData(AtBidOrAsk.AtAsk, 6424.75, AggressorSide.Buy)]   // flag AtAsk = buyer aggressor
    [InlineData(AtBidOrAsk.AtBid, 6425.00, AggressorSide.Sell)]  // flag AtBid = seller aggressor
    // no flag -> BBO comparison
    [InlineData(AtBidOrAsk.Unset, 6425.00, AggressorSide.Buy)]   // price >= ask
    [InlineData(AtBidOrAsk.Unset, 6425.25, AggressorSide.Buy)]   // price above ask
    [InlineData(AtBidOrAsk.Unset, 6424.75, AggressorSide.Sell)]  // price <= bid
    [InlineData(AtBidOrAsk.Unset, 6424.50, AggressorSide.Sell)]  // price below bid
    [InlineData(AtBidOrAsk.Unset, 6424.875, AggressorSide.Unknown)] // strictly between
    public void Classify_WithBook(AtBidOrAsk feedSide, double price, AggressorSide expected)
    {
        TradeClassifier.Classify(feedSide, (decimal)price, Book).Should().Be(expected);
    }

    [Fact]
    public void Classify_NoBboYet_AndNoFeedFlag_IsUnknown()
    {
        TradeClassifier.Classify(AtBidOrAsk.Unset, 6425.00m, Bbo.None).Should().Be(AggressorSide.Unknown);
    }

    [Fact]
    public void Classify_FeedFlag_WinsEvenWithoutBbo()
    {
        TradeClassifier.Classify(AtBidOrAsk.AtAsk, 6425.00m, Bbo.None).Should().Be(AggressorSide.Buy);
    }
}
