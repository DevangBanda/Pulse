// tests/SignalBot.IntegrationTests/Resilience/StaleLevelTests.cs
// M0.7 Task 5 — verify that levels past their ValidUntilUtc never trigger signals,
// even when absorption near the level's price is strong enough to fire on a live level.
// Covers 07 §8 "Stale levels (expired) → not triggered" and 04 §2 not-expired predicate.
//
// Expiry is enforced in two places:
//   1. LevelCache.ActiveLevels — expired levels are never returned from the cache.
//   2. LevelProximityTrigger.IsActive — secondary guard on the engine hot path.
// Both rely on the EventDrivenClock, which advances from each event's FeedTimeUtc.

using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.IntegrationTests.Resilience;

public sealed class StaleLevelTests
{
    /// <summary>
    /// One book-seed snapshot + 40 buy-aggressor trades at <paramref name="level"/>.
    /// Proven pattern from DuplicateSpamTests: scores ~8.9 with default config
    /// (above MinFinalScore=7.5). Ask-heavy book means BuyersNotRewarded absorption.
    /// </summary>
    private static IEnumerable<MarketDataEvent> Burst(string sym, decimal level, DateTime t0)
    {
        yield return Make.Snapshot(
            sym,
            bids: new[] { new DepthLevel(level - 0.25m, 200) },
            asks: new[] { new DepthLevel(level, 800) },
            t: t0);

        for (int i = 0; i < 40; i++)
            yield return Make.Trade(sym, price: level, size: 50, agg: AggressorSide.Buy,
                bestBid: level - 0.25m, bestAsk: level,
                t: t0.AddMilliseconds(100 + 50 * i));
    }

    /// <summary>
    /// An expired level (ValidUntilUtc one minute before the burst's event-time)
    /// must never produce a signal, even under a strong absorption burst that would
    /// fire on a live level. Proves LevelCache.ActiveLevels and
    /// LevelProximityTrigger.IsActive both gate on expiry (04 §2).
    /// </summary>
    [Fact]
    public void Expired_level_never_triggers_even_under_a_strong_burst()
    {
        var t0 = Make.Base0;
        // ValidUntilUtc one minute BEFORE the burst's event-time → expired at decision time.
        var expired = Make.Level("ES", 6425.00m, validUntil: t0.AddMinutes(-1));
        var harness = FailureTestHarness.Build(new[] { expired });

        harness.Feed(Burst("ES", 6425.00m, t0));

        harness.EmittedSignals.Should().BeEmpty(
            "an expired level is filtered by LevelCache.ActiveLevels and LevelProximityTrigger (04 §2 / 07 §8)");
    }

    /// <summary>
    /// Control: the same burst on a live level (ValidUntilUtc two hours in the future)
    /// must emit exactly one signal. Proves only expiry blocked it in the first test,
    /// not a defect in the burst or scoring.
    /// </summary>
    [Fact]
    public void Same_burst_on_a_live_level_fires_proving_only_expiry_blocked_it()
    {
        var t0 = Make.Base0;
        var live = Make.Level("ES", 6425.00m, validUntil: t0.AddHours(2));
        var harness = FailureTestHarness.Build(new[] { live });

        harness.Feed(Burst("ES", 6425.00m, t0));

        harness.EmittedSignals.Should().ContainSingle(
            "a live level with strong absorption must emit one signal (control — proves burst is real)");
    }

    /// <summary>
    /// Mid-session expiry: a level that starts live and expires between two bursts
    /// must allow the first burst to fire and suppress the second.
    /// The level's ValidUntilUtc falls between t0+0 and t0+130s.
    /// </summary>
    [Fact]
    public void Level_expires_mid_session_first_burst_fires_second_does_not()
    {
        var t0 = Make.Base0;
        // Expires 60 seconds after t0 — first burst is at t0, second at t0+130s.
        var level = Make.Level("ES", 6425.00m, validUntil: t0.AddSeconds(60));
        var harness = FailureTestHarness.Build(new[] { level });

        harness.Feed(Burst("ES", 6425.00m, t0));             // before expiry → should emit
        harness.Feed(Burst("ES", 6425.00m, t0.AddSeconds(130))); // after expiry  → must be suppressed

        harness.EmittedSignals.Should().ContainSingle(
            "only the pre-expiry burst must emit; the post-expiry burst must be suppressed (07 §8)");
    }
}
