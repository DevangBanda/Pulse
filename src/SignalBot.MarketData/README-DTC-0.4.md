# DTC Adapter (Milestone 0.4) — operator notes

Pinned wire format: see `docs/01-marketdata-dtc-spec.md` Appendix A.
Constants live in `src/SignalBot.MarketData/Dtc/` (DtcMessageType, DtcEnums,
DtcConstants, DtcLayout). This adapter is market-data only — it never sends a
DTC order/trading message (ADR-0006; enforced by DtcNoTradingMessageTests).

## Manual live verification (the 0.4 EXIT criteria — needs a running Sierra Chart)

Follow `docs/06-observability-and-ops-runbook.md` §5 "Pre-session", then:

1. In Sierra Chart: Global Settings >> Sierra Chart Server Settings →
   Enable DTC Protocol Server; confirm Listening Port matches
   `appsettings.json` MarketData:Port; Encoding = Binary (or Automatic);
   Allow Trading = OFF (we never trade); confirm ES and NQ have live data.
2. Set `appsettings.json` MarketData:Source = "dtc".
3. Launch: `dotnet run --project src/SignalBot.App`. Open `http://localhost:<port>`.
4. VERIFY (06 §5 step 4):
   - [ ] Health banner shows **Connected**.
   - [ ] ES BBO and NQ BBO are **ticking** (bid/ask updating).
   - [ ] `GET /api/metrics` shows `feed.events_per_sec > 0` for ES and NQ.
   - [ ] Depth books populate to the configured `DepthLevels`.
   - [ ] Trades classify (Buy/Sell counts both moving; few Unknown).
5. RECONNECT test (06 §6 row 1 — "Disconnected, reconnecting"):
   - [ ] In Sierra Chart, disable the DTC Protocol Server (or close SC).
   - [ ] Banner flips to **Disconnected**; logs show reconnect attempts with
         growing backoff (1s, 2s, 4s … cap 30s).
   - [ ] Re-enable the DTC server / restart SC.
   - [ ] Adapter reconnects automatically, books **rebuild from fresh
         snapshots**, banner returns to **Connected** (log: "Reconnected").
   - [ ] No phantom/duplicate signals were emitted across the gap
         (acceptance §6: "no phantom signals across the gap").
6. DEGRADED test (optional, 06 §6 row 3): during an illiquid moment confirm a
   crossed/wide book briefly shows **Degraded** and signals are suppressed.

Record the observed heartbeat cadence and depth granularity back into
`docs/01` Appendix A if they differ from what was pinned in Task 1.
