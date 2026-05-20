# V0 0.7 — Latency & Operability Acceptance Checklist

> Manual acceptance for the two `09 §4` criteria that cannot be asserted in CI:
> **§4.5 latency (≤ 1 s)** and **§4.7 operability**. Run on the target Windows
> trading machine against the build whose version is logged at startup (Task 12).
> Mark each ✅/❌; any ❌ blocks V0 sign-off.

## Latency — the 1-second bar (09 §4.5)

1. Launch the release `SignalBot.App.exe`; confirm the startup log line shows
   **version + config hash** (Task 12) and migrations applied. ✅/❌
2. With `MarketData:Source = "fake"`, load the scripted **buyers-not-rewarded**
   scenario near a configured level (manual guide B.3). ✅/❌
3. Using a stopwatch / screen recording, measure from the **triggering absorption
   event** (last trade of the burst, visible in the log/diagnostics) to:
   - desktop **alert** + **sound** firing,
   - the **journal row** appearing (Journal page refresh / DB row),
   - the **dashboard card** rendering on the Live page.
   All three within **~1 second**. ✅/❌  *(09 §4.5 / manual guide E.1)*
4. Repeat once on the **live (DTC)** path during market hours, or by replaying a
   known absorption into the live path. Within ~1 s. ✅/❌
5. Confirm desktop notification + sound fire with the browser tab **backgrounded**
   (Alerts module, not the browser). ✅/❌  *(manual guide E.2)*

## Operability — runbook legibility (09 §4.7)

6. Follow `06 §5` **pre-session** start-to-finish: SC up + DTC on → today's
   levels in `config/manual-levels.json` (or Levels page) → launch → dashboard
   shows **Connected**, ES/NQ BBO ticking, levels listed, `events_per_sec > 0`. ✅/❌
7. Diagnostics page shows counters moving: `feed.events_per_sec`,
   `signals.emitted_total`, `signals.suppressed_total` (by reason),
   `channel.*.depth`. ✅/❌  *(06 §3)*
8. Trip a degradation (pause SC data) → **health banner** changes (Stale),
   `signals.suppressed_total` increments, log shows the transition at `Warning`. ✅/❌
9. `GET /health` returns `200` when Connected + journal healthy; `503` when not.
   ✅/❌  *(06 §3)*
10. Post-session: tag/grade a signal (writes `signal_outcomes`/`signal_tags`);
    Ctrl-C → graceful shutdown, WAL checkpoint, clean log tail. ✅/❌  *(06 §5)*

## Backup & restore drill (06 §5 / 06 §7)

11. On start, a timestamped DB copy appears in `data/backups/`. ✅/❌
12. Restore drill: stop app → replace `data/signals.db` with a backup (remove
    stale `-wal`/`-shm`) → restart → prior signals load in the Journal, no
    migration error. ✅/❌  *(06 §7)*

**Sign-off:** all ✅ → §4.5 latency and §4.7 operability met. Record date, build
version (from the startup banner), and the machine used.

---

## Final acceptance — manual guide → 09 §4 mapping

Walk `docs/manual_testing_guide.md` end-to-end; each step maps to a `09 §4`
criterion and to the automated gate that also covers it. All ✅ → **V0 done**.

| Manual guide step | 09 §4 criterion | Automated gate (CI) backing it |
|-------------------|-----------------|--------------------------------|
| A.1 build green + analyzer ran | §4.4 Safety | CI step 1 build (warnings-as-errors + banned-symbols analyzer, 0.1) |
| A.2 `dotnet test` incl. determinism/causality/safety | §4.2/§4.3/§4.4 | CI steps 6,7,8 (determinism, causality, safety) |
| A.3 dashboard builds | §4.7 Operability | frontend job: `tsc --noEmit` + `vite build` |
| B.3 buyers-NR → SHORT card, "Manual confirmation required." | §4.1 Correctness | golden replay (buyers-NR) + `AlertFormatter` test (0.6) |
| B.4 rewarded → no signal | §4.1 Correctness | golden replay (rewarded→no-signal) |
| B.5 cooldown holds / cap suppresses | §4.6 Reliability | `DuplicateSpamTests` (Task 4) |
| B.6 grade + tag persists | §4.7 Operability | integration: `signal_outcomes`/`signal_tags` write (0.6) |
| B.7 diagnostics counters move | §4.7 Operability | (manual) + `06 §3` counters |
| C.1 same fixture twice = identical | §4.2 Determinism | determinism test, same + cross-process (Task 10 step 6) |
| D.2 live DTC BBO + depth tick | §4.1 Correctness | (live, manual) + golden replay shape |
| D.4 proximity early-out (quiet away from levels) | §4.1 Correctness | golden replay (chop/no-level → zero signals) |
| E.1 alert+journal+card ≤ 1 s | §4.5 Latency | **manual only** — runbook §Latency above |
| E.2 desktop alert with tab backgrounded | §4.5 Latency | (manual) Alerts module |
| F.1 bounce SC → reconnect, no phantom signal | §4.6 Reliability | `SierraRestartTests` (Task 8) + `FeedDisconnectTests` (Task 3) |
| F.2 corrupt levels file → no crash, reloads | §4.6 Reliability | `InvalidLevelsFileTests` (Task 2) |
| F.3 staleness → suppress + counted | §4.6 Reliability | `FeedDisconnectTests` (Task 3, suppression) + `06 §2` |
| G.1 no order/execute button or endpoint | §4.4 Safety | `RouteTableTests` (Task 9) |
| G.2 every alert ends "Manual confirmation required." | §4.4 Safety | `AlertFormatter` test (0.6) + analyzer |
| H.1 graceful shutdown, WAL checkpoint | §4.7 Operability | (manual) + `02 §5` shutdown order |
| H.2 backup-on-start, prior signals load | §4.7 Reliability/Operability | runbook §Backup drill (Task 11 steps 11–12) |

### Coverage of the bad/out-of-order timestamp + no-BBO failure modes (07 §8)

These `07 §8` rows have no dedicated manual step; they are guaranteed by the
automated suite: `OutOfOrderTimestampTests` (Task 6) and `NoBboTests` (Task 7).

### V0 sign-off

- [ ] §4.1 Correctness — golden replay suite green (buyers-NR, sellers-NR,
      rewarded→no-signal, chop→zero, degraded→suppression).
- [ ] §4.2 Determinism — determinism test green (same + cross-process).
- [ ] §4.3 Causality — causality test green.
- [ ] §4.4 Safety — analyzer + `DependencyRuleTests` + `RouteTableTests` green;
      manual guide G all ✅.
- [ ] §4.5 Latency — runbook §Latency all ✅ (≤ 1 s on target machine).
- [ ] §4.6 Reliability — `SierraRestartTests`, `FeedDisconnectTests`,
      `InvalidLevelsFileTests`, `StaleLevelTests`, `DuplicateSpamTests`,
      `OutOfOrderTimestampTests`, `NoBboTests` green; manual guide F all ✅.
- [ ] §4.7 Operability — runbook §Operability all ✅; manual guide A.3,B.6,B.7,H ✅.

**When every box above is ✅, V0 is "done" per 09 §4.** Record date, build version
(startup banner), and machine.
