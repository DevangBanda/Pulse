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
