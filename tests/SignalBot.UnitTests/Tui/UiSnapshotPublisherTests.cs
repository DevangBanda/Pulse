using System.Threading.Channels;
using FluentAssertions;
using SignalBot.App.Tui;
using SignalBot.Core.Enums;
using SignalBot.UnitTests.TestSupport;
using Xunit;

namespace SignalBot.UnitTests.Tui;

public sealed class UiSnapshotPublisherTests
{
    private static (UiSnapshotPublisher pub, Channel<UiSnapshot> ch) NewPublisher(int throttleMs)
    {
        var agg = new UiStateAggregator("ES", 0.25m, depthLevels: 10, tradeCapacity: 10);
        var ch = Channel.CreateBounded<UiSnapshot>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        return (new UiSnapshotPublisher(agg, ch.Writer, throttleMs), ch);
    }

    [Fact]
    public void Observe_writes_a_snapshot_with_current_state()
    {
        var (pub, ch) = NewPublisher(throttleMs: 0);
        pub.Observe(Ev.Snap(new[] { (6400.00m, 10) }, new[] { (6400.25m, 5) }));

        ch.Reader.TryRead(out var snap).Should().BeTrue();
        snap!.BestBidPrice.Should().Be(6400.00m);
        snap.BestAskPrice.Should().Be(6400.25m);
    }

    [Fact]
    public void Throttle_suppresses_extra_snapshots_within_window()
    {
        var (pub, ch) = NewPublisher(throttleMs: 60_000); // 60 s window: only the first writes
        pub.Observe(Ev.Snap(new[] { (6400.00m, 10) }, new[] { (6400.25m, 5) }));
        pub.Observe(Ev.Trade(6400.25m, 1, AggressorSide.Buy, atSec: 1, seq: 2));
        pub.Observe(Ev.Trade(6400.25m, 2, AggressorSide.Buy, atSec: 2, seq: 3));

        int count = 0;
        while (ch.Reader.TryRead(out _)) count++;
        count.Should().Be(1); // DropOldest cap 1 + throttle → exactly one queued
    }

    [Fact]
    public void Flush_writes_a_final_snapshot()
    {
        var (pub, ch) = NewPublisher(throttleMs: 60_000);
        pub.Observe(Ev.Snap(new[] { (6400.00m, 10) }, new[] { (6400.25m, 5) }));
        while (ch.Reader.TryRead(out _)) { }

        pub.Observe(Ev.Trade(6401.00m, 9, AggressorSide.Buy, atSec: 1, seq: 2)); // throttled away
        pub.Flush();

        ch.Reader.TryRead(out var snap).Should().BeTrue();
        snap!.RecentTrades.Should().ContainSingle(t => t.Price == 6401.00m);
    }
}
