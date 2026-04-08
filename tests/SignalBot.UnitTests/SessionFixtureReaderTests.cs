using System.Linq;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using Xunit;

namespace SignalBot.UnitTests;

public class SessionFixtureReaderTests
{
    [Fact]
    public void ReadLines_ParsesQuoteAndTrade_InOrder()
    {
        var lines = new[]
        {
            """{ "kind": "quote", "symbol": "ES", "feedTimeUtc": "2026-06-28T15:00:00.000Z", "recvTimeUtc": "2026-06-28T15:00:00.001Z", "sequence": 1, "bestBid": 6424.75, "bestBidSize": 50, "bestAsk": 6425.00, "bestAskSize": 60 }""",
            "",
            """{ "kind": "trade", "symbol": "ES", "feedTimeUtc": "2026-06-28T15:00:01.000Z", "recvTimeUtc": "2026-06-28T15:00:01.001Z", "sequence": 2, "price": 6425.00, "size": 400, "aggressor": "Buy", "bestBid": 6424.75, "bestAsk": 6425.00 }""",
        };

        var events = SessionFixtureReader.ReadLines(lines);

        events.Should().HaveCount(2);
        events[0].Should().BeOfType<QuoteEvent>().Which.BestAsk.Should().Be(6425.00m);
        var trade = events[1].Should().BeOfType<TradeEvent>().Subject;
        trade.Size.Should().Be(400);
        trade.Aggressor.Should().Be(AggressorSide.Buy);
        trade.Sequence.Should().Be(2);
    }

    [Fact]
    public void ReadLines_UnknownKind_Throws()
    {
        var lines = new[] { """{ "kind": "wat", "symbol": "ES", "feedTimeUtc": "2026-06-28T15:00:00Z", "recvTimeUtc": "2026-06-28T15:00:00Z", "sequence": 1 }""" };

        var act = () => SessionFixtureReader.ReadLines(lines).ToList();

        act.Should().Throw<System.FormatException>().WithMessage("*wat*");
    }
}
