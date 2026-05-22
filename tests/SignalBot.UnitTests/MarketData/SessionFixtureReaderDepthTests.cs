using System.Linq;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class SessionFixtureReaderDepthTests
{
    [Fact]
    public void ParsesSnapshotKind()
    {
        var line = """
        {"kind":"snapshot","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:00Z","recvTimeUtc":"2026-06-22T13:30:00Z","sequence":1,"bids":[{"price":21050.00,"size":12}],"asks":[{"price":21050.25,"size":9}]}
        """;
        var ev = SessionFixtureReader.ReadLines(new[] { line }).Single();
        var s = ev.Should().BeOfType<SnapshotEvent>().Subject;
        s.Symbol.Should().Be("NQ");
        s.Bids.Single().Price.Should().Be(21050.00m);
        s.Bids.Single().Size.Should().Be(12);
        s.Asks.Single().Price.Should().Be(21050.25m);
    }

    [Fact]
    public void ParsesLevel2Kind()
    {
        var line = """
        {"kind":"level2","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:01Z","recvTimeUtc":"2026-06-22T13:30:01Z","sequence":2,"side":"Bid","action":"Update","price":21050.00,"size":15}
        """;
        var ev = SessionFixtureReader.ReadLines(new[] { line }).Single();
        var l2 = ev.Should().BeOfType<Level2Event>().Subject;
        l2.Side.Should().Be(DepthSide.Bid);
        l2.Action.Should().Be(DepthAction.Update);
        l2.Price.Should().Be(21050.00m);
        l2.Size.Should().Be(15);
    }

    [Fact]
    public void StreamFile_ReturnsEventsInOrder()
    {
        var path = System.IO.Path.GetTempFileName();
        System.IO.File.WriteAllLines(path, new[]
        {
            """{"kind":"snapshot","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:00Z","recvTimeUtc":"2026-06-22T13:30:00Z","sequence":1,"bids":[],"asks":[]}""",
            """{"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:01Z","recvTimeUtc":"2026-06-22T13:30:01Z","sequence":2,"price":21050.25,"size":4,"aggressor":"Buy","bestBid":21050.00,"bestAsk":21050.25}""",
        });
        var evs = SessionFixtureReader.StreamFile(path).ToList();
        evs.Select(e => e.Sequence).Should().Equal(1, 2);
        evs[1].Should().BeOfType<TradeEvent>();
    }

    [Fact]
    public void StreamFile_IsLazy_DoesNotParseBeyondConsumed()
    {
        // Arrange: first line is a valid snapshot; second line is malformed JSON.
        // An eager reader would parse both lines immediately and throw on the second.
        // A lazy reader (yield-based) only parses lines as they are consumed, so
        // calling .First() should return the first event without ever touching line 2.
        var path = System.IO.Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllLines(path, new[]
            {
                """{"kind":"snapshot","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:00Z","recvTimeUtc":"2026-06-22T13:30:00Z","sequence":1,"bids":[],"asks":[]}""",
                "not-json",
            });

            // Act & Assert: must not throw — laziness means line 2 is never parsed.
            var act = () => SessionFixtureReader.StreamFile(path).First();
            act.Should().NotThrow();

            var first = SessionFixtureReader.StreamFile(path).First();
            first.Should().BeOfType<SnapshotEvent>();
            first.Sequence.Should().Be(1);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }
}
