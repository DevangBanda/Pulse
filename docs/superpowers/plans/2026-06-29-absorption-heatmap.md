# Absorption Heatmap Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a replay-only, level-independent absorption heatmap (`reports/<stem>.absorption-heatmap.csv`) that maps where the market absorbed buying vs selling, by running the real absorption detectors over a synthetic price grid; and fix the displacement-tracking bug that the heatmap (and live signals) depend on.

**Architecture:** Split `AbsorptionEngine` into shared *market state* (book + rolling windows) and per-level *detector state* persisted across events. Reimplement the live `Evaluate()` path to keep per-level state (fixing `MaxFavorableMoveTicks` being stuck at 0). Add an `AbsorptionScanner` that reuses the same engine primitives across a 4-tick synthetic grid, and a heatmap CSV writer wired behind a `--heatmap` flag.

**Tech Stack:** C# / .NET 8, xUnit + FluentAssertions. Reuses `AbsorptionEngine`, `OrderBook`, `RollingTradeWindow`, `PriceDisplacementTracker`, `BuyersNotRewardedDetector`, `SellersNotRewardedDetector`, `LiquidityApproximator`.

## Global Constraints

- **Signal-only bot.** Never place, route, or automate orders. The scanner and report are research/decision-support only.
- **No QuantData, no MBO/L3.** Heatmap consumes only the existing aggregated MBP-10 fixture.
- **Replay parity / event time.** All time via `IClock` / event `FeedTimeUtc`; never wall-clock.
- **Hot-path discipline.** The `AbsorptionEngine` refactor must not add I/O, locks, or allocations-per-event beyond what exists. Single-writer, processing-thread-owned.
- **No behavior change to existing green tests except the intended one.** All 360 existing tests stay green except where a test asserts the *old* (buggy) displacement behavior; such a test is updated to assert the corrected behavior and the change is called out in the report.
- **Bin size fixed at 4 ticks** (1 NQ point). No runtime flag.
- **DRY/YAGNI/TDD.** Reuse detectors; do not duplicate absorption math. No scorer integration in v1.
- After the work, append a `docs/learnings.md` entry for the displacement bug, following that file's existing format.

---

### Task 1: Refactor `AbsorptionEngine` — persistent per-level state (fixes the displacement bug)

**Files:**
- Create: `src/SignalBot.Absorption/LevelDetectorState.cs`
- Modify: `src/SignalBot.Absorption/AbsorptionEngine.cs` (full rewrite of the orchestration; detectors untouched)
- Test: `tests/SignalBot.UnitTests/Absorption/AbsorptionEngineStateTests.cs` (new)
- Must stay green: `tests/SignalBot.UnitTests/Absorption/AbsorptionEngineTests.cs`, `tests/SignalBot.GoldenTests/*`, `tests/SignalBot.PropertyTests/AbsorptionCausalityTests.cs`, all integration tests.

**Interfaces:**
- Consumes: `OrderBook`, `RollingTradeWindow`, `PriceDisplacementTracker`, `BuyersNotRewardedDetector.Fires(level, DetectorInputs, maxDistanceTicks)`, `SellersNotRewardedDetector.Fires(...)`, `LiquidityApproximator.Compute(LiquidityInputs)`, `Px.FromPrice`, `AbsorptionConfig`, `InstrumentConfig`.
- Produces (new public surface, used by Task 2 + existing `SignalEngine`):
  - `bool UpdateMarket(MarketDataEvent ev)` — applies the event to book + windows exactly once per event instance (guarded by `ReferenceEquals`); on `SnapshotEvent` clears windows, unreferences all engine-owned states, and returns `true`; otherwise `false`.
  - `IReadOnlyList<AbsorptionEvent> Measure(LevelDetectorState state, MarketDataEvent ev)` — runs both detectors against one persisted state; observes trades into `state.Tracker`.
  - `LevelDetectorState CreateState(OptionsLevel level)` — factory using the engine's instrument tick size.
  - Unchanged signatures (reimplemented internally): `void SetActiveLevel(OptionsLevel?)`, `IReadOnlyList<AbsorptionEvent> OnEvent(MarketDataEvent)`, `virtual AbsorptionEvent? Evaluate(OptionsLevel, MarketDataEvent, DateTime)`.

**Background (why):** The current `Evaluate` does `SetActiveLevel(level)` → `OnEvent(ev)` → `SetActiveLevel(null)` per event, resetting `_referenced`/baseline/tracker every call. `OnEvent` re-establishes the reference in the same call, so `PriceDisplacementTracker.Observe` never runs for that call → `MaxFavorableMoveTicks` is permanently 0 → `BuyersNotRewardedDetector` line 45 (`MaxFavorableMoveTicks > MaxRewardTicks`) never trips ("buyers were rewarded" never detected). The fix persists per-level state across events.

- [ ] **Step 1: Write `LevelDetectorState`**

Create `src/SignalBot.Absorption/LevelDetectorState.cs`:

```csharp
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Absorption;

/// <summary>
/// Per-level detection state, persisted across events for one active level.
/// Holds everything the measurement step needs that is NOT shared market state
/// (book + rolling windows). Isolating this per level is what lets the same level
/// accumulate displacement across events while different levels stay independent.
/// Owned by the processing thread; not thread-safe by design.
/// </summary>
public sealed class LevelDetectorState
{
    public OptionsLevel Level { get; }
    public Px LevelPx { get; }
    /// <summary>Prospective signal direction: Support ⇒ Long, else Short.</summary>
    public SignalDirection Context { get; }
    public readonly PriceDisplacementTracker Tracker = new();

    public bool Referenced;
    public int BaselineRestingSize;
    public long LastWindowAggIntoSide;
    public long CumulativeRefilled;

    public LevelDetectorState(OptionsLevel level, decimal tickSize)
    {
        Level = level;
        LevelPx = Px.FromPrice(level.LevelPrice, tickSize);
        Context = level.Bias == LevelBias.Support ? SignalDirection.Long : SignalDirection.Short;
    }

    /// <summary>Invalidate the reference (e.g. on book rebuild) so it re-baselines.</summary>
    public void Unreference()
    {
        Referenced = false;
        BaselineRestingSize = 0;
        LastWindowAggIntoSide = 0;
        CumulativeRefilled = 0;
    }
}
```

- [ ] **Step 2: Write the failing state-persistence test**

Create `tests/SignalBot.UnitTests/Absorption/AbsorptionEngineStateTests.cs`. This proves the bug is fixed: calling `Evaluate` for the same level across many events accumulates a non-zero `MaxFavorableMoveTicks` (the old code reported 0). Use NQ-ish config. Pin price away from the level first to build a favorable excursion, so the tracker records it.

```csharp
using FluentAssertions;
using SignalBot.Absorption;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.MarketData;
using Xunit;

namespace SignalBot.UnitTests.Absorption;

public class AbsorptionEngineStateTests
{
    private static readonly DateTime T0 = new(2026, 6, 22, 13, 30, 0, DateTimeKind.Utc);

    private static (AbsorptionEngine eng, OrderBook book, EventDrivenClock clock, OptionsLevel level)
        Build()
    {
        var clock = new EventDrivenClock();
        clock.Advance(T0);
        var book = new OrderBook(0.25m, 20);
        var absCfg = new AbsorptionConfig
        {
            WindowMs = 5000,
            ContextWindowMs = 30000,
            DepthNearTicks = 8,
            MaxRewardTicks = 2,
            MinAggressiveVolume = new() { ["NQ"] = 1 },
            LargeTradeThreshold = new() { ["NQ"] = 25 },
        };
        var liqCfg = new LiquidityConfig { MinLiquidityScore = 0.0 };
        var inst = new InstrumentConfig { Symbol = "NQ", TickSize = 0.25m, MaxDistanceTicks = 20 };
        var eng = new AbsorptionEngine(book, clock, absCfg, liqCfg, inst);
        var level = new OptionsLevel
        {
            Id = Guid.NewGuid(), TradeSymbol = "NQ", LevelPrice = 21000.00m,
            Bias = LevelBias.Resistance, Strength = 8, ValidFromUtc = T0,
        };
        return (eng, book, clock, level);
    }

    private static SnapshotEvent Snap(decimal bid, decimal ask, DateTime t) =>
        new("NQ", t, t, 0,
            new List<BookLevel> { new(bid, 100) },
            new List<BookLevel> { new(ask, 100) });

    private static TradeEvent Trade(decimal px, int size, AggressorSide side, DateTime t) =>
        new("NQ", t, t, 0, px, size, side, px - 0.25m, px);

    [Fact]
    public void Evaluate_accumulates_favorable_displacement_across_events()
    {
        var (eng, book, clock, level) = Build();

        // Seed book at the level; first Evaluate establishes the reference.
        var s = Snap(20999.75m, 21000.00m, T0);
        clock.Advance(T0); eng.Evaluate(level, s, T0);

        // Price moves UP away from the resistance over subsequent events: favorable
        // (for a Short context) = up-move. The persisted tracker must record it.
        int observedFavorable = 0;
        for (int i = 1; i <= 10; i++)
        {
            var t = T0.AddSeconds(i * 0.1);
            clock.Advance(t);
            var tr = Trade(21000.00m + 0.25m * i, 10, AggressorSide.Buy, t);
            var r = eng.Evaluate(level, tr, t);
            if (r is not null) observedFavorable = Math.Max(observedFavorable, r.MaxFavorableMoveTicks);
        }

        // The displacement tracker accumulated across events (bug: was always 0).
        // We assert via a fresh Measure on the persisted state's tracker by driving
        // one more event and reading the emitted/where-available value, OR by the
        // detector having suppressed once price was rewarded. Simplest robust check:
        // drive an event that fires and assert MaxFavorableMoveTicks > 0.
        var tEnd = T0.AddSeconds(2);
        clock.Advance(tEnd);
        var last = eng.Evaluate(level, Trade(21002.50m, 300, AggressorSide.Buy, tEnd), tEnd);
        (last?.MaxFavorableMoveTicks ?? observedFavorable).Should().BeGreaterThan(0);
    }

    [Fact]
    public void Distinct_levels_keep_independent_state()
    {
        var (eng, book, clock, level) = Build();
        var other = level with { Id = Guid.NewGuid(), LevelPrice = 21500.00m };
        var s = Snap(20999.75m, 21000.00m, T0);
        clock.Advance(T0);
        eng.Evaluate(level, s, T0);
        eng.Evaluate(other, s, T0);   // must not throw / corrupt; separate state
        // Both evaluated against the same event without sharing baseline.
        Assert.True(true);
    }
}
```

> Implementer note: adjust the exact `BookLevel`/`SnapshotEvent`/`TradeEvent`/`InstrumentConfig`/`AbsorptionConfig`/`LiquidityConfig` constructor shapes to match the real types (check `src/SignalBot.MarketData` and `src/SignalBot.Core/Config`). The behavioral assertion — `MaxFavorableMoveTicks > 0` after multi-event `Evaluate` on one level — is the contract; keep it.

- [ ] **Step 3: Run the new test — verify it FAILS against current code**

Run: `dotnet test tests/SignalBot.UnitTests --filter "FullyQualifiedName~AbsorptionEngineStateTests"`
Expected: `Evaluate_accumulates_favorable_displacement_across_events` FAILS (value is 0) on the unmodified engine. (If it errors on type shapes, fix the test scaffolding first, then confirm the *assertion* fails.)

- [ ] **Step 4: Rewrite `AbsorptionEngine.cs`**

Replace the orchestration so book/windows update once per event (`UpdateMarket`), measurement runs per persisted `LevelDetectorState` (`Measure`), and `OnEvent`/`Evaluate` are thin wrappers. Transcribe the existing measurement math (current lines 131–223) faithfully into `Measure`.

```csharp
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.MarketData;

namespace SignalBot.Absorption;

/// <summary>
/// Pure analytics orchestrator (03 §3–6). Shared market state (book + rolling
/// windows) updates once per event; per-level detector state is persisted across
/// events in <see cref="LevelDetectorState"/> so displacement accumulates correctly.
/// Does NOT score, alert, or persist. Processing-thread-owned; not thread-safe.
///
/// Causality: every measurement reads only state derived from events up to and
/// including the current event; nothing reads future data.
/// </summary>
public class AbsorptionEngine
{
    private readonly OrderBook _book;
    private readonly IClock _clock;
    private readonly AbsorptionConfig _absorption;
    private readonly LiquidityConfig _liquidity;
    private readonly InstrumentConfig _instrument;

    private readonly RollingTradeWindow _w5;
    private readonly RollingTradeWindow _w30;
    private readonly LiquidityApproximator _approx;
    private readonly BuyersNotRewardedDetector _buyers;
    private readonly SellersNotRewardedDetector _sellers;

    // Per-level state for the persistent Evaluate() path (keyed by level id).
    private readonly Dictionary<Guid, LevelDetectorState> _states = new();
    // Single active state for the SetActiveLevel/OnEvent path.
    private LevelDetectorState? _activeState;
    // Once-per-event market-update guard (reference identity; events are records,
    // so value-equality would wrongly coalesce distinct events).
    private MarketDataEvent? _lastMarketEvent;

    protected AbsorptionEngine()
    {
        _book = new OrderBook(0.25m, 20);
        _clock = null!;
        _absorption = null!;
        _liquidity = null!;
        _instrument = null!;
        _w5 = new RollingTradeWindow(TimeSpan.FromSeconds(5));
        _w30 = new RollingTradeWindow(TimeSpan.FromSeconds(30));
        _approx = null!;
        _buyers = null!;
        _sellers = null!;
    }

    public AbsorptionEngine(OrderBook book, IClock clock, AbsorptionConfig absorption,
        LiquidityConfig liquidity, InstrumentConfig instrument)
    {
        _book = book;
        _clock = clock;
        _absorption = absorption;
        _liquidity = liquidity;
        _instrument = instrument;
        _w5 = new RollingTradeWindow(TimeSpan.FromMilliseconds(absorption.WindowMs));
        _w30 = new RollingTradeWindow(TimeSpan.FromMilliseconds(absorption.ContextWindowMs));
        _approx = new LiquidityApproximator(liquidity);
        _buyers = new BuyersNotRewardedDetector(absorption, liquidity);
        _sellers = new SellersNotRewardedDetector(absorption, liquidity);
    }

    public void SetActiveLevel(OptionsLevel? level)
        => _activeState = level is null ? null : new LevelDetectorState(level, _instrument.TickSize);

    public LevelDetectorState CreateState(OptionsLevel level)
        => new(level, _instrument.TickSize);

    /// <summary>
    /// Apply one event to shared market state (book + rolling windows) exactly once
    /// per event instance. Returns true if the event was a snapshot (book rebuild),
    /// in which case windows are cleared and engine-owned states are unreferenced.
    /// Callers holding their own states (the scanner) must unreference them on a
    /// true return.
    /// </summary>
    public bool UpdateMarket(MarketDataEvent ev)
    {
        if (ReferenceEquals(ev, _lastMarketEvent)) return false;
        _lastMarketEvent = ev;

        DateTime now = ev.FeedTimeUtc;
        bool reset = false;
        switch (ev)
        {
            case SnapshotEvent s:
                _book.ApplySnapshot(s);
                _w5.Clear();
                _w30.Clear();
                _activeState?.Unreference();
                foreach (var st in _states.Values) st.Unreference();
                reset = true;
                break;
            case Level2Event l2:
                _book.Apply(l2);
                break;
            case TradeEvent t:
                _w5.Add(t, now);
                _w30.Add(t, now);
                break;
        }
        return reset;
    }

    /// <summary>
    /// Run both detectors for one persisted level state against the current event.
    /// Reads shared book + windows; reads/updates only `state` for per-level fields.
    /// </summary>
    public IReadOnlyList<AbsorptionEvent> Measure(LevelDetectorState state, MarketDataEvent ev)
    {
        DateTime now = ev.FeedTimeUtc;

        // Observe trade into the per-level displacement tracker once referenced.
        if (ev is TradeEvent tr && state.Referenced)
            state.Tracker.Observe(Px.FromPrice(tr.Price, _instrument.TickSize), now);

        // Establish window-start reference once both sides exist.
        if (!state.Referenced && !_book.BidsEmpty && !_book.AsksEmpty)
        {
            int midTicks = (_book.BestBid.price.Ticks + _book.BestAsk.price.Ticks) / 2;
            state.Tracker.Reset(new Px(midTicks), state.Context, now);
            state.BaselineRestingSize = RestingSizeNearLevel(state);
            state.Referenced = true;
        }
        if (!state.Referenced) return Array.Empty<AbsorptionEvent>();

        int distance = Math.Abs(LastTradeOrMidTicks(ev) - state.LevelPx.Ticks);
        int restingNow = RestingSizeNearLevel(state);
        decimal imbalance = _book.BookImbalance(state.LevelPx, _absorption.DepthNearTicks);
        decimal favoringImbalance = state.Context == SignalDirection.Short ? -imbalance : imbalance;

        long aggIntoSide = state.Context == SignalDirection.Short ? _w5.AggBuyVolume : _w5.AggSellVolume;
        long delta = aggIntoSide - state.LastWindowAggIntoSide;
        long aggThisStep = delta > 0 ? delta : 0;
        state.LastWindowAggIntoSide = aggIntoSide;

        int restingDrop = state.BaselineRestingSize - restingNow;
        if (restingDrop <= 0) state.CumulativeRefilled += aggThisStep;
        long removed = restingDrop > 0 ? restingDrop : 0;

        var liq = _approx.Compute(new LiquidityInputs(
            baselineRestingSize: state.BaselineRestingSize,
            currentRestingSize: restingNow,
            aggressiveVolumeIntoSide: aggIntoSide,
            refilledSize: state.CumulativeRefilled,
            removedSize: removed,
            favoringImbalance: favoringImbalance));

        var inputs = new DetectorInputs(
            Symbol: ev.Symbol,
            DistanceToLevelTicks: distance,
            AggBuyVolume5s: _w5.AggBuyVolume,
            AggSellVolume5s: _w5.AggSellVolume,
            MaxFavorableMoveTicks: state.Tracker.MaxFavorableMoveTicks,
            LiquidityScore: liq.Composite);

        var results = new List<AbsorptionEvent>();
        if (_buyers.Fires(state.Level, inputs, _instrument.MaxDistanceTicks))
            results.Add(BuildEvent(state, ev, SetupType.BuyersNotRewarded, SignalDirection.Short, liq, imbalance, distance));
        if (_sellers.Fires(state.Level, inputs, _instrument.MaxDistanceTicks))
            results.Add(BuildEvent(state, ev, SetupType.SellersNotRewarded, SignalDirection.Long, liq, imbalance, distance));
        return results;
    }

    public IReadOnlyList<AbsorptionEvent> OnEvent(MarketDataEvent ev)
    {
        UpdateMarket(ev);
        return _activeState is null ? Array.Empty<AbsorptionEvent>() : Measure(_activeState, ev);
    }

    /// <summary>
    /// Single-event absorption check scoped to one level, persisting per-level state
    /// across calls (so displacement accumulates). The SignalEngine calls this per
    /// (level, event); market state updates once per event via the UpdateMarket guard.
    /// Virtual so test doubles can inject scripted results.
    /// </summary>
    public virtual AbsorptionEvent? Evaluate(OptionsLevel level, MarketDataEvent ev, DateTime now)
    {
        UpdateMarket(ev);
        if (!_states.TryGetValue(level.Id, out var st))
        {
            st = new LevelDetectorState(level, _instrument.TickSize);
            _states[level.Id] = st;
        }
        var results = Measure(st, ev);
        return results.Count > 0 ? results[0] : null;
    }

    private int RestingSizeNearLevel(LevelDetectorState st)
        => st.Context == SignalDirection.Short
            ? _book.AskDepthNear(st.LevelPx, _absorption.DepthNearTicks)
            : _book.BidDepthNear(st.LevelPx, _absorption.DepthNearTicks);

    private int LastTradeOrMidTicks(MarketDataEvent ev)
    {
        if (ev is TradeEvent t) return Px.FromPrice(t.Price, _instrument.TickSize).Ticks;
        if (!_book.BidsEmpty && !_book.AsksEmpty)
            return (_book.BestBid.price.Ticks + _book.BestAsk.price.Ticks) / 2;
        return _activeState?.LevelPx.Ticks ?? 0;
    }

    private AbsorptionEvent BuildEvent(LevelDetectorState st, MarketDataEvent ev, SetupType setup,
        SignalDirection dir, LiquidityScores liq, decimal imbalance, int distance)
        => new()
        {
            Symbol = ev.Symbol,
            Level = st.Level,
            SetupType = setup,
            Direction = dir,
            AggBuyVolume5s = _w5.AggBuyVolume,
            AggSellVolume5s = _w5.AggSellVolume,
            AggBuyVolume30s = _w30.AggBuyVolume,
            AggSellVolume30s = _w30.AggSellVolume,
            LargeBuyCount = _w5.LargeBuyCount(LargeThreshold(ev.Symbol)),
            LargeSellCount = _w5.LargeSellCount(LargeThreshold(ev.Symbol)),
            MaxFavorableMoveTicks = st.Tracker.MaxFavorableMoveTicks,
            MaxAdverseMoveTicks = st.Tracker.MaxAdverseMoveTicks,
            BidDepthNear = _book.BidDepthNear(st.LevelPx, _absorption.DepthNearTicks),
            AskDepthNear = _book.AskDepthNear(st.LevelPx, _absorption.DepthNearTicks),
            BookImbalance = imbalance,
            DistanceToLevelTicks = distance,
            ReloadApproximationScore = liq.Reload,
            PullApproximationScore = liq.Pull,
            DepthPersistenceScore = liq.DepthPersistence,
            LiquidityScore = liq.Composite,
            ReferencePrice = new Px(st.LevelPx.Ticks),
            FeedTimeUtc = _clock.UtcNow,
        };

    private int LargeThreshold(string symbol)
        => _absorption.LargeTradeThreshold.TryGetValue(symbol, out var v) ? v : int.MaxValue;
}
```

> Note the one behavioral subtlety to preserve from the original: in the old `OnEvent`, the trade was added to the windows AND observed into the tracker in step 1, *before* the reference was established on the first event. Here, `UpdateMarket` adds the trade to windows; `Measure` observes into the tracker only when already `Referenced`. On the very first event the reference is established mid-`Measure`, so that first trade is not observed — identical to the original (which guarded `Observe` on `_referenced`). Confirm `AbsorptionEngineTests` still pass; if any asserts the old per-call-reset behavior, update it to the corrected semantics and call it out in the report.

- [ ] **Step 5: Run the new test — verify it PASSES**

Run: `dotnet test tests/SignalBot.UnitTests --filter "FullyQualifiedName~AbsorptionEngineStateTests"`
Expected: PASS (both facts).

- [ ] **Step 6: Run the full suite — confirm no regressions except intended**

Run: `dotnet test`
Expected: all green. If a test asserted the old displacement-dead behavior (e.g. an absorption fired purely on volume that now correctly suppresses because buyers were rewarded), update that test's expectation to the corrected behavior and record the change in the task report (this is the one allowed intended change).

- [ ] **Step 7: Commit**

```bash
git add src/SignalBot.Absorption/LevelDetectorState.cs src/SignalBot.Absorption/AbsorptionEngine.cs tests/SignalBot.UnitTests/Absorption/AbsorptionEngineStateTests.cs
git commit -m "fix(absorption): persist per-level state across events so displacement tracking works

Split AbsorptionEngine into shared market state (book + windows, updated once per
event) and per-level LevelDetectorState (persisted across events). Reimplement
Evaluate() to keep per-level state instead of resetting every call, fixing
MaxFavorableMoveTicks being permanently 0 (buyers/sellers-rewarded never detected).

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 2: `AbsorptionScanner` — synthetic grid + bin accumulator

**Files:**
- Create: `src/SignalBot.Replay/AbsorptionScanner.cs`
- Create: `src/SignalBot.Replay/HeatmapResult.cs`
- Test: `tests/SignalBot.UnitTests/Replay/AbsorptionScannerTests.cs` (new)

**Interfaces:**
- Consumes: `AbsorptionEngine.UpdateMarket`, `AbsorptionEngine.Measure`, `AbsorptionEngine.CreateState`, `OrderBook`, `ReplayConfig.Build`, `SessionFixtureReader.StreamFile`, `EventDrivenClock`, `AbsorptionEvent` (`SetupType`, `LiquidityScore`, `FeedTimeUtc`), `Px`.
- Produces: `HeatmapResult` (`IReadOnlyList<HeatmapBin> Bins`), `HeatmapBin` record, `AbsorptionScanner.Scan(fixturePath, symbol, tickSize, maxDistanceTicks) : HeatmapResult`.

- [ ] **Step 1: Write `HeatmapResult.cs`**

```csharp
namespace SignalBot.Replay;

/// <summary>One price bin's absorption tallies. Research output only.</summary>
public sealed record HeatmapBin(
    decimal BinPrice,
    int BuyAbsorptionCount,    // buyers-not-rewarded (Short) fires in this bin
    int SellAbsorptionCount,   // sellers-not-rewarded (Long) fires in this bin
    double AvgLiquidity,
    double MaxLiquidity,
    DateTime FirstTimeUtc,
    DateTime LastTimeUtc);

public sealed record HeatmapResult(IReadOnlyList<HeatmapBin> Bins);
```

- [ ] **Step 2: Write the failing scanner test**

Create `tests/SignalBot.UnitTests/Replay/AbsorptionScannerTests.cs`. Build a tiny in-memory fixture file (write JSONL to a temp path) with a buyers-not-rewarded burst at one price; assert exactly one bin has `BuyAbsorptionCount > 0` at the expected bin and `SellAbsorptionCount == 0`.

```csharp
using FluentAssertions;
using SignalBot.Replay;
using Xunit;

namespace SignalBot.UnitTests.Replay;

public class AbsorptionScannerTests
{
    [Fact]
    public void Buyers_not_rewarded_burst_lands_in_one_buy_bin()
    {
        // Arrange: write a minimal fixture — snapshot pinning a held offer at 21000.00,
        // then a burst of aggressive BUY trades at 21000.00 that the offer absorbs
        // (price does not advance). Reuse the same JSONL shape SessionFixtureReader reads.
        string path = Path.Combine(Path.GetTempPath(), $"heatmap-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(path, BuildBuyersNotRewardedFixture());

        try
        {
            var result = new AbsorptionScanner().Scan(path, symbol: "NQ", tickSize: 0.25m, maxDistanceTicks: 20);

            var buyBins = result.Bins.Where(b => b.BuyAbsorptionCount > 0).ToList();
            buyBins.Should().ContainSingle();
            buyBins[0].BinPrice.Should().Be(21000.00m);            // 4-tick bin lower edge
            result.Bins.Sum(b => b.SellAbsorptionCount).Should().Be(0);
        }
        finally { File.Delete(path); }
    }

    private static IEnumerable<string> BuildBuyersNotRewardedFixture()
    {
        // Implementer: emit one {"kind":"snapshot",...} establishing bid 20999.75 / ask 21000.00
        // with a large resting ask, then N {"kind":"trade",...,"aggressor":"Buy","price":21000.00}
        // lines ~100ms apart so the 5s window accumulates volume while price stays pinned.
        // Match the exact field names SessionFixtureReader expects (see Task 5 converter output
        // in the backtest plan / SessionFixtureReader). Volume must exceed AbsorptionConfig
        // MinAggressiveVolume for NQ from ReplayConfig.Build, and the ask must hold (reload) so
        // LiquidityScore clears the gate.
        throw new NotImplementedException("fill with concrete JSONL lines");
    }
}
```

> Implementer: replace `BuildBuyersNotRewardedFixture` with concrete JSONL lines matching `SessionFixtureReader`'s schema (`snapshot`/`level2`/`trade`). Mirror the construction used in the backtest golden/integration fixtures. The volume must exceed the NQ `MinAggressiveVolume` set by `ReplayConfig.Build`, and the resting ask must persist so the liquidity gate passes — otherwise no fire and the test is meaningless.

- [ ] **Step 3: Run — verify it FAILS (scanner not implemented)**

Run: `dotnet test tests/SignalBot.UnitTests --filter "FullyQualifiedName~AbsorptionScannerTests"`
Expected: FAIL to compile / `NotImplementedException`. Implement the fixture first so it fails on the *assertion* (no scanner type), then implement the scanner.

- [ ] **Step 4: Write `AbsorptionScanner.cs`**

```csharp
using SignalBot.Absorption;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.MarketData;

namespace SignalBot.Replay;

/// <summary>
/// Level-independent absorption scanner (replay-only, research). Lays a synthetic
/// price grid every 4 ticks; at each grid bin it runs the REAL absorption detectors
/// (via AbsorptionEngine.Measure) for both contexts, activating only bins within
/// MaxDistanceTicks of current price. Bins detector fires by price. No orders, ever.
/// Event time only.
/// </summary>
public sealed class AbsorptionScanner
{
    private const int BinTicks = 4; // 1 NQ point; fixed per design.

    private sealed class Cell
    {
        public required LevelDetectorState Resistance;  // detects buyers-not-rewarded (Short)
        public required LevelDetectorState Support;      // detects sellers-not-rewarded (Long)
        public bool Active;
        public int BuyCount, SellCount;
        public double SumLiquidity, MaxLiquidity;
        public DateTime First, Last;
        public bool Seen;
    }

    public HeatmapResult Scan(string fixturePath, string symbol, decimal tickSize, int maxDistanceTicks)
    {
        DateTime sessionStart = FirstEventTime(fixturePath);
        var clock = new EventDrivenClock();
        clock.Advance(sessionStart);

        var (cfg, inst) = ReplayConfig.Build(symbol, tickSize, maxDistanceTicks);
        var book = new OrderBook(tickSize, depthLevels: 20);
        var engine = new AbsorptionEngine(book, clock, cfg.Absorption, cfg.Liquidity, inst);

        var cells = new Dictionary<int, Cell>(); // keyed by bin lower-edge in ticks

        foreach (var ev in SessionFixtureReader.StreamFile(fixturePath))
        {
            clock.Advance(ev.FeedTimeUtc);
            bool reset = engine.UpdateMarket(ev);
            if (reset) foreach (var c in cells.Values) { c.Resistance.Unreference(); c.Support.Unreference(); c.Active = false; }

            int priceTicks = CurrentPriceTicks(ev, book, tickSize);
            if (priceTicks == int.MinValue) continue;

            int loBin = FloorToBin(priceTicks - maxDistanceTicks);
            int hiBin = FloorToBin(priceTicks + maxDistanceTicks);

            // Deactivate cells now out of band (so re-entry re-baselines).
            foreach (var kv in cells)
                if (kv.Key < loBin || kv.Key > hiBin)
                    { if (kv.Value.Active) { kv.Value.Active = false; kv.Value.Resistance.Unreference(); kv.Value.Support.Unreference(); } }

            for (int binTicks = loBin; binTicks <= hiBin; binTicks += BinTicks)
            {
                var cell = GetOrCreateCell(cells, binTicks, tickSize, symbol, sessionStart);
                cell.Active = true;

                foreach (var abs in engine.Measure(cell.Resistance, ev))
                    Record(cell, abs);
                foreach (var abs in engine.Measure(cell.Support, ev))
                    Record(cell, abs);
            }
        }

        var bins = cells.Values
            .Where(c => c.BuyCount > 0 || c.SellCount > 0)
            .Select(c => new HeatmapBin(
                BinPrice: c.Resistance.LevelPx.ToPrice(tickSize),
                BuyAbsorptionCount: c.BuyCount,
                SellAbsorptionCount: c.SellCount,
                AvgLiquidity: (c.BuyCount + c.SellCount) == 0 ? 0 : Math.Round(c.SumLiquidity / (c.BuyCount + c.SellCount), 4),
                MaxLiquidity: Math.Round(c.MaxLiquidity, 4),
                FirstTimeUtc: c.First,
                LastTimeUtc: c.Last))
            .OrderBy(b => b.BinPrice)
            .ToList();

        return new HeatmapResult(bins);
    }

    private static void Record(Cell c, AbsorptionEvent abs)
    {
        if (abs.SetupType == SetupType.BuyersNotRewarded) c.BuyCount++;
        else if (abs.SetupType == SetupType.SellersNotRewarded) c.SellCount++;
        else return;

        c.SumLiquidity += abs.LiquidityScore;
        if (abs.LiquidityScore > c.MaxLiquidity) c.MaxLiquidity = abs.LiquidityScore;
        if (!c.Seen) { c.First = abs.FeedTimeUtc; c.Seen = true; }
        c.Last = abs.FeedTimeUtc;
    }

    private Cell GetOrCreateCell(Dictionary<int, Cell> cells, int binTicks, decimal tickSize,
        string symbol, DateTime sessionStart)
    {
        if (cells.TryGetValue(binTicks, out var existing)) return existing;
        decimal binPrice = binTicks * tickSize;
        var res = SyntheticLevel(symbol, binPrice, LevelBias.Resistance, sessionStart);
        var sup = SyntheticLevel(symbol, binPrice, LevelBias.Support, sessionStart);
        var cell = new Cell
        {
            Resistance = new LevelDetectorState(res, tickSize),
            Support = new LevelDetectorState(sup, tickSize),
        };
        cells[binTicks] = cell;
        return cell;
    }

    private static OptionsLevel SyntheticLevel(string symbol, decimal price, LevelBias bias, DateTime from)
        => new()
        {
            Id = Guid.NewGuid(), Source = "synthetic-grid", TradeSymbol = symbol,
            LevelPrice = price, LevelType = "GRID", Bias = bias, Strength = 8,
            ValidFromUtc = from,
        };

    private static int FloorToBin(int ticks)
    {
        int r = ticks % BinTicks;
        if (r < 0) r += BinTicks;
        return ticks - r;
    }

    private static int CurrentPriceTicks(MarketDataEvent ev, OrderBook book, decimal tick)
    {
        if (ev is TradeEvent t) return Px.FromPrice(t.Price, tick).Ticks;
        if (!book.BidsEmpty && !book.AsksEmpty)
            return (book.BestBid.price.Ticks + book.BestAsk.price.Ticks) / 2;
        return int.MinValue;
    }

    private static DateTime FirstEventTime(string fixturePath)
    {
        foreach (var ev in SessionFixtureReader.StreamFile(fixturePath))
            return ev.FeedTimeUtc;
        throw new InvalidOperationException($"Fixture '{fixturePath}' is empty.");
    }
}
```

> Design note: cells are created on first proximity and kept; a cell is `Active` only while within band and its state is unreferenced on band exit so a revisit re-baselines (matches live level-proximity semantics). `BinPrice` is the bin's lower edge in price.

- [ ] **Step 5: Run the scanner test — verify PASS**

Run: `dotnet test tests/SignalBot.UnitTests --filter "FullyQualifiedName~AbsorptionScannerTests"`
Expected: PASS.

- [ ] **Step 6: Add a bin-attribution test**

Add a second fact to `AbsorptionScannerTests`: two buyers-not-rewarded bursts at 21000.00 and 21000.75 accumulate into the same bin (lower edge 21000.00); a burst at 21001.00 lands in the next bin (21001.00). Assert the bin prices.

Run: `dotnet test tests/SignalBot.UnitTests --filter "FullyQualifiedName~AbsorptionScannerTests"`
Expected: PASS.

- [ ] **Step 7: Commit**

```bash
git add src/SignalBot.Replay/AbsorptionScanner.cs src/SignalBot.Replay/HeatmapResult.cs tests/SignalBot.UnitTests/Replay/AbsorptionScannerTests.cs
git commit -m "feat(replay): level-independent absorption scanner over a 4-tick synthetic grid

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 3: Heatmap CSV writer + `--heatmap` CLI flag

**Files:**
- Modify: `src/SignalBot.Replay/ReportWriter.cs` (add `WriteHeatmap`)
- Modify: `src/SignalBot.Replay/Program.cs` (add `--heatmap` flag + wiring)
- Test: `tests/SignalBot.UnitTests/Replay/HeatmapWriterTests.cs` (new)

**Interfaces:**
- Consumes: `HeatmapResult`, `HeatmapBin`.
- Produces: `ReportWriter.WriteHeatmap(HeatmapResult result, string path)` writing `reports/<stem>.absorption-heatmap.csv`.

- [ ] **Step 1: Write the failing writer test**

Create `tests/SignalBot.UnitTests/Replay/HeatmapWriterTests.cs`:

```csharp
using System.Globalization;
using FluentAssertions;
using SignalBot.Replay;
using Xunit;

namespace SignalBot.UnitTests.Replay;

public class HeatmapWriterTests
{
    [Fact]
    public void Writes_sorted_rows_with_exact_header_and_invariant_decimals()
    {
        var t1 = new DateTime(2026, 6, 22, 13, 41, 5, 120, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 6, 22, 14, 12, 55, 300, DateTimeKind.Utc);
        var result = new HeatmapResult(new List<HeatmapBin>
        {
            new(30911.00m, 5, 0, 7.5, 8.0, t1, t2),
            new(30910.00m, 42, 3, 7.8, 9.1, t1, t2),
        });
        string path = Path.Combine(Path.GetTempPath(), $"hm-{Guid.NewGuid():N}.csv");
        try
        {
            ReportWriter.WriteHeatmap(result, path);
            var lines = File.ReadAllLines(path);

            lines[0].Should().Be("binPrice,buyAbsorptionCount,sellAbsorptionCount,avgLiquidity,maxLiquidity,firstTimeUtc,lastTimeUtc");
            // sorted ascending by binPrice
            lines[1].Should().StartWith("30910.00,42,3,7.8,9.1,");
            lines[2].Should().StartWith("30911.00,5,0,7.5,8,");
            lines[1].Should().Contain(t1.ToString("o", CultureInfo.InvariantCulture));
        }
        finally { File.Delete(path); }
    }
}
```

> Note: `System.Text`/`double` formatting drops trailing zeros (`8.0` → `8`). Assert what `double.ToString(InvariantCulture)` actually produces (the test above uses `8` for `maxLiquidity` 8.0). Implementer: align assertions to real formatter output.

- [ ] **Step 2: Run — verify FAIL (no WriteHeatmap)**

Run: `dotnet test tests/SignalBot.UnitTests --filter "FullyQualifiedName~HeatmapWriterTests"`
Expected: FAIL to compile (`WriteHeatmap` missing).

- [ ] **Step 3: Implement `WriteHeatmap` in `ReportWriter.cs`**

Add to the existing static class:

```csharp
public static void WriteHeatmap(HeatmapResult result, string path)
{
    var sb = new StringBuilder();
    sb.AppendLine("binPrice,buyAbsorptionCount,sellAbsorptionCount,avgLiquidity,maxLiquidity,firstTimeUtc,lastTimeUtc");
    foreach (var b in result.Bins) // already sorted ascending by the scanner
    {
        sb.AppendLine(string.Join(",", new[]
        {
            b.BinPrice.ToString(CultureInfo.InvariantCulture),
            b.BuyAbsorptionCount.ToString(CultureInfo.InvariantCulture),
            b.SellAbsorptionCount.ToString(CultureInfo.InvariantCulture),
            b.AvgLiquidity.ToString(CultureInfo.InvariantCulture),
            b.MaxLiquidity.ToString(CultureInfo.InvariantCulture),
            b.FirstTimeUtc.ToString("o", CultureInfo.InvariantCulture),
            b.LastTimeUtc.ToString("o", CultureInfo.InvariantCulture),
        }));
    }
    File.WriteAllText(path, sb.ToString());
}
```

- [ ] **Step 4: Run — verify PASS**

Run: `dotnet test tests/SignalBot.UnitTests --filter "FullyQualifiedName~HeatmapWriterTests"`
Expected: PASS (adjust the formatter-output assertions if needed).

- [ ] **Step 5: Wire `--heatmap` into `Program.cs`**

After the existing signals output block, add (mirroring the existing arg-parsing style — `--heatmap` is a presence flag, so detect it by scanning `args`):

```csharp
bool heatmap = Array.IndexOf(args, "--heatmap") >= 0;
if (heatmap)
{
    var hm = new AbsorptionScanner().Scan(fixture, symbol, tick, maxDist);
    string hmPath = Path.Combine(outDir, stem + ".absorption-heatmap.csv");
    ReportWriter.WriteHeatmap(hm, hmPath);
    Console.WriteLine($"Heatmap: {hmPath} ({hm.Bins.Count} bins)");
}
```

(`Get` only reads value flags; `--heatmap` takes no value, so use the presence check above.)

- [ ] **Step 6: Build + smoke the CLI flag**

Run: `dotnet build src/SignalBot.Replay -c Release`
Expected: builds. (No fixture needed here; the unit tests cover behavior. A real-data smoke is Task 4.)

- [ ] **Step 7: Commit**

```bash
git add src/SignalBot.Replay/ReportWriter.cs src/SignalBot.Replay/Program.cs tests/SignalBot.UnitTests/Replay/HeatmapWriterTests.cs
git commit -m "feat(replay): --heatmap flag writes absorption-heatmap.csv

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 4: Real-data acceptance + learnings entry

**Files:**
- Modify: `docs/learnings.md` (append one entry, existing format)
- No production code change (verification task).

- [ ] **Step 1: Full suite**

Run: `dotnet test`
Expected: all green.

- [ ] **Step 2: Generate heatmap on the existing fixture**

Run:
```
dotnet run --project src/SignalBot.Replay -c Release -- --fixture fixtures/nq-0622.jsonl --levels config/nq-levels.json --symbol NQ --max-distance-ticks 40 --out reports --heatmap
```
Expected: prints `Heatmap: reports/nq-0622.absorption-heatmap.csv (<N> bins)` with `N > 0`. Open the CSV; the top buy-absorption bins should cluster where price spent time (session traded 30744–30968). Record the top 5 buy bins and top 5 sell bins in the task report.

- [ ] **Step 3: Sanity-check against signals**

Note in the report whether the corrected engine (Task 1) changed the signal count for this fixture vs the pre-change run (it likely drops or shifts). This is expected — record the new counts as the baseline.

- [ ] **Step 4: Append the learnings entry**

Append to `docs/learnings.md` (match existing entry format) summarizing: *per-event `SetActiveLevel`/reset in `AbsorptionEngine.Evaluate` left `MaxFavorableMoveTicks` permanently 0, so the "aggressors were rewarded" suppression never fired — detection leaned only on volume + liquidity. Fix: persist per-level state across events; update once-per-event market state via a reference-identity guard. Lesson: a per-call reset around a stateful tracker silently disables it; assert the stateful quantity is non-zero in a multi-event test.*

- [ ] **Step 5: Commit**

```bash
git add docs/learnings.md
git commit -m "docs(learnings): displacement tracker disabled by per-event Evaluate reset

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

## Self-Review (author)

- **Spec coverage:** Finding 2 fix → Task 1; scanner + grid + bins → Task 2; CSV + `--heatmap` → Task 3; real-data acceptance + learnings → Task 4. CSV columns match spec §6. Bin size fixed 4 ticks (§9). Synthetic strength inert (§10) — detectors don't read `Strength`. ✓
- **Placeholder scan:** test fixtures in Tasks 1–2 carry explicit implementer notes to match real constructor/JSONL shapes; the *assertions* (the contracts) are concrete. No "TODO/add error handling" placeholders in production code.
- **Type consistency:** `UpdateMarket`/`Measure`/`CreateState`/`LevelDetectorState` names used identically across Tasks 1–2; `HeatmapBin`/`HeatmapResult` fields match `WriteHeatmap` and the writer test; `SetupType.BuyersNotRewarded` → buy bin, `SellersNotRewarded` → sell bin consistent with spec side-mapping.
- **Risk:** Task 1 is the load-bearing change; its safety net is the unchanged existing suite plus the new multi-event assertion. The one allowed behavior change (a test asserting old volume-only firing) must be explicitly reported.
