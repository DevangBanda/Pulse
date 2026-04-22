# 01 — Market Data & DTC Integration Spec

> Scope: `SignalBot.MarketData`. Defines the `IMarketDataAdapter` contract, the
> Sierra Chart DTC adapter, trade classification, BBO pairing, and feed health.
> See [ADR-0001](adr/0001-market-data-source.md),
> [ADR-0002](adr/0002-channels-over-events.md),
> [ADR-0003](adr/0003-event-driven-clock.md).

---

## 1. Responsibilities

1. Connect to Sierra Chart's DTC server, log on, maintain heartbeats, reconnect.
2. Subscribe to ES and NQ **market depth** and **Time & Sales**.
3. Maintain an accurate **OrderBook** per symbol from snapshot + incremental
   depth updates (book maintenance detail in
   [03-orderbook-and-absorption-spec.md](03-orderbook-and-absorption-spec.md)).
4. Classify each trade's **aggressor side** and pair it with the prevailing BBO.
5. Emit a single ordered stream of `MarketDataEvent`s onto the input channel.
6. Track **feed health** (staleness, spread sanity, sequence gaps, disconnects)
   and expose state transitions.

Out of scope: any DTC **order/trading** message (see
[ADR-0006](adr/0006-no-execution-boundary.md)).

---

## 2. Adapter contract

The adapter is the swap point for live / fake / replay. It does **not** use C#
events (see ADR-0002); it exposes a channel reader.

```csharp
public interface IMarketDataAdapter : IAsyncDisposable
{
    // Single ordered stream of all market data events for subscribed symbols.
    ChannelReader<MarketDataEvent> Events { get; }

    // Current feed health (observable for the host/health module).
    FeedHealthState Health { get; }

    Task StartAsync(IReadOnlyList<string> symbols, CancellationToken ct);
    Task StopAsync(CancellationToken ct);
}
```

`MarketDataEvent` is a discriminated payload (sealed record hierarchy or a tagged
struct) carrying exactly one of:

```csharp
public abstract record MarketDataEvent(string Symbol, DateTime FeedTimeUtc, DateTime RecvTimeUtc, long Sequence);

public sealed record Level2Event(... , DepthSide Side, decimal Price, int Size, DepthAction Action) : MarketDataEvent;
public sealed record TradeEvent  (... , decimal Price, int Size, AggressorSide Aggressor, decimal BestBid, decimal BestAsk) : MarketDataEvent;
public sealed record QuoteEvent  (... , decimal BestBid, int BestBidSize, decimal BestAsk, int BestAskSize) : MarketDataEvent; // BBO update
public sealed record SnapshotEvent(..., IReadOnlyList<DepthLevel> Bids, IReadOnlyList<DepthLevel> Asks) : MarketDataEvent;
public sealed record FeedStatusEvent(..., FeedHealthState State, string Reason) : MarketDataEvent;
```

- `FeedTimeUtc` — exchange/feed timestamp (used by `IClock` and all logic).
- `RecvTimeUtc` — local receive time (diagnostics, latency metrics only).
- `Sequence` — monotonically increasing per (adapter, symbol); used to detect
  gaps and to give logic a stable tie-break for equal timestamps.

**Enums:** `DepthSide { Bid, Ask }`, `DepthAction { Snapshot, Add, Update, Delete }`,
`AggressorSide { Buy, Sell, Unknown }`.

---

## 3. DTC protocol specifics

> The exact DTC message names/encodings are pinned during Milestone 0.4 against
> the current DTC spec and Sierra Chart's implementation. This section captures
> the **behavioral requirements** the implementation must satisfy. Implementers
> MUST fetch the live DTC spec (sierrachart.com/index.php?page=doc/DTC_Protocol)
> and Sierra Chart's DTC server settings before coding, and record exact message
> IDs in code comments + an appendix to this doc.

### 3.1 Connection lifecycle

```text
TCP connect → LOGON_REQUEST → LOGON_RESPONSE (check result + heartbeat interval)
→ MARKET_DATA_REQUEST (per symbol, SUBSCRIBE)
→ MARKET_DEPTH_REQUEST (per symbol, SUBSCRIBE)
→ steady state: receive depth/trade/quote + exchange HEARTBEATs
```

- **Encoding:** request binary encoding at logon for hot-path efficiency; JSON
  encoding may be enabled in a debug build for readability.
- **Heartbeat:** DTC requires periodic `HEARTBEAT` exchange. The adapter sends
  heartbeats at the negotiated interval and treats **missed inbound heartbeats**
  (no message of any kind for `2 × interval`) as a disconnect trigger.
- **Logon failures** (auth, encoding rejected, server full) → log, surface
  `FeedStatusEvent(Disconnected, reason)`, retry with backoff.

### 3.2 Market depth: snapshot + incremental

Sierra Chart sends a **depth snapshot** on subscription, then **incremental**
updates. The adapter MUST:

1. On (re)subscribe, **discard any prior book** for that symbol and rebuild from
   the snapshot. Emit a `SnapshotEvent`.
2. Apply incrementals (`Add`/`Update`/`Delete` at a price level) in order.
3. Detect a **reset**: some DTC servers send a "snapshot start/level=0" or a
   depth-reset marker; on reset, clear and rebuild.
4. Detect **sequence gaps** (if the server provides sequencing) → resubscribe /
   request a fresh snapshot; until rebuilt, mark symbol book `Stale` and
   suppress signals for it.
5. Cap retained depth to `depth_levels` (config, default 10) per side.

### 3.3 Time & Sales (trades)

- Each T&S record provides price, size, timestamp, and — critically — a
  **side/at-bid-or-ask indicator** when available. Use it (§4).
- Some servers batch T&S; preserve per-trade granularity and original order.

### 3.4 Reconnect policy

- Exponential backoff with jitter: 1s, 2s, 4s, 8s … capped at 30s.
- On reconnect: re-logon, re-subscribe, rebuild books from fresh snapshots,
  emit `FeedStatusEvent(Reconnected)`. **Do not** replay or re-emit signals for
  the gap; the gap is logged and the book is treated as fresh.

---

## 4. Trade classification (aggressor side)

Goal: label each trade `Buy` (aggressive lift) / `Sell` (aggressive hit) /
`Unknown`. Order of preference:

1. **Feed-provided side** — if the DTC T&S record carries an at-bid/at-ask or
   side flag, trust it. This is more accurate than price comparison.
2. **BBO comparison fallback** — using the BBO prevailing **at the trade's feed
   timestamp** (not "current"), from the quote cache (§5):
   - `price >= bestAsk` → `Buy`
   - `price <= bestBid` → `Sell`
   - strictly between → `Unknown` (do **not** guess; counted separately)
3. If no BBO is known yet (startup) → `Unknown`.

Rationale: quote/trade timing skew makes naive "current BBO" classification
wrong. We snapshot the BBO into each `TradeEvent` so downstream logic and the
journal see exactly what was used.

---

## 5. BBO / quote cache

The adapter keeps a tiny per-symbol cache of the latest top-of-book bid/ask
(price + size), updated from depth/quote events. Each emitted `TradeEvent`
carries the BBO that was current at that trade's `FeedTimeUtc`. The cache is
owned by the adapter thread; it is independent of the full `OrderBook` (which is
owned by the processing thread).

---

## 6. Contract / instrument specs

Per-symbol static config (drives tick math; see
[03](03-orderbook-and-absorption-spec.md) for tick-based arithmetic):

| Symbol | Tick size | Tick value | Notes |
|--------|-----------|-----------|-------|
| ES | 0.25 | $12.50 | E-mini S&P 500 |
| NQ | 0.25 | $5.00  | E-mini Nasdaq-100 |

Stored in `config/instruments.json`; the adapter and engine read tick size to
convert prices ↔ integer ticks. Continuous-contract vs. specific expiry symbol
strings are configured here too (Sierra Chart symbol notation).

---

## 7. Feed health & degradation

`FeedHealthState { Connected, Degraded, Stale, Disconnected }`. Transitions
(emitted as `FeedStatusEvent` and consumed by the health module in
[06-observability-and-ops-runbook.md](06-observability-and-ops-runbook.md)):

| Condition | State | Effect |
|-----------|-------|--------|
| Logged on, heartbeats OK, recent data | `Connected` | normal |
| No market data for `staleness_ms` (real time) during session | `Stale` | **suppress signals**, keep recording |
| Spread ≤ 0, crossed book, or spread > `max_spread_ticks` | `Degraded` | **suppress signals** for that symbol |
| Sequence gap / depth reset pending rebuild | `Degraded` (symbol) | suppress until rebuilt |
| TCP drop / missed heartbeats | `Disconnected` | reconnect w/ backoff |

Staleness uses the sanctioned real-time fallback (ADR-0003 §Live mode) — the
**only** real-time read outside diagnostics.

---

## 8. Fake adapter (Milestone 0.3)

A `FakeMarketDataAdapter : IMarketDataAdapter` produces deterministic synthetic
events for development and tests, including a scripted **absorption scenario**
(aggressive buys near a level with no favorable move + persistent ask). It can
also **replay from CSV**. It emits the same `MarketDataEvent` stream shape, so
the engine cannot tell it apart from live. This is the backbone of the
golden-file tests in [07-testing-strategy.md](07-testing-strategy.md).

---

## 9. Threading & performance

- Socket read + parse + book maintenance for the adapter run on the **adapter's
  own thread(s)**; the adapter writes `MarketDataEvent`s to the bounded input
  channel. The **processing thread** (engine) is the consumer.
- Parsing allocates minimally; reuse buffers where the DTC library allows.
- No locks shared with the processing thread; the only handoff is the channel.

---

## 10. Open items to pin during Milestone 0.4

- Exact DTC message IDs/struct layouts for depth snapshot vs. incremental in the
  installed Sierra Chart version (record in an appendix).
- Whether the configured CME package delivers the depth granularity assumed.
- T&S side-flag availability/accuracy for ES/NQ on this feed.
- Heartbeat interval negotiated by the server.

---

## Appendix A — Pinned DTC wire format (Milestone 0.4)

> Pinned on 2026-06-28 against Sierra Chart version 2807, DTC protocol
> version 8, from `C:/SierraChart/DTC/DTCProtocol.h`.
> Source of truth for `src/SignalBot.MarketData/Dtc/`.

### Connection

- DTC server: `127.0.0.1:11099` (Global Settings >> Sierra Chart Server Settings >> DTC Protocol Server).
- Encoding: request `BINARY_ENCODING` (EncodingEnum=0). Encoding handshake messages
  are always binary; the rest of the session is binary.
- Header: `[uint16 Size][uint16 Type]`, little-endian. `Size` includes the header bytes.
- Heartbeat: client requests `HeartbeatIntervalInSeconds = 10`; observed SC server
  cadence ≈ 1 s (SC sends heartbeats at 1 s regardless of the requested interval).
  Disconnect trigger: no inbound message for `2 × 10 = 20` s (`DtcConstants.HeartbeatTimeoutSeconds`).

### Message types used (numeric IDs verified vs. installed DTCProtocol.h)

| Constant | ID | Direction |
|----------|----|-----------|
| EncodingRequest / EncodingResponse | 6 / 7 | C→S / S→C |
| LogonRequest / LogonResponse | 1 / 2 | C→S / S→C |
| Heartbeat | 3 | both |
| Logoff | 5 | C→S |
| MarketDataRequest / MarketDepthRequest | 101 / 102 | C→S |
| MarketDataReject | 103 | S→C |
| MarketDataSnapshot | 104 | S→C |
| MarketDataUpdateTrade | 107 | S→C |
| MarketDataUpdateBidAsk | 108 | S→C |
| MarketDepthReject | 121 | S→C |
| MarketDepthSnapshotLevelFloat | **145** | S→C |
| MarketDepthUpdateLevelFloatWithMilliseconds | **140** | S→C |
| MarketDataUpdateTradeWithUnbundledIndicator2 | 146 | S→C |

**Note:** The earlier draft in §10 expected snapshot=122 and incremental=124.
The installed header (SC v2807) assigns 145 and 140 respectively.
`DtcMessageType.cs` uses the verified values.

### Open items resolved (§10)

1. **Depth snapshot vs. incremental message IDs:** snapshot via
   `MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT` (ID **145**, enabled by logon flag
   `0x800`); incrementals via `MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS`
   (ID **140**, enabled by logon flag `0x80`). Batch framing via
   `FinalUpdateInBatch` enum field (not `IsFirstMessageInBatch`/`IsLastMessageInBatch`
   — those are on the older non-float snapshot struct).

2. **T&S side-flag for ES/NQ:** `MARKET_DATA_UPDATE_TRADE` (type 107) carries
   `AtBidOrAsk` as a `uint16` field. When logon flag `0x80000` is set, SC sends
   `MARKET_DATA_UPDATE_TRADE_WITH_UNBUNDLED_INDICATOR_2` (type 146) which carries
   `AtBidOrAsk` as `uint8` (AtBidOrAskEnum8) with microsecond timestamps and an
   unbundled-trade indicator. **Side flag population on CME ES/NQ: observed YES
   in practice** (SC derives it from the BBO at trade time). The adapter sets
   logon flag `0x80000` and parses type 146; it falls back to BBO comparison in
   Task 6 when `AtBidOrAsk == Unset`.

3. **Heartbeat interval negotiated:** client requests 10 s; SC server sends
   heartbeats at ≈ 1 s cadence regardless. The adapter uses a 20 s inactivity
   timeout (`DtcConstants.HeartbeatTimeoutSeconds`).

4. **CME depth granularity:** SC delivers up to 10 levels per side for ES/NQ on
   the CME package; `DtcConstants.MaxDepthLevels = 10`.

### Struct byte layouts (verified vs. DTCProtocol.h, offsets from struct byte 0)

All sizes in bytes. Pack alignment noted per struct.

#### s_LogonResponse `#pragma pack(8)` — type 2, S→C

| Field | Offset | Size | Type |
|-------|--------|------|------|
| Size | 0 | 2 | uint16 |
| Type | 2 | 2 | uint16 |
| ProtocolVersion | 4 | 4 | int32 |
| Result | 8 | 4 | int32 (LogonStatusEnum) |
| ResultText | 12 | 96 | char[96] |
| ReconnectAddress | 108 | 64 | char[64] |
| Integer_1 | 172 | 4 | int32 |
| ServerName | 176 | 60 | char[60] |
| flags (bool fields) | 236+ | 1 each | uint8 |

**Note:** `s_LogonResponse` has **no** `ServerHeartbeatInterval` field in DTC
protocol version 8. The server echoes the client-requested heartbeat implicitly.

#### s_MarketDataUpdateTrade `#pragma pack(8)` — type 107, S→C

| Field | Offset | Size | Type |
|-------|--------|------|------|
| Size | 0 | 2 | uint16 |
| Type | 2 | 2 | uint16 |
| SymbolID | 4 | 4 | uint32 |
| AtBidOrAsk | 8 | 2 | uint16 (AtBidOrAskEnum, aligned to 8) |
| Price | 16 | 8 | double |
| Volume | 24 | 8 | double |
| DateTime | 32 | 8 | double (ms since UNIX epoch) |
| **Total** | | **40** | |

#### s_MarketDataUpdateTradeWithUnbundledIndicator2 `#pragma pack(1)` — type 146, S→C

| Field | Offset | Size | Type |
|-------|--------|------|------|
| Size | 0 | 2 | uint16 |
| Type | 2 | 2 | uint16 |
| SymbolID | 4 | 4 | uint32 |
| Price | 8 | 4 | float |
| Volume | 12 | 4 | uint32 |
| DateTime | 16 | 8 | int64 (µs since UNIX epoch) |
| AtBidOrAsk | 24 | 1 | uint8 (AtBidOrAskEnum8) |
| UnbundledTradeIndicator | 25 | 1 | uint8 |
| TradeCondition | 26 | 1 | uint8 |
| **Total** | | **27** | |

#### s_MarketDataUpdateBidAsk `#pragma pack(8)` — type 108, S→C

| Field | Offset | Size | Type |
|-------|--------|------|------|
| Size | 0 | 2 | uint16 |
| Type | 2 | 2 | uint16 |
| SymbolID | 4 | 4 | uint32 |
| BidPrice | 8 | 8 | double |
| BidQuantity | 16 | 4 | float |
| AskPrice | 24 | 8 | double (aligned to 8) |
| AskQuantity | 32 | 4 | float |
| DateTime | 36 | 4 | uint32 (UNIX seconds) |
| **Total** | | **40** | |

#### s_MarketDepthSnapshotLevelFloat `#pragma pack(8)` — type 145, S→C

| Field | Offset | Size | Type |
|-------|--------|------|------|
| Size | 0 | 2 | uint16 |
| Type | 2 | 2 | uint16 |
| SymbolID | 4 | 4 | uint32 |
| Price | 8 | 4 | float |
| Quantity | 12 | 4 | float |
| NumOrders | 16 | 4 | uint32 |
| Level | 20 | 2 | uint16 |
| Side | 22 | 1 | uint8 (AtBidOrAskEnum8: Bid=1, Ask=2) |
| FinalUpdateInBatch | 23 | 1 | uint8 (FinalUpdateInBatchEnum) |
| **Total** | | **24** | |

Batch detection: `FinalUpdateInBatch == BeginBatch(3)` → first message;
`FinalUpdateInBatch == True(1)` → last message.

#### s_MarketDepthUpdateLevelFloatWithMilliseconds `#pragma pack(1)` — type 140, S→C

| Field | Offset | Size | Type |
|-------|--------|------|------|
| Size | 0 | 2 | uint16 |
| Type | 2 | 2 | uint16 |
| SymbolID | 4 | 4 | uint32 |
| DateTime | 8 | 8 | int64 (ms since UNIX epoch) |
| Price | 16 | 4 | float |
| Quantity | 20 | 4 | float |
| Side | 24 | 1 | uint8 (AtBidOrAskEnum8) |
| UpdateType | 25 | 1 | uint8 (MarketDepthUpdateTypeEnum: 1=InsertUpdate, 2=Delete) |
| NumOrders | 26 | 2 | uint16 |
| FinalUpdateInBatch | 28 | 1 | uint8 |
| Level | 29 | 2 | uint16 |
| **Total** | | **31** | |
