# 06 — Observability & Ops Runbook

> Scope: `SignalBot.Alerts`, health, logging, metrics, and the day-to-day
> operating procedure. Makes "production-ready and reliable" concrete for a
> single-user local tool.

---

## 1. Logging (Serilog)

- **Structured logging** via Serilog. Sinks: colored **console** + **rolling
  file** (`logs/signalbot-YYYYMMDD.log`, daily, retain N days). Optional JSON
  file sink for machine parsing.
- **Levels:** `Information` for lifecycle/signals, `Warning` for degradation/
  drops/reconnects, `Error` for failures, `Debug`/`Verbose` for the hot path
  (off by default — never log per-tick at Information).
- **Correlation:** every signal gets its `SignalId` attached; related log lines
  (proximity → absorption → score → emit → persist → alert) carry it.
- **What NOT to do:** no logging inside the processing hot path at
  Information/above (would couple I/O to logic). Hot-path diagnostics use
  counters (§3), not log lines.

Key log events: app start/version/config hash · migrations applied · feed
logon/subscribe · `FeedHealthState` transitions · each emitted signal (one line
summary) · channel drops/overload · reconnects · graceful shutdown.

---

## 2. Health model

`FeedHealthState { Connected, Degraded, Stale, Disconnected }` (from
[01-marketdata-dtc-spec.md](01-marketdata-dtc-spec.md) §7). The health module
consumes `FeedStatusEvent`s and the sanctioned real-time staleness check.

**Signal-suppression matrix** — the engine queries health before emitting:

| State | Emit signals? | Record market state? | Alert user of state? |
|-------|---------------|----------------------|----------------------|
| Connected | yes | yes | — |
| Degraded (symbol) | no (that symbol) | yes | banner in dashboard |
| Stale | no | yes | banner + sound once |
| Disconnected | no | n/a | banner + sound, reconnecting… |

Suppression is **fail-safe**: when in doubt, do not emit. A suppressed
would-be-signal is logged + counted so you know what you missed.

---

## 3. Metrics / counters

Lightweight in-process counters. The dashboard reads them via `/api/metrics` and
`/api/health` ([08](08-dashboard-spec.md) §5); the host also exposes bare
`/metrics` and `/health` aliases (no `/api` prefix) for an external supervisor or
liveness probe:

```text
feed.events_per_sec            (gauge, per symbol)
feed.recv_latency_ms           (p50/p99, RecvTime - FeedTime)
processing.latency_ms          (p50/p99, per-event processing time)
channel.input.depth            (gauge) / channel.input.overload_total
channel.alert.dropped_total / channel.ws.dropped_total
journal.write_latency_ms / journal.queue_depth
signals.emitted_total          (by symbol/direction)
signals.suppressed_total       (by reason: cooldown, cap, health, below_gate)
feed.reconnects_total / feed.state (enum)
```

`/health` returns `200` when `Connected` and journal healthy; `503` otherwise —
useful if later wrapped by a supervisor/tray app.

---

## 4. Alerts module (sink only)

`SignalBot.Alerts` consumes the alert channel and fans out — it has **no handle
to anything that could route an order** ([ADR-0006](adr/0006-no-execution-boundary.md)).

Sinks (config-toggled, mirrors `Plan_Overview.md`): desktop notification, sound,
dashboard card. Telegram/Discord are stubs (off) for now. Each sink failure is
isolated (one failing sink never blocks others or the engine). Alert text always
ends "Manual confirmation required." (see [04](04-signal-engine-and-scoring.md) §7).

---

## 5. Operating procedure (daily)

**Pre-session**
1. Start Sierra Chart; confirm ES/NQ data + DTC server enabled (port matches
   config).
2. Update `config/manual-levels.json` with today's GEX levels (or via dashboard).
3. Launch SignalBot (`SignalBot.App.exe`). Open `http://localhost:<port>`.
4. Verify: dashboard shows `Connected`, ES/NQ BBO ticking, levels listed,
   `events_per_sec > 0`.

**During session**
- Watch the signal feed; act manually. Heed the health banner — signals are
  suppressed when degraded/stale by design.

**Post-session**
- Tag/grade signals in the dashboard (feeds V1 analytics).
- Confirm graceful shutdown (Ctrl-C / window close); check log tail for errors.

---

## 6. Failure playbook

| Symptom | Likely cause | Action |
|---------|--------------|--------|
| Banner `Disconnected`, reconnecting | Sierra Chart closed / DTC off / port | start SC, enable DTC server, check port; app auto-reconnects |
| `Stale` during active market | feed throttled / SC not receiving | check SC data connection; restart SC; app resumes on data |
| `Degraded`, crossed/zero spread | bad/illiquid book moment or feed glitch | usually transient; if persistent, check SC depth subscription |
| `INPUT_OVERLOAD` warnings | processing can't keep up | check CPU; profile hot path; reduce depth_levels; report perf bug |
| No signals all day | thresholds too high / levels stale/expired | review `signal-thresholds.json`, level `valid_until`, `min_final_score` |
| `journal.queue_depth` climbing | disk slow / DB locked | check disk; ensure single writer; inspect WAL size |
| App won't start: migration error | DB newer than app / corrupt | restore from `data/backups/`; check version |

---

## 7. Backup & recovery

- Timestamped DB copy to `data/backups/` on start (retention configurable).
- To restore: stop app, replace `data/signals.db` with a backup (remove stale
  `-wal`/`-shm`), restart. Steps also in [05](05-storage-and-migrations.md) §6.
- Config and `manual-levels.json` are plain files — keep them in version control
  or a synced folder.

> **0.6 implementation note — restore steps (concrete):**
> 1. Stop SignalBot (Ctrl-C / close window); wait for "graceful shutdown" in the log.
> 2. Delete `data/signals.db-wal` and `data/signals.db-shm` if present.
> 3. Copy the chosen `data/backups/signals-YYYYMMDD-HHmmss.db` over `data/signals.db`.
> 4. Restart SignalBot; confirm migrations report "no unapplied versions".
> Backups are written on every start; retention is `Backup:RetentionCount` in appsettings.

---

## 8. Privacy / security posture

Local-only; no outbound network except the Sierra Chart localhost socket. No
credentials beyond DTC logon (kept in `appsettings` / user secrets, not
committed). No PII. No execution surface ([ADR-0006](adr/0006-no-execution-boundary.md)).
