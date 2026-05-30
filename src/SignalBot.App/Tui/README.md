# TUI — terminal live-monitoring view

A read-only, in-terminal monitor for the live signal bot: order-book depth ladder,
Time & Sales, best bid/offer, feed health, and fired signal alerts. Enabled with
`SignalBot:Tui:Enabled=true`; off by default (headless + web behavior unchanged).

## How it fits

- **Book/trades/BBO** — `ProcessingLoop` feeds each event to `UiSnapshotPublisher`, which
  updates a display-only `UiStateAggregator` (its own `OrderBook`) and writes a throttled
  `UiSnapshot` to a latest-wins channel. The engine's authoritative state is never touched.
- **Signals** — `TuiAlertSink` (an `IAlertSink`) captures fired signals into `SignalFeed`.
- **Render** — `TuiHostedService` redraws via the pure `TuiRenderer` (Spectre.Console) on a
  `PeriodicTimer`; a non-interactive stdout disables the TUI automatically.

Design spec: `docs/superpowers/specs/2026-07-08-tui-monitoring-design.md`.

## Run it

```
dotnet run --project src/SignalBot.App -- --SignalBot:Tui:Enabled=true --SignalBot:MarketData:Source=fake
```
