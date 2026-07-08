<div align="center">

```
███████╗██╗ ██████╗ ███╗   ██╗ █████╗ ██╗      ██████╗  ██████╗ ████████╗
██╔════╝██║██╔════╝ ████╗  ██║██╔══██╗██║      ██╔══██╗██╔═══██╗╚══██╔══╝
███████╗██║██║  ███╗██╔██╗ ██║███████║██║      ██████╔╝██║   ██║   ██║   
╚════██║██║██║   ██║██║╚██╗██║██╔══██║██║      ██╔══██╗██║   ██║   ██║   
███████║██║╚██████╔╝██║ ╚████║██║  ██║███████╗ ██████╔╝╚██████╔╝   ██║   
╚══════╝╚═╝ ╚═════╝ ╚═╝  ╚═══╝╚═╝  ╚═╝╚══════╝ ╚═════╝  ╚═════╝   ╚═╝   
```

### **Local-First Futures Signal Assistant for ES / NQ**
*GEX Levels · Level 2 DOM · Absorption Detection · Manual Alerts Only*

---

[![.NET](https://img.shields.io/badge/.NET-8-512bd4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![C#](https://img.shields.io/badge/C%23-Backend-239120?style=for-the-badge&logo=csharp&logoColor=white)](https://learn.microsoft.com/dotnet/csharp/)
[![React](https://img.shields.io/badge/React_+_Vite-Dashboard-61dafb?style=for-the-badge&logo=react&logoColor=black)](https://reactjs.org/)
[![SQLite](https://img.shields.io/badge/SQLite-Journal-003b57?style=for-the-badge&logo=sqlite&logoColor=white)](https://sqlite.org/)
[![Platform](https://img.shields.io/badge/Platform-Windows-0078d4?style=for-the-badge&logo=windows&logoColor=white)]()
[![Status](https://img.shields.io/badge/Version-0--MVP-f59e0b?style=for-the-badge)]()

</div>

---

## Overview

**SignalBot** watches Level 2 / DOM and Time & Sales near manually entered GEX and options levels to detect **absorption** — aggressive traders attacking a price level without being rewarded. When the pattern triggers, the bot fires an advisory alert and journals the event for later analysis.

> **This is a signal bot, not a trading bot.** It never places, routes, or automates any order. Every trade decision is yours.

### The Trading Thesis

```
Manual GEX / options level  →  price approaches the zone
Aggressive traders attack   →  price does not reward them
L2 liquidity holds          →  absorption confirmed
Bot fires advisory alert    →  trader decides whether to act
```

The goal is to **prove the edge exists** before committing to expensive data feeds (QuantData, MBO / L3 order-by-order).

---

## ✅ What's Built

| | Capability | Implementation |
|---|---|---|
| ✅ | **Manual Levels** | JSON-configured GEX / options levels via `config/manual-levels.json` |
| ✅ | **Market Data Adapter** | Abstracted `IMarketDataAdapter` — fake, DTC-live, or replay, fully interchangeable |
| ✅ | **Order Book / DOM** | Real-time bid/ask ladder with top-of-book BBO tracking |
| ✅ | **Time & Sales** | Trade print stream with aggressor classification (buyer / seller) |
| ✅ | **Absorption Detection** | Buyers-not-rewarded / sellers-not-rewarded logic near key levels |
| ✅ | **Signal Scoring** | Weighted score across absorption pressure, level proximity, and volume |
| ✅ | **Local Alerts** | Advisory-only alert text — score, level, and "manual confirmation required" |
| ✅ | **SQLite Journal** | Every signal persisted with full metadata for post-session review |
| ✅ | **TUI Dashboard** | Spectre.Console live terminal — book ladder, T&S feed, signal log |
| ✅ | **Fake Feed** | Scripted market data for offline testing without a live connection |

## 🔜 Roadmap

| | Planned Feature |
|---|---|
| 🔜 | **DTC Live Adapter** — Sierra Chart / Rithmic real-time L2 feed |
| 🔜 | **Replay Mode** — re-run journaled sessions through the same signal engine (V1) |
| 🔜 | **React Dashboard** — browser-based DOM ladder, T&S panel, signal history (V1) |
| 🔜 | **Parameter Tuning** — forward-test analytics, score threshold sweeps (V1) |
| 🔜 | **Parquet Recording** — tick-level recording for research notebooks (V1) |

---

## 🏗️ Architecture

```
┌──────────────────────────────────────────────────────────────────────────────┐
│                             SIGNAL PIPELINE                                  │
│                                                                              │
│  ┌─────────────────────┐          ┌───────────────────────────────────────┐  │
│  │   LEVEL PROVIDER    │          │          MARKET DATA ADAPTER          │  │
│  │                     │          │                                       │  │
│  │  ManualJsonLevel    │          │  FakeMarketDataAdapter   (offline)    │  │
│  │  Provider           │          │  DtcMarketDataAdapter    (live)       │  │
│  │                     │          │  ReplayAdapter           (V1)         │  │
│  │  config/            │          │                                       │  │
│  │  manual-levels.json │          │  Emits → OrderBookEvent               │  │
│  │                     │          │           TradeEvent                  │  │
│  └──────────┬──────────┘          └─────────────────┬─────────────────────┘  │
│             │                                       │                        │
│             └───────────────────┬───────────────────┘                        │
│                                 ▼                                            │
│                    ┌────────────────────────┐                                │
│                    │     PROCESSING LOOP    │  ← hot path, never blocked     │
│                    │                        │                                │
│                    │  OrderBook             │                                │
│                    │  AbsorptionDetector    │                                │
│                    │  SignalEngine          │ ──── score + metadata ────►   │
│                    └───────────┬────────────┘                               │
│                                │                                            │
│           ┌────────────────────┼─────────────────────┐                     │
│           ▼                    ▼                      ▼                     │
│  ┌──────────────────┐  ┌──────────────┐  ┌───────────────────────────┐     │
│  │     ALERTS       │  │   JOURNAL    │  │       TUI DISPLAY         │     │
│  │                  │  │              │  │                           │     │
│  │  Advisory text   │  │  SQLite DB   │  │  Spectre.Console          │     │
│  │  to console      │  │  signal log  │  │  Book ladder · T&S feed   │     │
│  │                  │  │  + metadata  │  │  BBO · Signal panel       │     │
│  └──────────────────┘  └──────────────┘  └───────────────────────────┘     │
└──────────────────────────────────────────────────────────────────────────────┘
```

**Core invariants:**
- The hot path (market data → engine) **never blocks** on UI, database, or file I/O
- `SignalEngine` depends only on normalized domain events — never on JSON formats or feed specifics
- Replay drives the **same** `SignalEngine` as live, using **historical timestamps**, never `DateTime.Now`

---

## 🧩 Modules

| Module | Responsibility |
|---|---|
| **SignalBot.Core** | Domain types: `OptionsLevel`, `AbsorptionEvent`, `TradingSignal`, `MarketDataEvent`, `Px` tick value |
| **SignalBot.Levels** | `ILevelProvider` abstraction + `ManualJsonLevelProvider` |
| **SignalBot.MarketData** | `IMarketDataAdapter` abstraction, `FakeMarketDataAdapter`, DTC adapter stub |
| **SignalBot.Absorption** | Absorption window tracking, buyers/sellers-not-rewarded logic |
| **SignalBot.Matching** | Trade aggressor classification and order matching helpers |
| **SignalBot.Signals** | `SignalEngine` — scores absorption events against active levels |
| **SignalBot.Alerts** | Formats and emits advisory alert text (no order routing whatsoever) |
| **SignalBot.Journal** | SQLite persistence via Dapper + schema migration runner |
| **SignalBot.Replay** | Session replay driver — feeds journaled events into `SignalEngine` |
| **SignalBot.App** | Host, DI composition root, processing loop, TUI hosted service |

---

## 🖥️ TUI Dashboard

A terminal-native live dashboard built with **Spectre.Console**. Active when running in a real terminal; silently disabled in CI or non-interactive shells.

```
┌─ Order Book — NQ ──────────────────┐  ┌─ Time & Sales ─────────────────────┐
│             Ask                    │  │  09:31:04  19820.50   12   BUY  ▲  │
│  19823.00    48  ████████          │  │  09:31:04  19820.25    8   SELL ▼  │
│  19822.75    31  █████             │  │  09:31:05  19820.50   22   BUY  ▲  │
│  19822.50    19  ███               │  │  09:31:05  19820.50   14   BUY  ▲  │
│ ─── BBO: 19822.25 × 19822.50 ─────│  │  09:31:06  19820.25    6   SELL ▼  │
│  19822.25    62  ██████████  ◄ bid │  │  09:31:07  19820.00   31   SELL ▼  │
│  19822.00    44  ███████           │  └────────────────────────────────────┘
│  19821.75    28  █████             │
│  19821.50    11  ██                │  ┌─ Signals ──────────────────────────┐
│             Bid                    │  │  09:31:07  NQ  LONG WATCH          │
└────────────────────────────────────┘  │  Level : 19820.00  Score : 8.4     │
                                        │  Manual confirmation required       │
                                        └────────────────────────────────────┘
```

---

## 🚀 Quick Start

**Prerequisites:**
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- A DTC-compatible data feed (Sierra Chart, Rithmic) — **or** run offline with the built-in fake feed

```bash
# 1. Clone
git clone <repo-url>
cd signalbot

# 2. Configure your levels (see Configuration below)
#    Edit config/manual-levels.json

# 3a. Run with fake feed — no live connection needed
dotnet run --project src/SignalBot.App -- --fake

# 3b. Run with live DTC feed
dotnet run --project src/SignalBot.App
```

---

## ⚙️ Configuration

### Levels — `config/manual-levels.json`

```json
{
  "levels": [
    { "price": 19820.00, "type": "CallWall",   "symbol": "NQ", "notes": "SPX 6000C OI cluster" },
    { "price": 19750.00, "type": "PutWall",    "symbol": "NQ", "notes": "Key gamma support"    },
    { "price": 19900.00, "type": "Resistance", "symbol": "NQ", "notes": "GEX flip zone"         }
  ]
}
```

### Key App Settings — `appsettings.json`

| Setting | Default | Description |
|---|---|---|
| `SignalBot:Symbol` | `NQ` | Futures contract to watch |
| `SignalBot:AbsorptionWindowSeconds` | `10` | Rolling window for absorption detection |
| `SignalBot:MinScore` | `6.0` | Minimum signal score to fire an alert |
| `SignalBot:Tui:Enabled` | `true` | Enable / disable the TUI dashboard |
| `SignalBot:Journal:Path` | `data/journal.db` | SQLite database path |
| `SignalBot:Dtc:Host` | `127.0.0.1` | DTC server host (live feed only) |
| `SignalBot:Dtc:Port` | `11099` | DTC server port (live feed only) |

---

## ⚠️ Safety & Compliance

```
┌────────────────────────────────────────────────────────────────────────┐
│                          HARD BOUNDARIES                               │
├────────────────────────────────────────────────────────────────────────┤
│  ✗  No order placement       Orders are never sent anywhere            │
│  ✗  No broker connectivity   No FIX, no OMS, no prop-firm API         │
│  ✗  No automation            No copy-trading, no rule execution        │
│  ✓  Advisory alerts only     "NQ LONG WATCH — 19820.00 / score 8.4   │
│                               / manual confirmation required"          │
│  ✓  Trader decides every time This tool informs. It never acts.        │
└────────────────────────────────────────────────────────────────────────┘
```

SignalBot is **trading decision support and research**. It exists to surface when a level is acting as support or resistance so you can decide — in your own platform — whether to place a trade.

---

## 🛠️ Tech Stack

| Layer | Technology | Role |
|---|---|---|
| **Backend** | C# / .NET 8 | Hot-path signal processing |
| **Terminal UI** | Spectre.Console | Live DOM ladder, T&S, signal panel |
| **Frontend (V1)** | React + Vite | Browser-based dashboard |
| **Storage** | SQLite + Dapper | Signal journal, session replay data |
| **Config** | `appsettings.json` + JSON levels | Runtime configuration |
| **Testing** | xUnit + NSubstitute | Unit + integration test suite |

---

<div align="center">

**Built for edge discovery. Designed for manual execution. Intended for one trader.**

*SignalBot — See the absorption. Make the call yourself.*

</div>
