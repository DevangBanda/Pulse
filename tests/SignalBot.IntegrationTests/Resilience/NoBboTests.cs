// tests/SignalBot.IntegrationTests/Resilience/NoBboTests.cs
// M0.7 Task 7 — verify that missing BBO yields AggressorSide.Unknown and no NRE
// (07 §8 "No bid/ask available → no NRE; classified Unknown; book flagged",
//  01 §4 classification fallbacks).

using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using SignalBot.MarketData.Dtc;
using Xunit;

namespace SignalBot.IntegrationTests.Resilience;

public sealed class NoBboTests
{
    // ── TradeClassifier unit tests (01 §4) ────────────────────────────────────

    /// <summary>
    /// When no quote has been seen the BboCache returns Bbo.None (HasBid=false,
    /// HasAsk=false). TradeClassifier must return Unknown without throwing.
    /// </summary>
    [Fact]
    public void Trade_with_no_known_bbo_classifies_as_unknown_without_throwing()
    {
        var cache = new BboCache();  // empty — no quote seen yet; Get("ES") returns Bbo.None

        AggressorSide side = AggressorSide.Buy;
        var act = () =>
        {
            var bbo = cache.Get("ES");
            side = TradeClassifier.Classify(feedSide: AtBidOrAsk.Unset, price: 6425.00m, bbo: bbo);
        };

        act.Should().NotThrow();
        side.Should().Be(AggressorSide.Unknown,
            "no BBO yet and no feed-side flag → Unknown, never guessed (01 §4)");
    }

    /// <summary>
    /// A trade that prints strictly between the best bid and best ask cannot be
    /// assigned to either side. TradeClassifier must return Unknown (01 §4).
    /// </summary>
    [Fact]
    public void Trade_strictly_between_bid_and_ask_is_unknown()
    {
        var cache = new BboCache();
        cache.UpdateBidAsk("ES", bid: 6424.75m, bidSize: 100, ask: 6425.25m, askSize: 100);

        var bbo  = cache.Get("ES");
        var side = TradeClassifier.Classify(feedSide: AtBidOrAsk.Unset, price: 6425.00m, bbo: bbo);

        side.Should().Be(AggressorSide.Unknown,
            "strictly between BBO → Unknown, counted separately (01 §4)");
    }

    /// <summary>
    /// Control: feed-side flag AtBid wins even if the trade price is at the ask.
    /// Proves the priority order in TradeClassifier: feed flag > BBO comparison.
    /// </summary>
    [Fact]
    public void Feed_side_flag_wins_over_bbo_comparison()
    {
        var cache = new BboCache();
        cache.UpdateBidAsk("ES", bid: 6424.75m, bidSize: 100, ask: 6425.25m, askSize: 100);

        var bbo  = cache.Get("ES");
        // Price is at ask — BBO comparison would say Buy — but feed says AtBid (Sell).
        var side = TradeClassifier.Classify(feedSide: AtBidOrAsk.AtBid, price: 6425.25m, bbo: bbo);

        side.Should().Be(AggressorSide.Sell,
            "feed-side flag AtBid must override BBO comparison (01 §4 rule 1)");
    }

    // ── Engine integration test ───────────────────────────────────────────────

    /// <summary>
    /// 40 trades arrive with AggressorSide.Unknown and zero BBO before any snapshot
    /// or quote. The engine must not throw (no NRE from empty-book path), must not
    /// emit a signal (no absorption without a book reference), and must remain
    /// operational for subsequent events.
    ///
    /// Zero BBO is modelled by passing bestBid=0 and bestAsk=0 to Make.Trade —
    /// those are carried in the TradeEvent record and the OrderBook remains empty
    /// (no SnapshotEvent was fed). The AbsorptionEngine guards on _referenced which
    /// requires a non-empty book; without it the engine short-circuits and returns
    /// no AbsorptionEvent.
    /// </summary>
    [Fact]
    public void Engine_does_not_emit_or_crash_when_trades_arrive_before_any_quote()
    {
        var level   = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0      = Make.Base0;

        // 40 Unknown-aggressor trades with zero BBO, before any quote/snapshot.
        var events = new List<MarketDataEvent>();
        for (int i = 0; i < 40; i++)
            events.Add(Make.Trade("ES", price: 6425.00m, size: 50,
                agg:     AggressorSide.Unknown,
                bestBid: 0m,
                bestAsk: 0m,
                t: t0.AddMilliseconds(50 * i)));

        var act = () => harness.Feed(events);

        act.Should().NotThrow("no BBO → book stays empty → AbsorptionEngine short-circuits, no NRE");
        harness.EmittedSignals.Should().BeEmpty(
            "Unknown aggressors with no book reference cannot satisfy absorption criteria");
    }

    /// <summary>
    /// Recovery control: after the no-BBO phase a SnapshotEvent seeds the book,
    /// and a full buy burst then triggers a genuine signal. Confirms the engine is
    /// not stuck after receiving Unknown-aggressor trades.
    /// </summary>
    [Fact]
    public void Engine_recovers_and_emits_signal_after_bbo_arrives()
    {
        var level   = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0      = Make.Base0;

        // Phase 1: Unknown trades before any BBO — must be silent.
        for (int i = 0; i < 5; i++)
            harness.Feed(new[] { Make.Trade("ES", price: 6425.00m, size: 1,
                agg: AggressorSide.Unknown, bestBid: 0m, bestAsk: 0m,
                t: t0.AddMilliseconds(50 * i)) });

        harness.EmittedSignals.Should().BeEmpty("no BBO yet → no absorption reference");

        // Phase 2: snapshot seeds the book, then a strong buy burst fires a signal.
        var t1 = t0.AddSeconds(1);
        harness.Feed(new[]
        {
            Make.Snapshot("ES",
                bids: new[] { new DepthLevel(6424.75m, 200) },
                asks: new[] { new DepthLevel(6425.00m, 800) },
                t: t1),
        });

        for (int i = 0; i < 40; i++)
            harness.Feed(new[] { Make.Trade("ES", price: 6425.00m, size: 50,
                agg: AggressorSide.Buy, bestBid: 6424.75m, bestAsk: 6425.00m,
                t: t1.AddMilliseconds(100 + 50 * i)) });

        harness.EmittedSignals.Should().ContainSingle(
            "after BBO arrives the engine must recover and emit on a genuine absorption burst");
    }
}
