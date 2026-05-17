# Learnings

A running log of mistakes found during code review. **Read this before starting any task** so past mistakes are not repeated.

Each entry should be short: the type of mistake, where it tends to happen, and how to avoid it.

## Format

```
### YYYY-MM-DD — <short title>
- **Type:** <category, e.g. concurrency, hot-path blocking, abstraction leak, test gap>
- **What went wrong:** one or two sentences.
- **How to avoid:** the rule to apply next time.
```

## Entries

<!-- Add new entries below this line, newest first. -->

### 2026-06-28 — Rolling trade windows not cleared on SnapshotEvent (phantom signal across restart gap)
- **Type:** stateful window leak, reconnect correctness
- **What went wrong:** `AbsorptionEngine` holds shared `_w5`/`_w30` rolling windows whose only expiry path is inside `Add(TradeEvent)`. A `SnapshotEvent` (book rebuild after reconnect) applied the book but left the windows intact. With a gap shorter than the window duration, pre-gap trades remained in `_w5` and combined with post-reconnect trades — producing a phantom signal that crossed the absorption threshold even though neither half was sufficient alone.
- **How to avoid:** Any shared mutable window must be explicitly cleared when the source of truth resets. A `SnapshotEvent` always means "book rebuilt from scratch" — all derivative state (rolling windows, displacement tracker reference, baseline resting size) must be discarded at that point. Add a `Clear()` method to stateful windows and call it in the snapshot case.

### 2026-06-28 — Single shared OrderBook/AbsorptionEngine across multiple symbols
- **Type:** abstraction leak, latent multi-symbol correctness bug
- **What went wrong:** `SignalEngine` holds one `OrderBook` and one `AbsorptionEngine` singleton, but `OnEvent` applies every symbol's events to them. With ES+NQ both configured (the App registers all instruments), an NQ depth update mutates the same book the ES health-gate/spread check and `BuildSnapshotJson` read. Benign only because the default config is ES-only.
- **How to avoid:** Per-symbol engine state (book, rolling windows, BBO) must be keyed by symbol — exactly as the DTC adapter already keys `_depthBySymbolId`. Mirror that pattern in the engine before enabling a second symbol.

### 2026-06-28 — Defined health state that no code path can ever produce
- **Type:** dead code, observability gap
- **What went wrong:** `FeedHealthTracker.CheckStaleness()` (the `Stale` transition + "suppress signals" per spec) is never invoked — no timer, no per-frame call. Trades and depth updates also never call `OnData`, so only BBO quotes drive health. The documented staleness suppression silently cannot fire.
- **How to avoid:** Every state in a state machine needs a producing call site AND a test that reaches it through the real driver (not just a direct unit call on the method). If a transition method has no caller, it is unimplemented, not done.

### 2026-06-28 — Stub and real engine diverge on level type handling
- **Type:** abstraction divergence, silent dead feature
- **What went wrong:** `AbsorptionEngineStub` mapped `Magnet` bias to both Buyers/Sellers setups. The real `AbsorptionEngine` only fires on `Resistance`/`Support` biases, silently dropping Magnet signals when the stub is replaced.
- **How to avoid:** When replacing a stub with the real implementation, explicitly test every level-bias case the stub advertised. A spec parity test (stub output == real output for same inputs) prevents silent divergence.

### 2026-06-28 — ParseBias silently swallows unknown values as a live bias
- **Type:** silent misconfiguration, ambiguous default
- **What went wrong:** `ManualJsonLevelProvider.ParseBias` returns `Magnet` for any unrecognized string, including typos. Since Magnet is a real (live) bias, bad config produces a signal-dead level with no error.
- **How to avoid:** Throw or log a warning on unrecognized enum values in config parsers. Never default to a valid enum member that is semantically meaningful — use a `None`/unknown sentinel and handle it explicitly.

### 2026-06-28 — Journal insert has no round-trip test against real SQLite schema
- **Type:** test gap, integration coverage
- **What went wrong:** `SignalRepository.InsertAsync` was implemented against an assumed schema but the integration tests use a fake in-memory repo. A double-cast on price and string timestamps could silently fail schema validation or produce misread values at query time.
- **How to avoid:** At least one integration test must insert and read back a real row against the actual SQLite schema, not a stub. Fake repos validate control flow only — they do not validate data fidelity.

### 2026-06-28 — Level IDs non-deterministic in fixture replays
- **Type:** test determinism, fixture design
- **What went wrong:** `ManualJsonLevelProvider.LoadAsync` calls `Guid.NewGuid()` for each level when the source JSON has no `id` field. Golden tests comparing two replays must exclude `LevelId` from field-equality checks.
- **How to avoid:** Either include stable `id` fields in fixture JSON, or derive the Guid from a hash of (symbol, level, type) so it is content-addressable and replay-stable.

### 2026-06-28 — Alert text duplicated instead of single-sourced on TradingSignal
- **Type:** single source of truth violation
- **What went wrong:** `LogOnlyAlertSink` and `SignalRepository` each built the alert text format string independently. If formatting changes, the two copies drift.
- **How to avoid:** Alert text (and any other derived display string) belongs as a property on the model (`TradingSignal.AlertText`), set once in `SignalEngine`, consumed everywhere else.
