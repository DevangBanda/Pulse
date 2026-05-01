using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using Xunit;

namespace SignalBot.IntegrationTests;

public class OutcomeTrackerTests
{
    private static readonly DateTime T = new(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);

    private sealed class FakeClock : IClock
    {
        public DateTime UtcNow { get; set; } = T;
    }

    private sealed class RecordingSnapshotRepo : ISnapshotRepository
    {
        public List<MarketSnapshot> Saved { get; } = new();
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct)
        {
            Saved.Add(s);
            return Task.CompletedTask;
        }
    }

    private static TradingSignal Signal() => new()
    {
        Id = Guid.NewGuid(), Symbol = "ES", Direction = SignalDirection.Short,
        SetupType = SetupType.BuyersNotRewarded, LevelPrice = 6000m, LevelType = "CALL_WALL",
        LevelStrength = 9, Features = new ImmutableFeatureSetStub(), FinalScore = 8.0,
        TimestampUtc = T
    };

    // Minimal IFeatureSet stub so we don't depend on Signals project here.
    private sealed class ImmutableFeatureSetStub : IFeatureSet
    {
        public double Get(FeatureKey key) => 0;
        public IEnumerable<FeatureKey> Keys => Array.Empty<FeatureKey>();
    }

    private static TradeEvent Trade(DateTime feedTime) =>
        new("ES", feedTime, feedTime, 1, 6000.25m, 1, AggressorSide.Buy, 6000.00m, 6000.25m);

    [Fact]
    public void RecordAtSignal_writes_at_signal_row_immediately()
    {
        var repo = new RecordingSnapshotRepo();
        var clock = new FakeClock { UtcNow = T };
        var sut = new OutcomeTracker(repo, clock);

        var s = Signal();
        sut.RecordAtSignal(s, "{\"k\":1}", T);

        repo.Saved.Should().HaveCount(1);
        repo.Saved[0].SnapshotType.Should().Be(SnapshotType.AtSignal);
        repo.Saved[0].SignalId.Should().Be(s.Id);
        repo.Saved[0].FeedTimeUtc.Should().Be(T);
        repo.Saved[0].JsonPayload.Should().Be("{\"k\":1}");
    }

    [Fact]
    public void Writes_post30s_and_post5m_at_event_time_horizons()
    {
        var repo = new RecordingSnapshotRepo();
        var clock = new FakeClock { UtcNow = T };
        var sut = new OutcomeTracker(repo, clock);

        var s = Signal();
        sut.RecordAtSignal(s, "{\"at\":1}", T);

        // 10s later: no horizon reached
        clock.UtcNow = T.AddSeconds(10);
        sut.OnEvent(Trade(clock.UtcNow), "{\"t10\":1}");
        repo.Saved.Should().HaveCount(1);

        // 30s later: POST_SIGNAL_30S written
        clock.UtcNow = T.AddSeconds(30);
        sut.OnEvent(Trade(clock.UtcNow), "{\"t30\":1}");
        repo.Saved.Should().HaveCount(2);
        repo.Saved[1].SnapshotType.Should().Be(SnapshotType.PostSignal30S);
        repo.Saved[1].JsonPayload.Should().Be("{\"t30\":1}");
        repo.Saved[1].FeedTimeUtc.Should().Be(T.AddSeconds(30));

        // 5m later: POST_SIGNAL_5M written
        clock.UtcNow = T.AddMinutes(5);
        sut.OnEvent(Trade(clock.UtcNow), "{\"t5m\":1}");
        repo.Saved.Should().HaveCount(3);
        repo.Saved[2].SnapshotType.Should().Be(SnapshotType.PostSignal5M);

        // further events do nothing (schedules consumed)
        clock.UtcNow = T.AddMinutes(10);
        sut.OnEvent(Trade(clock.UtcNow), "{\"t10m\":1}");
        repo.Saved.Should().HaveCount(3);
    }

    [Fact]
    public void Horizon_fires_on_first_event_at_or_after_the_deadline()
    {
        var repo = new RecordingSnapshotRepo();
        var clock = new FakeClock { UtcNow = T };
        var sut = new OutcomeTracker(repo, clock);
        sut.RecordAtSignal(Signal(), "{\"at\":1}", T);

        // jump straight past 30s to 45s: the 30s snapshot still fires once
        clock.UtcNow = T.AddSeconds(45);
        sut.OnEvent(Trade(clock.UtcNow), "{\"t45\":1}");
        repo.Saved.Should().HaveCount(2);
        repo.Saved[1].SnapshotType.Should().Be(SnapshotType.PostSignal30S);
        repo.Saved[1].FeedTimeUtc.Should().Be(T.AddSeconds(45)); // actual event time, not the deadline
    }
}
