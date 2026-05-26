# Absorption Heatmap (level-independent) — Design

**Date:** 2026-06-29
**Status:** Approved (pending spec review)
**Goal:** Produce a price-binned map of *where the market actually absorbed aggression* over a replay session — independent of the user's GEX/options levels — so the user can discover and validate where to place levels.

## 1. Context

The bot only evaluates absorption *near an active level* (`SignalEngine.OnEvent` proximity early-out → `AbsorptionEngine.Evaluate(level, ev, now)`). When a replay produces 0 signals, the user can't tell whether (a) absorption never happened, or (b) it happened away from their levels. The heatmap answers (b): it runs the **same absorption detectors** across a dense grid of synthetic price levels spanning the session and reports, per price bin, how strongly the market absorbed buying vs selling.

This is a V1 research/diagnostic slice. It is **replay-only**, off the hot path, and **never** places or routes orders.

## 2. Two findings that shape the design

**Finding 1 — a heatmap is "absorption detected without a real level."**
`AbsorptionEngine.OnEvent` ([AbsorptionEngine.cs:98](../../../src/SignalBot.Absorption/AbsorptionEngine.cs#L98)) already runs both detectors every event — buyers-not-rewarded → Short, sellers-not-rewarded → Long. A level only supplies *where* and *which side rests*. So a heatmap = run the same detectors against a grid of synthetic levels and bin the fires by price. No new detection math.

**Finding 2 — the live `Evaluate()` path silently disables displacement (likely bug).**
The live engine calls `Evaluate(level, ev, now)` ([AbsorptionEngine.cs:236](../../../src/SignalBot.Absorption/AbsorptionEngine.cs#L236)), which does `SetActiveLevel(level)` → `OnEvent(ev)` → `SetActiveLevel(null)` **per event**. `SetActiveLevel` resets `_referenced`, `_baselineRestingSize`, and the displacement tracker, and `OnEvent` re-establishes the reference *in the same call* — so `PriceDisplacementTracker.Observe` is never reached for that call and `MaxFavorableMoveTicks` is permanently 0. Consequence: the "price did **not** move in the aggressor's favor = not rewarded" confirmation is effectively skipped; fires lean almost entirely on aggression volume + liquidity. The rolling trade windows (`_w5`/`_w30`) are *not* reset by `SetActiveLevel`, so volume measures still accumulate — only displacement/baseline are dead.

The grid scanner needs intact displacement to be meaningful, and the live engine should agree with it, so **the design fixes Finding 2** (see §4). This changes core-engine behavior: live/replay signals become more selective (displacement re-enabled). It is desirable (correctness over volume-only fires) and fully test-covered, but it is a real hot-path change — the spec review is the gate.

## 3. Pipeline

```
fixtures/nq-<date>.jsonl
   │  SignalBot.Replay --heatmap   (opt-in flag; off by default)
   ▼
AbsorptionScanner  — shared market state + grid of synthetic cells, real detectors
   ▼
reports/nq-<date>.absorption-heatmap.csv
```

The existing signals run (`reports/<stem>.signals.csv` + `.summary.json`) is unchanged; `--heatmap` adds the heatmap as an extra output in the same invocation.

## 4. Component: `AbsorptionEngine` refactor (the Finding 2 fix + reuse seam)

Split the engine's state into **market state** (shared, market-wide) and **per-level detector state** (one per active level, persisted across events).

- **Market state** — `OrderBook`, `RollingTradeWindow _w5`, `RollingTradeWindow _w30`. Updated **once** per event from the event (snapshot/level2/trade). Identical for every level.
- **Per-level detector state** — a new `LevelDetectorState` holding: `OptionsLevel level`, `Px levelPx`, `SignalDirection context`, `bool referenced`, `int baselineRestingSize`, `PriceDisplacementTracker tracker`, `long lastWindowAggIntoSide`, `long cumulativeRefilled`. **Lives across events** for as long as the level is active.

New shape:
- `AbsorptionEngine.UpdateMarket(MarketDataEvent ev)` — applies the event to book + windows once (the current step 1, minus the per-level bits). On a `SnapshotEvent` it clears windows and marks all per-level states unreferenced (reconnect semantics preserved).
- `AbsorptionEngine.Measure(LevelDetectorState st, MarketDataEvent ev) : IReadOnlyList<AbsorptionEvent>` — the current steps 2–3 (establish reference once, measure inputs, run both detectors) operating on `st` instead of the engine's private fields. Because `st` persists, `tracker.Observe` accumulates across events and `MaxFavorableMoveTicks` is live.
- Trade observation: when a `TradeEvent` is processed and a level is `referenced`, `st.tracker.Observe(tradePx, now)` — moved into `Measure` so it runs against persisted state.

The existing public `Evaluate(level, ev, now)` is **reimplemented** to keep per-level state across calls instead of resetting it: the engine keeps a `Dictionary<level-id, LevelDetectorState>`; `Evaluate` calls `UpdateMarket(ev)` at most once per event (guarded so multiple level evaluations in one event don't double-apply the book) then `Measure(state-for-this-level, ev)`. Different levels stay isolated (separate states); the same level accumulates across events. Snapshot handling clears windows once and unreferences all states.

> Double-apply guard: `SignalEngine.OnEvent` loops over active levels and calls `Evaluate` once per (level, event). Book/windows must update exactly once per event regardless of how many levels are evaluated. The engine records the last applied event reference and skips `UpdateMarket` if called again for the same event instance.

This refactor is internal; `AbsorptionEvent`, the detector classes (`BuyersNotRewardedDetector.Fires`, `SellersNotRewardedDetector.Fires`), `RollingTradeWindow`, `PriceDisplacementTracker`, and `LiquidityApproximator` are reused unchanged.

## 5. Component: `AbsorptionScanner` (replay-only, in `SignalBot.Replay`)

Drives the refactored detector across a synthetic grid, sharing one market state.

- Owns one `AbsorptionEngine` (for `UpdateMarket` + `Measure`) and one `OrderBook` (the engine's), updated once per event.
- **Grid:** synthetic price bins every **4 ticks** (1 NQ point). For each bin, **two** synthetic `OptionsLevel`s — one `Bias = Resistance` (detects buyers-not-rewarded), one `Bias = Support` (detects sellers-not-rewarded) — so both absorption directions are measured at every price. Synthetic levels use a fixed strength (8) and `ValidFromUtc = session start`; they exist only inside the scanner (never written to disk, never alerts).
- **Activation by proximity:** a cell's `LevelDetectorState` is created when current price comes within `MaxDistanceTicks` of its bin and dropped when price leaves that band (so only ~`2 × MaxDistanceTicks / 4 × 2 contexts` ≈ a few dozen states are live at once). Reusing the live proximity rule keeps cost bounded; far cells are never measured.
- **Per event:** `engine.UpdateMarket(ev)` once; refresh the active-cell set from current price; for each active cell call `engine.Measure(cell.state, ev)` and record any `AbsorptionEvent` into the bin accumulator keyed by `(binPrice, side)`.

`side` = Short fires → "buy absorption" (buyers not rewarded); Long fires → "sell absorption" (sellers not rewarded).

### Bin accumulator

Per `binPrice`:
- `buyAbsorptionCount`, `sellAbsorptionCount` — number of detector fires of each kind in that bin.
- `sumLiquidity`, `maxLiquidity` — from `AbsorptionEvent.LiquidityScore`, for `avgLiquidity = sum/totalCount` and peak.
- `firstTimeUtc`, `lastTimeUtc` — `AbsorptionEvent.FeedTimeUtc` range.

## 6. Output: `reports/<stem>.absorption-heatmap.csv`

One row per bin that had at least one fire, sorted by `binPrice` ascending. Columns (InvariantCulture, same conventions as `ReportWriter`):

```
binPrice,buyAbsorptionCount,sellAbsorptionCount,avgLiquidity,maxLiquidity,firstTimeUtc,lastTimeUtc
30910.00,42,3,7.8,9.1,2026-06-22T13:41:05.120Z,2026-06-22T14:12:55.300Z
```

`binPrice` is the bin's lower edge in price (ticks → price via tick size). The user overlays their GEX levels on this profile: clusters of high `buyAbsorptionCount` are de-facto resistance, high `sellAbsorptionCount` de-facto support.

## 7. CLI / wiring (`SignalBot.Replay/Program.cs`)

Add an opt-in flag:
- `--heatmap` (boolean; absent = off). When present, after the signals run the program builds an `AbsorptionScanner`, streams the same fixture through it, and writes `reports/<stem>.absorption-heatmap.csv`.

Bin size is fixed at 4 ticks (per decision). No new required args; `--symbol`, `--tick`, `--max-distance-ticks` are reused. The scanner streams the fixture itself (one extra pass) to keep its state isolated from the signals run.

## 8. Testing

- **Finding 2 fix (unit):** drive the engine with a sequence where price is pinned at a level while aggressive buys hit a held offer (classic buyers-not-rewarded), then assert: *before* fix-style usage (`Evaluate` per event) `MaxFavorableMoveTicks` stays 0; *after* the refactor the persisted state reports a non-zero displacement window and the detector's "not rewarded" path is exercised. Concretely: a unit test on the refactored `Measure` showing `tracker.MaxFavorableMoveTicks` accumulates across events for one persisted `LevelDetectorState`.
- **Scanner golden (integration):** a tiny hand-authored fixture with a buyers-not-rewarded burst at one price; assert the heatmap has exactly one bin with `buyAbsorptionCount > 0` at the expected `binPrice` and `sellAbsorptionCount == 0`.
- **Bin attribution (unit):** events at prices 30910.00 and 30910.75 (same 4-tick bin starting 30910.00) accumulate into the same bin; 30911.00 lands in the next bin.
- **CSV format (unit):** header exact; rows sorted ascending; InvariantCulture decimals; only bins with ≥1 fire emitted.
- **Regression:** existing 360-test suite stays green; the signals run output for a fixed fixture is re-asserted after the Finding 2 fix and the new (more selective) signal count is recorded as the expected value.

## 9. Out of scope (this slice)

- Running the full `SignalScorer` per cell to show would-be final scores (useful follow-up; v1 stops at raw fires + liquidity).
- Live-app UI / WebSocket heatmap; multi-symbol; parameter sweeps; QuantData/MBO.
- Changing bin size at runtime (fixed 4 ticks; a `--bin-ticks` flag is a trivial later add).

## 10. Risks / open items

- **Core-engine behavior change (§2 Finding 2 / §4):** fixing displacement makes live + replay signals more selective. Intended, but it shifts existing signal counts; covered by the regression test in §8.
- **Cost:** one extra full pass over the fixture plus a few dozen active detector states per event. Offline/replay only; minutes on a full session, acceptable. Proximity activation keeps active-cell count bounded.
- **Synthetic strength is inert:** the detectors (`BuyersNotRewardedDetector.Fires` / `SellersNotRewardedDetector.Fires`) gate only on `Bias`, `DistanceToLevelTicks`, aggressive volume, `MaxFavorableMoveTicks`, and `LiquidityScore` — `Strength` is never read by them (it is a `SignalScorer` input, which the heatmap does not run in v1). The synthetic strength value therefore has no effect on the heatmap; 8 is a harmless placeholder.
