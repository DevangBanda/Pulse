// tests/SignalBot.IntegrationTests/Resilience/FeedDisconnectTests.cs
// M0.7 Task 3 — verify that signals are suppressed when the feed is
// Disconnected or Stale, and that no phantom signals fire after reconnect
// without fresh confirming data (07 §8 / 06 §2 fail-safe matrix).

using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.IntegrationTests.Resilience;

public sealed class FeedDisconnectTests
{
    // ── Shared burst builder ──────────────────────────────────────────────────

    /// <summary>
    /// Seed the book with a snapshot then run a strong BuyersNotRewarded burst
    /// that would score ~8.9 when the health gate is open. The snapshot is
    /// required so the HealthGate sees a sane 1-tick spread and the absorption
    /// engine can establish its reference price.
    ///
    /// Book: bid 6424.75 × 200, ask 6425.00 × 800 (ask-heavy → favors Short).
    /// Trades: 40 × size 50 at 6425.00 (buy-aggressor, price does NOT advance).
    /// AggBuyVolume5s grows to 2000 > MinAggressiveVolume(100); MaxFavorable=1≤4.
    /// </summary>
    private static IEnumerable<MarketDataEvent> SeedAndBurst(string sym, decimal level, DateTime t0)
    {
        // Snapshot: seeds book so HealthGate sees spread=1 tick and absorption
        // engine can compute liquidity vs a known baseline.
        yield return Make.Snapshot(
            sym,
            bids: new[] { new DepthLevel(level - 0.25m, 200) },
            asks: new[] { new DepthLevel(level, 800) },
            t: t0);

        // 40 buy-aggressor trades at the resistance level (no price advance).
        for (int i = 0; i < 40; i++)
            yield return Make.Trade(sym, price: level, size: 50, agg: AggressorSide.Buy,
                bestBid: level - 0.25m, bestAsk: level,
                t: t0.AddMilliseconds(100 + 50 * i));
    }

    // ── Suppression tests ─────────────────────────────────────────────────────

    [Fact]
    public void Signals_are_suppressed_while_disconnected()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var events = new List<MarketDataEvent>
        {
            // Mark feed disconnected BEFORE the burst arrives.
            Make.Status("ES", FeedHealthState.Disconnected, "tcp drop", t0),
        };
        events.AddRange(SeedAndBurst("ES", 6425.00m, t0.AddSeconds(1)));

        harness.Feed(events);

        harness.EmittedSignals.Should().BeEmpty(
            "HealthGate must suppress all emissions when FeedHealthState is Disconnected (06 §2 fail-safe)");
    }

    [Fact]
    public void Signals_are_suppressed_while_stale()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var events = new List<MarketDataEvent>
        {
            Make.Status("ES", FeedHealthState.Stale, "heartbeat timeout", t0),
        };
        events.AddRange(SeedAndBurst("ES", 6425.00m, t0.AddSeconds(1)));

        harness.Feed(events);

        harness.EmittedSignals.Should().BeEmpty(
            "HealthGate must suppress all emissions when FeedHealthState is Stale (06 §2 fail-safe)");
    }

    // ── Control: same burst DOES fire when connected ──────────────────────────

    [Fact]
    public void Same_burst_fires_when_connected_proving_the_burst_is_real()
    {
        // Control: identical burst with Connected status must emit, so the
        // suppression tests above mean something — they can't pass vacuously
        // just because the burst is too weak to score.
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var events = new List<MarketDataEvent>
        {
            Make.Status("ES", FeedHealthState.Connected, "ok", t0),
        };
        events.AddRange(SeedAndBurst("ES", 6425.00m, t0.AddSeconds(1)));

        harness.Feed(events);

        harness.EmittedSignals.Should().ContainSingle(
            "a strong absorption burst near the level with Connected feed must emit exactly one signal")
            .Which.Direction.Should().Be(SignalDirection.Short);
    }

    // ── No phantom after reconnect with no new data ───────────────────────────

    [Fact]
    public void No_phantom_on_reconnect_without_fresh_confirming_data()
    {
        // Scenario: feed disconnects during absorption burst (signals suppressed),
        // then reconnects. Reconnect alone (no new trades after reconnect) must not
        // retroactively emit a signal — the status event itself carries no price
        // data and must not trigger the pipeline.
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var events = new List<MarketDataEvent>
        {
            // Phase 1: feed drops.
            Make.Status("ES", FeedHealthState.Disconnected, "tcp drop", t0),
        };
        // Phase 2: absorption burst arrives during disconnect — suppressed.
        events.AddRange(SeedAndBurst("ES", 6425.00m, t0.AddSeconds(1)));

        // Phase 3: feed reconnects.  No new price events follow.
        events.Add(Make.Status("ES", FeedHealthState.Connected, "reconnected", t0.AddSeconds(5)));

        harness.Feed(events);

        // The reconnect status event must not trigger the signal pipeline.
        harness.EmittedSignals.Should().BeEmpty(
            "a reconnect FeedStatusEvent carries no price data and must not emit a phantom signal");
    }
}
