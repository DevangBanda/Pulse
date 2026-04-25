using System;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;   // FakeTimeProvider
using SignalBot.Core.Enums;                 // FeedHealthState
using SignalBot.MarketData;                 // FeedHealthTracker, HealthThresholds, Bbo
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class FeedHealthTrackerTests
{
    private static (FeedHealthTracker, FakeTimeProvider) Make()
    {
        var tp = new FakeTimeProvider(new DateTimeOffset(2026, 6, 28, 13, 30, 0, TimeSpan.Zero));
        var thresholds = new HealthThresholds(StalenessMs: 2000, MaxSpreadTicks: 8, TickSize: 0.25m);
        return (new FeedHealthTracker(thresholds, tp), tp);
    }

    private static Bbo Book(decimal bid, decimal ask) => new(bid, ask, true, true);

    [Fact]
    public void HealthyData_AfterConnect_IsConnected()
    {
        var (h, _) = Make();
        h.OnConnected();
        h.OnData("ES", Book(6424.75m, 6425.00m));
        h.State.Should().Be(FeedHealthState.Connected);
    }

    [Fact]
    public void CrossedBook_IsDegraded()
    {
        var (h, _) = Make();
        h.OnConnected();
        var changed = h.OnData("ES", Book(6425.25m, 6425.00m)); // bid > ask
        changed.Should().Be(FeedHealthState.Degraded);
        h.State.Should().Be(FeedHealthState.Degraded);
    }

    [Fact]
    public void SpreadWiderThanMax_IsDegraded()
    {
        var (h, _) = Make();
        h.OnConnected();
        // spread = (6427.50 - 6425.00) / 0.25 = 10 ticks > max 8
        var changed = h.OnData("ES", Book(6425.00m, 6427.50m));
        changed.Should().Be(FeedHealthState.Degraded);
    }

    [Fact]
    public void NoData_ForStalenessWindow_BecomesStale()
    {
        var (h, tp) = Make();
        h.OnConnected();
        h.OnData("ES", Book(6424.75m, 6425.00m));   // resets last-data time
        h.State.Should().Be(FeedHealthState.Connected);

        tp.Advance(TimeSpan.FromMilliseconds(2500)); // exceed 2000ms
        var changed = h.CheckStaleness();
        changed.Should().Be(FeedHealthState.Stale);
        h.State.Should().Be(FeedHealthState.Stale);
    }

    [Fact]
    public void Disconnect_ThenReconnect_TransitionsThroughDisconnected()
    {
        var (h, _) = Make();
        h.OnConnected();
        h.OnData("ES", Book(6424.75m, 6425.00m));

        h.OnDisconnected().Should().Be(FeedHealthState.Disconnected);
        h.State.Should().Be(FeedHealthState.Disconnected);

        h.OnConnected().Should().Be(FeedHealthState.Connected);
        h.OnData("ES", Book(6424.75m, 6425.00m));
        h.State.Should().Be(FeedHealthState.Connected);
    }

    [Fact]
    public void SequenceGap_IsDegraded_UntilHealthyDataResumes()
    {
        var (h, _) = Make();
        h.OnConnected();
        h.OnData("ES", Book(6424.75m, 6425.00m));

        h.OnSequenceGap("ES").Should().Be(FeedHealthState.Degraded);
        h.State.Should().Be(FeedHealthState.Degraded);

        var changed = h.OnData("ES", Book(6424.75m, 6425.00m)); // fresh good data clears it
        changed.Should().Be(FeedHealthState.Connected);
    }
}
