using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.App.Tui;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests.Tui;

public sealed class SignalFeedTests
{
    private static TradingSignal Sig(string sym, SignalDirection dir, string text) => new()
    {
        Id = Guid.NewGuid(),
        Symbol = sym,
        Direction = dir,
        TimestampUtc = new DateTime(2026, 7, 8, 14, 30, 0, DateTimeKind.Utc),
        AlertText = text,
    };

    [Fact]
    public void Add_keeps_newest_last_and_bounds_capacity()
    {
        var feed = new SignalFeed(capacity: 2);
        feed.Add(Sig("ES", SignalDirection.Short, "a"), "a");
        feed.Add(Sig("ES", SignalDirection.Long, "b"), "b");
        feed.Add(Sig("ES", SignalDirection.Short, "c"), "c");

        var rows = feed.Snapshot();

        rows.Should().HaveCount(2);
        rows[0].Text.Should().Be("b");   // oldest surviving
        rows[1].Text.Should().Be("c");   // newest last
        rows[1].Direction.Should().Be(SignalDirection.Short);
    }

    [Fact]
    public async Task Sink_forwards_signal_to_feed()
    {
        var feed = new SignalFeed(capacity: 5);
        var sink = new TuiAlertSink(feed);

        await sink.DispatchAsync("ES SHORT WATCH — 6425.00", Sig("ES", SignalDirection.Short, "x"), CancellationToken.None);

        var rows = feed.Snapshot();
        rows.Should().HaveCount(1);
        rows[0].Text.Should().Be("ES SHORT WATCH — 6425.00");
        rows[0].Symbol.Should().Be("ES");
    }

    [Fact]
    public void Snapshot_is_a_copy_not_a_live_view()
    {
        var feed = new SignalFeed(capacity: 5);
        feed.Add(Sig("ES", SignalDirection.Long, "a"), "a");
        var first = feed.Snapshot();
        feed.Add(Sig("ES", SignalDirection.Long, "b"), "b");

        first.Should().HaveCount(1); // earlier copy unaffected by later Add
    }
}
