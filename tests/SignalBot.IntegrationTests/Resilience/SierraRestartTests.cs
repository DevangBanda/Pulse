// tests/SignalBot.IntegrationTests/Resilience/SierraRestartTests.cs
// M0.7 Task 8: Sierra Chart restart (feed gap) must not produce phantom signals.
// Covers: 09 §4.6, 07 §8 "Market data disconnect → reconnect, books rebuilt,
// no phantom signals across the gap", 01 §3.4 reconnect policy.
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.IntegrationTests.Resilience;

public sealed class SierraRestartTests
{
    // TestConfig defaults: MinAggressiveVolume["ES"] = 100, window = 5 s.
    // "Sub-threshold" = AggBuyVolume5s < 100 → no signal alone.
    //   9 trades × size 10 = 90 vol (< 100 threshold)
    // "Threshold-crossing" = AggBuyVolume5s ≥ 100 AND MaxFavorableMoveTicks ≤ 4
    //   18 trades × size 10 = 180 vol (> 100) — fires if stitched, should NOT across gap
    //   40 trades × size 50 = 2000 vol — full burst for recovery test

    // ── Sub-threshold partial burst (below MinAggressiveVolume alone) ─────────

    /// <summary>
    /// 9 trades × size 10 = 90 buy-aggressor volume — below MinAggressiveVolume(100)
    /// so this burst alone never triggers. Price does not advance (MaxFavorable = 0 ≤ 4).
    /// A snapshot must precede the trades so the book is seeded and the reference is
    /// established.
    /// </summary>
    private static IEnumerable<MarketDataEvent> SubThresholdBurst(string sym, decimal level, DateTime t0)
    {
        yield return Make.Snapshot(
            sym,
            bids: new[] { new DepthLevel(level - 0.25m, 200) },
            asks: new[] { new DepthLevel(level, 800) },
            t: t0);

        for (int i = 0; i < 9; i++)
            yield return Make.Trade(sym, price: level, size: 10, agg: AggressorSide.Buy,
                bestBid: level - 0.25m, bestAsk: level,
                t: t0.AddMilliseconds(50 + 50 * i));   // t0+50ms … t0+450ms
    }

    /// <summary>
    /// Full burst (40 × 50 = 2000 vol) — always fires with Connected feed.
    /// Uses the same book shape as FeedDisconnectTests.SeedAndBurst.
    /// </summary>
    private static IEnumerable<MarketDataEvent> FullBurst(string sym, decimal level, DateTime t0)
    {
        yield return Make.Snapshot(
            sym,
            bids: new[] { new DepthLevel(level - 0.25m, 200) },
            asks: new[] { new DepthLevel(level, 800) },
            t: t0);

        for (int i = 0; i < 40; i++)
            yield return Make.Trade(sym, price: level, size: 50, agg: AggressorSide.Buy,
                bestBid: level - 0.25m, bestAsk: level,
                t: t0.AddMilliseconds(50 + 50 * i));
    }

    // ── Proof that sub-threshold burst does NOT fire ──────────────────────────

    [Fact]
    public void Sub_threshold_burst_alone_does_not_fire()
    {
        // Sanity check: SubThresholdBurst (90 vol) is genuinely below the gate.
        // If this test fails the subsequent gap tests pass vacuously.
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var events = new List<MarketDataEvent>
        {
            Make.Status("ES", FeedHealthState.Connected, "ok", t0),
        };
        events.AddRange(SubThresholdBurst("ES", 6425.00m, t0));

        harness.Feed(events);

        harness.EmittedSignals.Should().BeEmpty(
            "9 trades × size 10 = 90 buy vol < MinAggressiveVolume(100) — must not fire alone");
    }

    // ── Proof that full burst fires (control for recovery test) ───────────────

    [Fact]
    public void Full_burst_with_connected_feed_fires_exactly_one_signal()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var events = new List<MarketDataEvent>
        {
            Make.Status("ES", FeedHealthState.Connected, "ok", t0),
        };
        events.AddRange(FullBurst("ES", 6425.00m, t0));

        harness.Feed(events);

        harness.EmittedSignals.Should().ContainSingle(
            "40 × 50 = 2000 vol >> MinAggressiveVolume(100); full burst must emit exactly one signal — " +
            "if this fails the recovery test passes vacuously");
    }

    // ── Core gap scenario: stale pre-gap window must not stitch with post-gap ─

    [Fact]
    public void Pre_gap_sub_threshold_trades_do_not_stitch_with_post_gap_sub_threshold_trades()
    {
        // Scenario: gap is 2 s — well within the 5 s rolling window.
        // Pre-gap: 9 trades × 10 = 90 vol (< 100 threshold, no signal)
        // Disconnect: t0 + 1 s
        // Reconnect:  t0 + 3 s  (2 s gap — trades still in 5 s window)
        // Fresh snapshot rebuilds the book.
        // Post-reconnect: 9 more trades × 10 = 90 vol (< 100, no signal alone)
        //
        // WITHOUT the SnapshotEvent window-clear fix, the engine sees:
        //   _w5.AggBuyVolume = 90 (pre-gap, not yet expired) + 90 (post-gap) = 180 ≥ 100 → PHANTOM SIGNAL
        // WITH the fix, SnapshotEvent clears _w5/_w30, so post-gap starts at 0:
        //   _w5.AggBuyVolume after snapshot = 0; after 9 post-gap trades = 90 < 100 → no signal
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var script = new List<MarketDataEvent>();

        // Phase 1: connected; 9 sub-threshold trades enter the 5 s window.
        script.Add(Make.Status("ES", FeedHealthState.Connected, "ok", t0));
        script.AddRange(SubThresholdBurst("ES", 6425.00m, t0));

        // Phase 2: Sierra Chart restarts — disconnect at t0+1s.
        // Trades are 0.55 s old; still well inside the 5 s window.
        script.Add(Make.Status("ES", FeedHealthState.Disconnected, "sierra chart restart",
            t: t0.AddSeconds(1)));

        // Phase 3: reconnect at t0+3s (2 s gap). Fresh snapshot rebuilds the book.
        // Pre-gap trades would be 2.5–3 s old — still in the 5 s window without fix.
        script.Add(Make.Status("ES", FeedHealthState.Connected, "reconnected",
            t: t0.AddSeconds(3)));
        script.Add(Make.Snapshot("ES",
            bids: new[] { new DepthLevel(6424.75m, 300), new DepthLevel(6424.50m, 250) },
            asks: new[] { new DepthLevel(6425.00m, 700), new DepthLevel(6425.25m, 400) },
            t: t0.AddSeconds(3)));

        // Phase 4: 9 more sub-threshold trades after reconnect.
        script.AddRange(SubThresholdBurst("ES", 6425.00m, t0.AddSeconds(3)));

        harness.Feed(script);

        // If window was cleared on snapshot: 90 vol post-gap < 100 → no signal.
        // If window was NOT cleared: 90 + 90 = 180 vol ≥ 100 → phantom signal.
        harness.EmittedSignals.Should().BeEmpty(
            "pre-gap sub-threshold volume (90 vol) must not stitch with post-reconnect sub-threshold " +
            "volume (90 vol) across the gap — SnapshotEvent must clear the rolling windows so the " +
            "engine starts fresh after book rebuild (01 §3.4, 09 §4.6)");
    }

    [Fact]
    public void Snapshot_on_reconnect_does_not_phantom_trigger_from_prior_book_state()
    {
        // Scenario: a disconnect occurs mid-session (no pre-gap trades in this test);
        // on reconnect a snapshot rebuilds the book. The snapshot alone must not emit.
        // This matches the 07 §8 scenario headline exactly.
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var script = new List<MarketDataEvent>
        {
            Make.Status("ES", FeedHealthState.Disconnected, "sierra chart restart", t0),
            // Gap: 20 seconds of silence.
            Make.Status("ES", FeedHealthState.Connected, "reconnected", t: t0.AddSeconds(20)),
            // Fresh book rebuild — no new trades follow.
            Make.Snapshot("ES",
                bids: new[] { new DepthLevel(6424.75m, 300), new DepthLevel(6424.50m, 250) },
                asks: new[] { new DepthLevel(6425.00m, 700), new DepthLevel(6425.25m, 400) },
                t: t0.AddSeconds(20)),
        };

        harness.Feed(script);

        harness.EmittedSignals.Should().BeEmpty(
            "a SnapshotEvent after reconnect carries no trade data; it must not trigger the " +
            "signal pipeline and must not emit a phantom signal (07 §8)");
    }

    // ── Recovery: full burst after reconnect fires normally ───────────────────

    [Fact]
    public void After_reconnect_a_complete_fresh_burst_fires_normally()
    {
        // Proves the SnapshotEvent clear is not over-aggressive — a full burst
        // that starts AFTER the reconnect snapshot still scores and emits.
        // Reconnect is not a permanent wedge (01 §3.4).
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var script = new List<MarketDataEvent>
        {
            Make.Status("ES", FeedHealthState.Disconnected, "restart", t0),
            Make.Status("ES", FeedHealthState.Connected, "reconnected", t: t0.AddSeconds(20)),
            Make.Snapshot("ES",
                bids: new[] { new DepthLevel(6424.75m, 300) },
                asks: new[] { new DepthLevel(6425.00m, 700) },
                t: t0.AddSeconds(20)),
        };
        // Full burst begins AFTER the reconnect snapshot.
        script.AddRange(FullBurst("ES", 6425.00m, t0.AddSeconds(21)));

        harness.Feed(script);

        harness.EmittedSignals.Should().ContainSingle(
            "a complete fresh burst after book rebuild must emit exactly one signal — " +
            "the window clear on SnapshotEvent must re-arm cleanly, not wedge the engine (01 §3.4)");
    }
}
