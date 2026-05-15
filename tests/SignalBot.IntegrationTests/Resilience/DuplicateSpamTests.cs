// tests/SignalBot.IntegrationTests/Resilience/DuplicateSpamTests.cs
// M0.7 Task 4 — verify that the cooldown window and daily signal cap are both
// enforced by the real SignalEngine via CooldownFilter + DailyCapFilter
// (07 §8 "Duplicate-signal spam → cooldown/cap holds", 04 §5).

using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.IntegrationTests.Resilience;

public sealed class DuplicateSpamTests
{
    // ── Shared burst builder ──────────────────────────────────────────────────

    /// <summary>
    /// Seed the book with a Snapshot (required so HealthGate sees a sane spread),
    /// then send 40 buy-aggressor trades at <paramref name="level"/> — identical
    /// to the proven pattern in FeedDisconnectTests.
    ///
    /// Book: bid (level-0.25) × 200, ask level × 800 (ask-heavy → Short bias).
    /// Trades: 40 × size 50 at level; AggBuyVolume5s = 2000 > MinAggressiveVolume(100).
    /// MaxFavorable ≤ 4 ticks → BuyersNotRewarded absorption.
    /// Scores ~8.9 with default config (above MinFinalScore=7.5).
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

    // ── Cooldown tests ────────────────────────────────────────────────────────

    /// <summary>
    /// Two identical bursts within the 120-second cooldown window must emit
    /// exactly one signal. The second burst's absorption is scored above the gate
    /// but CooldownFilter.Allow() returns false → no second emission.
    /// </summary>
    [Fact]
    public void Two_identical_setups_inside_cooldown_emit_only_one()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        harness.Feed(Burst("ES", 6425.00m, t0));                        // t=Base0     → should emit
        harness.Feed(Burst("ES", 6425.00m, t0.AddSeconds(30)));         // t=Base0+30s (< 120s cooldown) → suppressed

        harness.EmittedSignals.Should().ContainSingle(
            "CooldownSeconds=120 must suppress the duplicate burst at +30s (04 §5)");
    }

    /// <summary>
    /// A burst that arrives AFTER the cooldown window has expired must produce a
    /// second signal. Proves the cooldown gate is time-based, not a permanent lock.
    /// </summary>
    [Fact]
    public void Burst_after_cooldown_expires_emits_second_signal()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        harness.Feed(Burst("ES", 6425.00m, t0));                        // t=Base0     → signal 1
        harness.Feed(Burst("ES", 6425.00m, t0.AddSeconds(130)));        // t=Base0+130s (> 120s cooldown) → signal 2

        harness.EmittedSignals.Should().HaveCount(2,
            "a burst at +130s is outside the 120s cooldown window and must be allowed (04 §5)");
    }

    // ── Daily cap tests ───────────────────────────────────────────────────────

    /// <summary>
    /// 12 well-separated bursts (every 5 min, well above the 120-second cooldown)
    /// in the same exchange session must not exceed the cap of 10 signals per
    /// symbol per day. The 11th and 12th are blocked by DailyCapFilter.
    /// </summary>
    [Fact]
    public void Daily_cap_suppresses_after_the_configured_maximum()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;   // 2026-06-26 14:30:00 UTC = 10:30 ET — well inside the session

        // 12 bursts spaced 5 minutes apart (300s > 120s cooldown → each is eligible).
        for (int i = 0; i < 12; i++)
            harness.Feed(Burst("ES", 6425.00m, t0.AddMinutes(5 * i)));

        harness.EmittedSignals.Count.Should().BeLessThanOrEqualTo(10,
            "MaxSignalsPerSymbolPerDay=10 is a hard cap (04 §5); bursts 11 and 12 must be blocked");
        harness.EmittedSignals.Count.Should().BeGreaterThan(0,
            "at least the first burst must have emitted to confirm the burst is real");
    }

    /// <summary>
    /// Control: one isolated burst must emit exactly one signal, proving the
    /// burst logic is valid and not vacuously suppressed by something else.
    /// </summary>
    [Fact]
    public void Single_burst_emits_one_signal_proving_burst_is_live()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });

        harness.Feed(Burst("ES", 6425.00m, Make.Base0));

        harness.EmittedSignals.Should().ContainSingle(
            "a single strong absorption burst at a configured resistance level must emit exactly one Short signal")
            .Which.Direction.Should().Be(SignalDirection.Short);
    }
}
