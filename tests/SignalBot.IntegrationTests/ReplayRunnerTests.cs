using System;
using System.IO;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Replay;
using Xunit;

namespace SignalBot.IntegrationTests;

public class ReplayRunnerTests
{
    // Minimal fixture: snapshot builds the book (bid 21049.75x120, ask 21050.00x800 wall),
    // then aggressive buy trades absorb at the resistance -> SHORT.
    private const string Fixture = """
    {"kind":"snapshot","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:00Z","recvTimeUtc":"2026-06-22T14:00:00Z","sequence":1,"bids":[{"price":21049.75,"size":120}],"asks":[{"price":21050.00,"size":800}]}
    {"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:00.5Z","recvTimeUtc":"2026-06-22T14:00:00.5Z","sequence":2,"price":21050.00,"size":120,"aggressor":"Buy","bestBid":21049.75,"bestAsk":21050.00}
    {"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:01Z","recvTimeUtc":"2026-06-22T14:00:01Z","sequence":3,"price":21050.00,"size":120,"aggressor":"Buy","bestBid":21049.75,"bestAsk":21050.00}
    {"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:30Z","recvTimeUtc":"2026-06-22T14:00:30Z","sequence":4,"price":21048.00,"size":5,"aggressor":"Sell","bestBid":21047.75,"bestAsk":21048.00}
    """;

    private const string Levels = """
    {"date":"2026-06-22","levels":[{"source_symbol":"NDX","trade_symbol":"NQ","level":21050.00,"type":"CALL_WALL","bias":"RESISTANCE","strength":9,"notes":"test"}]}
    """;

    [Fact]
    public void Replay_FiresShort_AndGradesOutcome()
    {
        var fx = Path.GetTempFileName();
        var lv = Path.GetTempFileName();
        File.WriteAllText(fx, Fixture);
        File.WriteAllText(lv, Levels);

        var result = new ReplayRunner().Run(
            fx, lv, symbol: "NQ", tickSize: 0.25m, maxDistanceTicks: 20,
            horizon: TimeSpan.FromMinutes(5));

        result.Signals.Should().ContainSingle();
        var row = result.Signals[0];
        row.Signal.Symbol.Should().Be("NQ");
        row.Signal.Direction.Should().Be(SignalDirection.Short);
        row.Signal.FinalScore.Should().BeGreaterThanOrEqualTo(7.5);
        // entry ~21050, a later sell print at 21048 = 8 ticks favorable for a short.
        row.Outcome.MfeTicks.Should().BeGreaterThanOrEqualTo(1);
    }
}
