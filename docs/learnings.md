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
