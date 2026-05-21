# NQ MBP-10 Backtest Replay — Design

**Date:** 2026-06-29
**Status:** Approved (pending spec review)
**Goal:** Replay real NQ MBP-10 historical data (Databento GLBX MDP3) through the *real* `SignalEngine` to test the absorption edge and iterate on the algorithm.

## 1. Context

The bot watches L2/DOM + Time & Sales for absorption near manually-entered GEX/options levels. We have Databento MBP-10 data in `backtestdata/`:

- `glbx-mdp3-20260622.mbp-10.dbn.zst` (~619 MB), `glbx-mdp3-20260623.mbp-10.dbn.zst` (~276 MB)
- Symbol `NQ.FUT` (parent → all NQ outright contracts), `stype_out=instrument_id`, `pretty_px=false`, `pretty_ts=false`.

Two gaps block backtesting today:

1. The JSONL fixture reader (`SessionFixtureReader`) understands only `quote` and `trade` — **no depth/book events**. The golden tests hide this by pre-seeding a static book. MBP-10's value is the live 10-level depth that absorption reads, so the fixture format must carry depth.
2. There is no runnable replay path; replay exists only inside test harnesses.

This design is the V1 "research platform → replay" slice. **Replay parity is mandatory**: the replay must run the *same* `SignalEngine` as live, driven by historical event timestamps, never wall-clock.

## 2. Decisions (from brainstorming)

- **Levels:** user provides **real** NQ GEX/options levels for 2026-06-22/23 (price + type). Without levels near price the engine emits nothing.
- **Run mode:** standalone console replay runner (no web). Fast, scriptable, ideal for iteration.
- **Output:** per-signal rows **with auto-computed outcomes** + a session summary. (Outcomes are computed by a new `OutcomeEvaluator` in the runner from the post-signal trade path — the engine's `OutcomeTracker` only stores book snapshots, not MFE/MAE/target hits.)

## 3. Pipeline

```
glbx-mdp3-*.mbp-10.dbn.zst
   │  (1) tools/backtest/dbn_to_fixture.py   [python + databento]
   ▼
fixtures/nq-<date>.jsonl   +   config/nq-levels.json (user-provided)
   │  (2) SignalBot.Replay  (console)   — real SignalEngine, event-time clock
   ▼
reports/nq-<date>.signals.csv   +   reports/nq-<date>.summary.json
```

## 4. Component: DBN → JSONL converter (`tools/backtest/dbn_to_fixture.py`)

Python + the official `databento` package (reads DBN natively, handles versioning + fixed-point scaling). Rejected alternatives: hand-rolled C# DBN parser (fragile, no official .NET reader); `dbn` CLI → CSV → JSONL (extra indirection). Python is off the hot path and does not touch the bot's stack.

**Front-month selection:** the parent feed contains many instrument_ids. Pass 1 tallies trade volume (sum of trade sizes) per `instrument_id`; choose the max = front month. Print the chosen `instrument_id` and its mapped raw symbol (from DBN metadata mappings, if present) so the user can confirm. Two sequential passes over the file (read is fast; ~minutes).

**Book reconstruction (snapshot-once, diff-after):** each MBP-10 record carries the full top-10 book *after* the event in `levels[0..9]`. The converter:
- emits **one `snapshot`** from the first record's `levels[]` (and again on any `action == 'R'` book reset);
- for each subsequent record, **diffs `levels[]` against the previously emitted book** and emits `level2` `Add`/`Update`/`Delete` only for changed price levels;
- emits a `trade` for `action == 'T'` records.

Rationale: the engine **clears its rolling absorption windows on every `SnapshotEvent`** (reconnect semantics). Frequent snapshots would wipe absorption state each tick; incremental diffs keep the book accurate without resetting state and keep the fixture compact. Reading `levels[]` directly (rather than replaying A/M/C actions) is robust and order-independent.

**Field mapping:**
- price: raw int / 1e9 → decimal (e.g. `21050.25`).
- `feedTimeUtc` = `ts_event` (ns → ISO-8601 UTC); `recvTimeUtc` = `ts_recv`; `sequence` = record `sequence`.
- trade aggressor: Databento `side` `'B'` → `Buy`, `'A'` → `Sell`, else `Unknown`. **Verification point:** a converter test cross-checks aggressor against the tick rule (trade vs prevailing mid) on a small slice to confirm polarity before trusting the full run.
- `trade.bestBid/bestAsk` = `levels[0]` bid/ask px at the trade.

**Options:** `--instrument-id <id>` (skip auto-pick), `--start/--end <UTC ISO>` (slice a window, e.g. RTH, for fast iteration; default = whole file), `--out <path>`.

## 5. Component: fixture format extension (`SessionFixtureReader`)

Additive — no model changes. New `kind` values mapping 1:1 to existing records:

```jsonc
// snapshot → SnapshotEvent
{"kind":"snapshot","symbol":"NQ","feedTimeUtc":"...","recvTimeUtc":"...","sequence":1,
 "bids":[{"price":21050.00,"size":12}, ...], "asks":[{"price":21050.25,"size":9}, ...]}

// level2 → Level2Event
{"kind":"level2","symbol":"NQ","feedTimeUtc":"...","recvTimeUtc":"...","sequence":2,
 "side":"Bid","action":"Update","price":21050.00,"size":15}

// trade → TradeEvent (unchanged)
{"kind":"trade","symbol":"NQ","feedTimeUtc":"...","recvTimeUtc":"...","sequence":3,
 "price":21050.25,"size":4,"aggressor":"Buy","bestBid":21050.00,"bestAsk":21050.25}
```

`side` parses to `DepthSide`, `action` to `DepthAction`. Unknown kinds still throw (fixtures stay honest). Covered by a round-trip unit test.

## 6. Component: replay runner (`SignalBot.Replay`)

New console project reusing the real engine wiring (same `SignalEngine`, `OrderBook`, `AbsorptionEngine`, scorer, gates, `OutcomeTracker` — parity intact). It:

- seeds `EventDrivenClock` to the session's first event time and loads NQ levels with `ValidFromUtc ≤ session start` (avoids the live app's "advance clock to now" startup hack, which would make historical events look stale);
- **streams** the fixture line-by-line (`File.ReadLines`) rather than loading all into memory — a session is millions of events; book + rolling windows are bounded;
- drives every event through `ProcessingLoop` → `SignalEngine`;
- captures emitted signals from `SignalEngine.EmittedForTest`;
- runs a new **`OutcomeEvaluator`** that, for each emitted signal, walks the subsequent trade prices over a horizon (default 5 min event-time) and computes MFE/MAE in ticks and whether Target1/Target2/Invalidation hit first (using the signal's `EntryReference`/`Target1`/`Target2`/`Invalidation`/`Direction`). The engine's `OutcomeTracker` (book snapshots only) is **not** used for this.
- adds an **NQ `InstrumentConfig`** (TickSize 0.25, MaxDistanceTicks configurable; the engine already defines NQ absorption thresholds: min aggressive volume 200, large-trade 25).

**Args:** `--fixture <path> --levels <path> --symbol NQ --out <dir>` (+ optional threshold overrides for tuning).

## 7. User-provided levels file (`config/nq-levels.json`)

Same shape as `manual-levels.json`:

```json
{
  "date": "2026-06-22",
  "levels": [
    { "source_symbol": "NDX", "trade_symbol": "NQ", "level": 21500.00,
      "type": "CALL_WALL", "bias": "RESISTANCE", "strength": 8, "notes": "" }
  ]
}
```

Bias ∈ {RESISTANCE, SUPPORT, MAGNET}; type is free text (CALL_WALL/PUT_WALL/HVL/...). One file per session (or a combined file keyed by date).

## 8. Outputs

- `reports/nq-<date>.signals.csv` — one row/signal: timestamp, level price/type/bias, direction, final score + sub-scores (strength/absorption/liquidity/context), key features (agg buy/sell vol 5s, depth near, book imbalance, distance ticks), and outcome (MFE/MAE ticks, target1/target2/invalidation hit, realized R).
- `reports/nq-<date>.summary.json` — signal count, win rate, avg MFE/MAE, breakdown by level.

## 9. Testing

- **Fixture round-trip** unit test: serialize→parse `snapshot`/`level2`/`trade` lines, assert equal events.
- **Runner golden test**: a tiny hand-authored fixture reproducing the known buyers-not-rewarded SHORT end-to-end through the runner (mirrors `ScriptedScenarioFiresTests`).
- **Converter checks**: book-diff sanity on a small slice (reconstructed book == `levels[]`); aggressor polarity vs tick rule on a sample.

## 10. Out of scope (this slice)

Parameter sweeps/optimization; app `Source=replay` UI; multi-contract handling (front month only); analytics dashboards; QuantData/MBO. These are later V1 increments.

## 11. Risks / open items

- **Aggressor polarity**: must be verified against the data before trusting outcomes (see §4 verification point).
- **Levels are the gate**: zero signals is an expected result if no level sits near where absorption occurs — not a bug. The summary will report "levels active near price" vs "signals" so an empty run is interpretable.
- **Converter runtime/output size**: full-day MBP-10 is large; the `--start/--end` slice keeps iteration fast.
