# NQ MBP-10 Backtest Replay Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replay real NQ MBP-10 historical data (Databento GLBX MDP3) through the real `SignalEngine` and produce a per-signal report with auto-computed outcomes.

**Architecture:** A Python converter turns `.dbn.zst` MBP-10 into the engine's JSONL fixture (one full `snapshot`, then incremental `level2` diffs + `trade`s). A new C# console (`SignalBot.Replay`) streams that fixture through the same `SignalEngine` used live (event-time clock), then a runner-local `OutcomeEvaluator` grades each signal from the post-signal trade path. Output is CSV + summary JSON.

**Tech Stack:** .NET 8 (console, xUnit, FluentAssertions), Python 3.12 + `databento` package, JSONL fixtures.

## Global Constraints

- Replay MUST use the same `SignalEngine` as live; drive time from event `FeedTimeUtc` via `EventDrivenClock` — never wall-clock (CLAUDE.md rules 11–12).
- Keep signal generation separate from alerts/storage; do not block on I/O in the processing loop.
- No QuantData, no MBO/L3 consumption (we aggregate MBP-10 to price levels only).
- Execution stays disabled — this is research tooling, no orders.
- Decimal prices use the instrument tick (NQ = 0.25). DBN raw int prices scale by 1e-9.
- New C# project targets `net8.0`; add it to `SignalBot.sln`.
- Tests: xUnit + FluentAssertions (match existing test projects).

---

## File Structure

- `src/SignalBot.MarketData/SessionFixtureReader.cs` — **modify**: add `snapshot`/`level2` kinds + a streaming reader.
- `tests/SignalBot.UnitTests/MarketData/SessionFixtureReaderDepthTests.cs` — **create**: round-trip for new kinds.
- `src/SignalBot.Replay/SignalBot.Replay.csproj` — **create**: console project.
- `src/SignalBot.Replay/ReplayConfig.cs` — **create**: builds NQ `SignalEngineConfig` + `InstrumentConfig`.
- `src/SignalBot.Replay/OutcomeEvaluator.cs` — **create**: MFE/MAE + target/invalidation grading.
- `src/SignalBot.Replay/ReplayRunner.cs` — **create**: engine wiring + fixture streaming + collection.
- `src/SignalBot.Replay/ReportWriter.cs` — **create**: CSV + summary JSON.
- `src/SignalBot.Replay/Program.cs` — **create**: arg parsing + entry.
- `tests/SignalBot.UnitTests/Replay/OutcomeEvaluatorTests.cs` — **create**.
- `tests/SignalBot.IntegrationTests/ReplayRunnerTests.cs` — **create**: golden SHORT end-to-end + outcome.
- `tools/backtest/dbn_to_fixture.py` — **create**: DBN → JSONL converter.
- `tools/backtest/test_dbn_to_fixture.py` — **create**: book-diff unit test (pure functions).
- `tools/backtest/requirements.txt` — **create**: `databento`.
- `config/nq-levels.template.json` — **create**: levels template the user fills.
- `SignalBot.sln` — **modify**: add `SignalBot.Replay`.

---

## Task 1: Fixture format — depth events + streaming reader

**Files:**
- Modify: `src/SignalBot.MarketData/SessionFixtureReader.cs`
- Test: `tests/SignalBot.UnitTests/MarketData/SessionFixtureReaderDepthTests.cs`

**Interfaces:**
- Consumes: existing `SnapshotEvent`, `Level2Event`, `DepthLevel`, enums `DepthSide`, `DepthAction`.
- Produces: `SessionFixtureReader.StreamFile(string path) : IEnumerable<MarketDataEvent>` (lazy); `MapLine` now also handles `"snapshot"` and `"level2"`.

- [ ] **Step 1: Write the failing test**

Create `tests/SignalBot.UnitTests/MarketData/SessionFixtureReaderDepthTests.cs`:

```csharp
using System.Linq;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class SessionFixtureReaderDepthTests
{
    [Fact]
    public void ParsesSnapshotKind()
    {
        var line = """
        {"kind":"snapshot","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:00Z","recvTimeUtc":"2026-06-22T13:30:00Z","sequence":1,"bids":[{"price":21050.00,"size":12}],"asks":[{"price":21050.25,"size":9}]}
        """;
        var ev = SessionFixtureReader.ReadLines(new[] { line }).Single();
        var s = ev.Should().BeOfType<SnapshotEvent>().Subject;
        s.Symbol.Should().Be("NQ");
        s.Bids.Single().Price.Should().Be(21050.00m);
        s.Bids.Single().Size.Should().Be(12);
        s.Asks.Single().Price.Should().Be(21050.25m);
    }

    [Fact]
    public void ParsesLevel2Kind()
    {
        var line = """
        {"kind":"level2","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:01Z","recvTimeUtc":"2026-06-22T13:30:01Z","sequence":2,"side":"Bid","action":"Update","price":21050.00,"size":15}
        """;
        var ev = SessionFixtureReader.ReadLines(new[] { line }).Single();
        var l2 = ev.Should().BeOfType<Level2Event>().Subject;
        l2.Side.Should().Be(DepthSide.Bid);
        l2.Action.Should().Be(DepthAction.Update);
        l2.Price.Should().Be(21050.00m);
        l2.Size.Should().Be(15);
    }

    [Fact]
    public void StreamFile_IsLazyAndOrdered()
    {
        var path = System.IO.Path.GetTempFileName();
        System.IO.File.WriteAllLines(path, new[]
        {
            """{"kind":"snapshot","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:00Z","recvTimeUtc":"2026-06-22T13:30:00Z","sequence":1,"bids":[],"asks":[]}""",
            """{"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T13:30:01Z","recvTimeUtc":"2026-06-22T13:30:01Z","sequence":2,"price":21050.25,"size":4,"aggressor":"Buy","bestBid":21050.00,"bestAsk":21050.25}""",
        });
        var evs = SessionFixtureReader.StreamFile(path).ToList();
        evs.Select(e => e.Sequence).Should().Equal(1, 2);
        evs[1].Should().BeOfType<TradeEvent>();
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/SignalBot.UnitTests -c Release --filter "FullyQualifiedName~SessionFixtureReaderDepthTests"`
Expected: FAIL — `FormatException: Unknown fixture event kind 'snapshot'` and `StreamFile` not defined.

- [ ] **Step 3: Add the two kinds + streaming reader**

In `src/SignalBot.MarketData/SessionFixtureReader.cs`, add `using System.Linq;` and a `StreamFile` method beside `ReadFile`:

```csharp
    /// <summary>Lazily stream events (one per line) without buffering the whole file.</summary>
    public static IEnumerable<MarketDataEvent> StreamFile(string path)
    {
        foreach (var raw in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            using var doc = JsonDocument.Parse(raw);
            yield return MapLine(doc.RootElement);
        }
    }
```

In `MapLine`, add the two cases before the `_ =>` throw:

```csharp
            "snapshot" => new SnapshotEvent(symbol, feed, recv, seq,
                ReadLevels(e, "bids"), ReadLevels(e, "asks")),
            "level2" => new Level2Event(symbol, feed, recv, seq,
                Enum.Parse<DepthSide>(e.GetProperty("side").GetString() ?? "Bid"),
                e.GetProperty("price").GetDecimal(), e.GetProperty("size").GetInt32(),
                Enum.Parse<DepthAction>(e.GetProperty("action").GetString() ?? "Update")),
```

Add a helper at the bottom of the class:

```csharp
    private static IReadOnlyList<DepthLevel> ReadLevels(JsonElement e, string prop)
    {
        var list = new List<DepthLevel>();
        foreach (var lvl in e.GetProperty(prop).EnumerateArray())
            list.Add(new DepthLevel(lvl.GetProperty("price").GetDecimal(), lvl.GetProperty("size").GetInt32()));
        return list;
    }
```

Add `using SignalBot.Core.Enums;` if not already present (it is).

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test tests/SignalBot.UnitTests -c Release --filter "FullyQualifiedName~SessionFixtureReaderDepthTests"`
Expected: PASS (3 tests).

- [ ] **Step 5: Commit**

```bash
git add src/SignalBot.MarketData/SessionFixtureReader.cs tests/SignalBot.UnitTests/MarketData/SessionFixtureReaderDepthTests.cs
git commit -m "feat(replay): fixture format supports snapshot/level2 depth + streaming reader"
```

---

## Task 2: Outcome evaluator

**Files:**
- Create: `src/SignalBot.Replay/SignalBot.Replay.csproj`
- Create: `src/SignalBot.Replay/OutcomeEvaluator.cs`
- Create: `tests/SignalBot.UnitTests/Replay/OutcomeEvaluatorTests.cs`
- Modify: `SignalBot.sln`

**Interfaces:**
- Produces: `record ReplayOutcome(int MfeTicks, int MaeTicks, string Result, double? SecondsToResult)` where `Result` ∈ `"TARGET1" | "TARGET2" | "INVALIDATION" | "TIMEOUT"`.
- Produces: `OutcomeEvaluator.Evaluate(TradingSignal signal, IReadOnlyList<(DateTime time, decimal price)> tradesAfter, decimal tickSize, TimeSpan horizon) : ReplayOutcome`. `tradesAfter` = trades strictly after `signal.TimestampUtc`, ascending by time.

- [ ] **Step 1: Create the console project**

Create `src/SignalBot.Replay/SignalBot.Replay.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\SignalBot.Core\SignalBot.Core.csproj" />
    <ProjectReference Include="..\SignalBot.MarketData\SignalBot.MarketData.csproj" />
    <ProjectReference Include="..\SignalBot.Absorption\SignalBot.Absorption.csproj" />
    <ProjectReference Include="..\SignalBot.Signals\SignalBot.Signals.csproj" />
    <ProjectReference Include="..\SignalBot.Levels\SignalBot.Levels.csproj" />
    <ProjectReference Include="..\SignalBot.Journal\SignalBot.Journal.csproj" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" Version="8.0.2" />
  </ItemGroup>
</Project>
```

Add to the solution:

```bash
dotnet sln SignalBot.sln add src/SignalBot.Replay/SignalBot.Replay.csproj
```

- [ ] **Step 2: Write the failing test**

Create `tests/SignalBot.UnitTests/Replay/OutcomeEvaluatorTests.cs`:

```csharp
using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Replay;
using Xunit;

namespace SignalBot.UnitTests.Replay;

public class OutcomeEvaluatorTests
{
    private static TradingSignal ShortSignal() => new()
    {
        Id = Guid.NewGuid(), Symbol = "NQ", Direction = SignalDirection.Short,
        EntryReference = 21000.00m, Invalidation = 21002.00m,   // 8 ticks above
        Target1 = 20998.00m, Target2 = 20996.00m,               // 8 / 16 ticks below
        TimestampUtc = new DateTime(2026, 6, 22, 14, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void Short_HitsTarget1_BeforeInvalidation()
    {
        var trades = new List<(DateTime, decimal)>
        {
            (new DateTime(2026,6,22,14,0,1,DateTimeKind.Utc), 20999.00m), // 4 ticks MFE
            (new DateTime(2026,6,22,14,0,2,DateTimeKind.Utc), 20998.00m), // target1
        };
        var o = new OutcomeEvaluator().Evaluate(ShortSignal(), trades, 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("TARGET1");
        o.MfeTicks.Should().Be(8);   // (21000 - 20998)/0.25
        o.SecondsToResult.Should().Be(2);
    }

    [Fact]
    public void Short_HitsInvalidation_First()
    {
        var trades = new List<(DateTime, decimal)>
        {
            (new DateTime(2026,6,22,14,0,1,DateTimeKind.Utc), 21002.00m), // invalidation
            (new DateTime(2026,6,22,14,0,2,DateTimeKind.Utc), 20998.00m), // would be target, but later
        };
        var o = new OutcomeEvaluator().Evaluate(ShortSignal(), trades, 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("INVALIDATION");
        o.MaeTicks.Should().Be(8);   // (21002 - 21000)/0.25
    }

    [Fact]
    public void Timeout_WhenNeitherHit()
    {
        var trades = new List<(DateTime, decimal)>
        {
            (new DateTime(2026,6,22,14,0,1,DateTimeKind.Utc), 20999.50m),
        };
        var o = new OutcomeEvaluator().Evaluate(ShortSignal(), trades, 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("TIMEOUT");
    }
}
```

- [ ] **Step 3: Run test to verify it fails**

Run: `dotnet test tests/SignalBot.UnitTests -c Release --filter "FullyQualifiedName~OutcomeEvaluatorTests"`
Expected: FAIL — `OutcomeEvaluator` does not exist.

- [ ] **Step 4: Implement `OutcomeEvaluator`**

Create `src/SignalBot.Replay/OutcomeEvaluator.cs`:

```csharp
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Replay;

public sealed record ReplayOutcome(int MfeTicks, int MaeTicks, string Result, double? SecondsToResult);

/// <summary>
/// Grades a signal from the post-signal trade path: max favorable/adverse excursion
/// in ticks, and which of Target1/Target2/Invalidation is reached first (else TIMEOUT).
/// Favorable = price moving in the signal's direction (down for Short, up for Long).
/// </summary>
public sealed class OutcomeEvaluator
{
    public ReplayOutcome Evaluate(
        TradingSignal s, IReadOnlyList<(DateTime time, decimal price)> tradesAfter,
        decimal tickSize, TimeSpan horizon)
    {
        bool isShort = s.Direction == SignalDirection.Short;
        decimal entry = s.EntryReference;
        DateTime deadline = s.TimestampUtc + horizon;

        int mfe = 0, mae = 0;
        string result = "TIMEOUT";
        double? secs = null;

        foreach (var (time, price) in tradesAfter)
        {
            if (time > deadline) break;

            decimal favorable = isShort ? entry - price : price - entry;
            decimal adverse   = isShort ? price - entry : entry - price;
            int favTicks = (int)(favorable / tickSize);
            int advTicks = (int)(adverse / tickSize);
            if (favTicks > mfe) mfe = favTicks;
            if (advTicks > mae) mae = advTicks;

            bool invalidated = isShort ? price >= s.Invalidation : price <= s.Invalidation;
            bool hitT1 = s.Target1 is { } t1 && (isShort ? price <= t1 : price >= t1);
            bool hitT2 = s.Target2 is { } t2 && (isShort ? price <= t2 : price >= t2);

            if (hitT2) { result = "TARGET2"; secs = (time - s.TimestampUtc).TotalSeconds; break; }
            if (hitT1) { result = "TARGET1"; secs = (time - s.TimestampUtc).TotalSeconds; break; }
            if (invalidated) { result = "INVALIDATION"; secs = (time - s.TimestampUtc).TotalSeconds; break; }
        }

        return new ReplayOutcome(mfe, mae, result, secs);
    }
}
```

- [ ] **Step 5: Run test to verify it passes**

Run: `dotnet test tests/SignalBot.UnitTests -c Release --filter "FullyQualifiedName~OutcomeEvaluatorTests"`
Expected: PASS (3 tests).

- [ ] **Step 6: Commit**

```bash
git add src/SignalBot.Replay/SignalBot.Replay.csproj src/SignalBot.Replay/OutcomeEvaluator.cs tests/SignalBot.UnitTests/Replay/OutcomeEvaluatorTests.cs SignalBot.sln
git commit -m "feat(replay): OutcomeEvaluator grades signals (MFE/MAE, target/invalidation)"
```

---

## Task 3: Replay config + runner

**Files:**
- Create: `src/SignalBot.Replay/ReplayConfig.cs`
- Create: `src/SignalBot.Replay/ReplayRunner.cs`
- Test: `tests/SignalBot.IntegrationTests/ReplayRunnerTests.cs`

**Interfaces:**
- Consumes: `SessionFixtureReader.StreamFile`, `OutcomeEvaluator`, real `SignalEngine` stack, `ManualJsonLevelProvider`.
- Produces: `ReplayConfig.Build(string symbol, decimal tickSize, int maxDistanceTicks) : (SignalEngineConfig cfg, InstrumentConfig inst)`.
- Produces: `record ReplayResult(IReadOnlyList<SignalRow> Signals)` and `record SignalRow(TradingSignal Signal, ReplayOutcome Outcome)`.
- Produces: `ReplayRunner.Run(string fixturePath, string levelsPath, string symbol, decimal tickSize, int maxDistanceTicks, TimeSpan horizon) : ReplayResult`.

- [ ] **Step 1: Implement `ReplayConfig`**

Create `src/SignalBot.Replay/ReplayConfig.cs`:

```csharp
using SignalBot.Core.Config;

namespace SignalBot.Replay;

/// <summary>
/// Production-strength engine config for NQ replay. Mirrors appsettings.json Engine
/// section; MinLevelStrength=1 and MaxLevelAgeMinutes=0 (no age gating across a session).
/// </summary>
public static class ReplayConfig
{
    public static (SignalEngineConfig cfg, InstrumentConfig inst) Build(
        string symbol, decimal tickSize, int maxDistanceTicks)
    {
        var inst = new InstrumentConfig
        {
            Symbol = symbol, TickSize = tickSize,
            MaxDistanceTicks = maxDistanceTicks, TargetRatio = 2.0
        };

        var absorption = new AbsorptionConfig
        {
            WindowMs = 5_000, ContextWindowMs = 30_000, MaxRewardTicks = 4, DepthNearTicks = 4,
            MinAggressiveVolume = new Dictionary<string, int> { ["ES"] = 500, ["NQ"] = 200 },
            LargeTradeThreshold = new Dictionary<string, int> { ["ES"] = 50, ["NQ"] = 25 },
        };
        var liquidity = new LiquidityConfig
        {
            ReloadWeight = 0.4, PullPenaltyWeight = 0.1, DepthPersistenceWeight = 0.3,
            ImbalanceWeight = 0.2, MinLiquidityScore = 6.0,
        };

        var cfg = new SignalEngineConfig
        {
            Absorption = absorption,
            Liquidity = liquidity,
            Thresholds = new SignalThresholds
            {
                Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
                MinFinalScore = 7.5, CooldownSeconds = 120, MaxSignalsPerSymbolPerDay = 1000,
            },
            LevelsFilter = new LevelsFilterConfig
            {
                MaxDistanceTicks = new Dictionary<string, int> { [symbol] = maxDistanceTicks },
                MinLevelStrength = 1, MaxLevelAgeMinutes = 0,
            },
            Instruments = new Dictionary<string, InstrumentConfig> { [symbol] = inst },
            TimezoneId = "America/New_York",
        };
        return (cfg, inst);
    }
}
```

> NOTE for implementer: verify each property name against `src/SignalBot.Core/Config/` (`AbsorptionConfig`, `LiquidityConfig`, `SignalThresholds`, `ScoringWeights`, `LevelsFilterConfig`, `InstrumentConfig`, `SignalEngineConfig`). These names are copied from `tests/SignalBot.GoldenTests/ReplayHarness.cs` and `BuyersNotRewardedGoldenTests.cs` which compile against the same types — use those files as the authoritative reference if any name differs.

- [ ] **Step 2: Write the failing integration test**

Create `tests/SignalBot.IntegrationTests/ReplayRunnerTests.cs`:

```csharp
using System;
using System.IO;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Replay;
using Xunit;

namespace SignalBot.IntegrationTests;

public class ReplayRunnerTests
{
    // Minimal fixture: snapshot builds the book (bid 21049.75x120, ask 21050.00x800 wall),
    // then aggressive buy trades absorb at the resistance -> SHORT.
    private const string Fixture = """
    {"kind":"snapshot","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:00Z","recvTimeUtc":"2026-06-22T14:00:00Z","sequence":1,"bids":[{"price":21049.75,"size":120}],"asks":[{"price":21050.00,"size":800}]}
    {"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:00.5Z","recvTimeUtc":"2026-06-22T14:00:00.5Z","sequence":2,"price":21050.00,"size":120,"aggressor":"Buy","bestBid":21049.75,"bestAsk":21050.00}
    {"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:01Z","recvTimeUtc":"2026-06-22T14:00:01Z","sequence":3,"price":21050.00,"size":120,"aggressor":"Buy","bestBid":21049.75,"bestAsk":21050.00}
    {"kind":"trade","symbol":"NQ","feedTimeUtc":"2026-06-22T14:00:30Z","recvTimeUtc":"2026-06-22T14:00:30Z","sequence":4,"price":21048.00,"size":5,"aggressor":"Sell","bestBid":21047.75,"bestAsk":21048.00}
    """;

    private const string Levels = """
    {"date":"2026-06-22","levels":[{"source_symbol":"NDX","trade_symbol":"NQ","level":21050.00,"type":"CALL_WALL","bias":"RESISTANCE","strength":9,"notes":"test"}]}
    """;

    [Fact]
    public void Replay_FiresShort_AndGradesOutcome()
    {
        var fx = Path.GetTempFileName();
        var lv = Path.GetTempFileName();
        File.WriteAllText(fx, Fixture);
        File.WriteAllText(lv, Levels);

        var result = new ReplayRunner().Run(
            fx, lv, symbol: "NQ", tickSize: 0.25m, maxDistanceTicks: 20,
            horizon: TimeSpan.FromMinutes(5));

        result.Signals.Should().ContainSingle();
        var row = result.Signals[0];
        row.Signal.Symbol.Should().Be("NQ");
        row.Signal.Direction.Should().Be(SignalDirection.Short);
        row.Signal.FinalScore.Should().BeGreaterThanOrEqualTo(7.5);
        // entry ~21050, a later sell print at 21048 = 8 ticks favorable for a short.
        row.Outcome.MfeTicks.Should().BeGreaterThanOrEqualTo(1);
    }
}
```

- [ ] **Step 3: Run test to verify it fails**

Run: `dotnet test tests/SignalBot.IntegrationTests -c Release --filter "FullyQualifiedName~ReplayRunnerTests"`
Expected: FAIL — `ReplayRunner` does not exist. (Add a ProjectReference to `SignalBot.Replay` in `tests/SignalBot.IntegrationTests/SignalBot.IntegrationTests.csproj` first if the compile complains; mirror an existing `<ProjectReference>` line.)

- [ ] **Step 4: Implement `ReplayRunner`**

Create `src/SignalBot.Replay/ReplayRunner.cs`:

```csharp
using Microsoft.Extensions.Logging.Abstractions;
using System.Threading.Channels;
using SignalBot.Absorption;
using SignalBot.Core.Channels;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Levels;
using SignalBot.MarketData;
using SignalBot.Signals;

namespace SignalBot.Replay;

public sealed record SignalRow(TradingSignal Signal, ReplayOutcome Outcome);
public sealed record ReplayResult(IReadOnlyList<SignalRow> Signals);

/// <summary>
/// Drives the REAL SignalEngine over a JSONL session fixture using event-time clock.
/// No wall-clock; the clock is seeded to the first event's FeedTimeUtc before levels
/// load so each level's ValidFromUtc == session start.
/// </summary>
public sealed class ReplayRunner
{
    private sealed class NullSnapshotRepo : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }

    public ReplayResult Run(
        string fixturePath, string levelsPath, string symbol,
        decimal tickSize, int maxDistanceTicks, TimeSpan horizon)
    {
        // Peek the first event time to seed the clock before loading levels.
        DateTime sessionStart = FirstEventTime(fixturePath);

        var clock = new EventDrivenClock();
        clock.Advance(sessionStart);

        var cache = new LevelCache(clock);
        var provider = new ManualJsonLevelProvider(
            levelsPath, cache, new LevelValidator(), clock,
            NullLogger<ManualJsonLevelProvider>.Instance);
        provider.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

        var (cfg, inst) = ReplayConfig.Build(symbol, tickSize, maxDistanceTicks);

        var book = new OrderBook(tickSize, depthLevels: 20);
        var absorption = new AbsorptionEngine(book, clock, cfg.Absorption, cfg.Liquidity, inst);

        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();

        var engine = new SignalEngine(
            clock, book, absorption, cache,
            new LevelProximityTrigger(),
            new AbsoluteThresholdFeatureSource(),
            new SignalScorer(),
            new CooldownFilter(),
            new DailyCapFilter(),
            new HealthGate(),
            new SignalReferenceCalculator(),
            new OutcomeTracker(new NullSnapshotRepo(), clock),
            cfg, journal.Writer, alerts.Writer, ws.Writer,
            () => SignalBot.Core.Enums.FeedHealthState.Connected);

        // Stream events: advance clock then feed the engine. Collect trades for outcome eval.
        var trades = new List<(DateTime time, decimal price)>();
        foreach (var ev in SessionFixtureReader.StreamFile(fixturePath))
        {
            clock.Advance(ev.FeedTimeUtc);
            engine.OnEvent(ev);
            if (ev is TradeEvent t) trades.Add((t.FeedTimeUtc, t.Price));
        }

        var evaluator = new OutcomeEvaluator();
        var rows = new List<SignalRow>();
        foreach (var sig in engine.EmittedForTest)
        {
            int idx = LowerBound(trades, sig.TimestampUtc);
            var after = trades.GetRange(idx, trades.Count - idx);
            rows.Add(new SignalRow(sig, evaluator.Evaluate(sig, after, tickSize, horizon)));
        }
        return new ReplayResult(rows);
    }

    private static DateTime FirstEventTime(string fixturePath)
    {
        foreach (var ev in SessionFixtureReader.StreamFile(fixturePath))
            return ev.FeedTimeUtc;
        throw new InvalidOperationException($"Fixture '{fixturePath}' is empty.");
    }

    // First index whose trade time is strictly after t.
    private static int LowerBound(List<(DateTime time, decimal price)> trades, DateTime t)
    {
        int lo = 0, hi = trades.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (trades[mid].time <= t) lo = mid + 1; else hi = mid;
        }
        return lo;
    }
}
```

> NOTE for implementer: the `SignalEngine` constructor argument order and the helper types (`AbsoluteThresholdFeatureSource`, `CooldownFilter`, `DailyCapFilter`, `HealthGate`, `SignalReferenceCalculator`, `LevelProximityTrigger`, `LevelCache`, `LevelValidator`, channel record types `JournalMsg`/`AlertMessage`/`WsMessage`) are copied verbatim from `tests/SignalBot.GoldenTests/ReplayHarness.cs`. If anything fails to resolve, that file is the authoritative, compiling reference for the exact wiring.

- [ ] **Step 5: Run test to verify it passes**

Run: `dotnet test tests/SignalBot.IntegrationTests -c Release --filter "FullyQualifiedName~ReplayRunnerTests"`
Expected: PASS — one SHORT, score ≥ 7.5, MFE ≥ 1.

- [ ] **Step 6: Commit**

```bash
git add src/SignalBot.Replay/ReplayConfig.cs src/SignalBot.Replay/ReplayRunner.cs tests/SignalBot.IntegrationTests/ReplayRunnerTests.cs tests/SignalBot.IntegrationTests/SignalBot.IntegrationTests.csproj
git commit -m "feat(replay): runner drives real engine over fixture, grades outcomes"
```

---

## Task 4: Report writer + CLI entry

**Files:**
- Create: `src/SignalBot.Replay/ReportWriter.cs`
- Create: `src/SignalBot.Replay/Program.cs`
- Create: `config/nq-levels.template.json`
- Test: add `ReportWriter` test to `tests/SignalBot.UnitTests/Replay/OutcomeEvaluatorTests.cs`'s namespace (new file)

**Interfaces:**
- Consumes: `ReplayResult`, `SignalRow`, `IFeatureSet.Keys`.
- Produces: `ReportWriter.WriteCsv(ReplayResult, string path)` and `ReportWriter.WriteSummary(ReplayResult, string path)`.

- [ ] **Step 1: Write the failing test**

Create `tests/SignalBot.UnitTests/Replay/ReportWriterTests.cs`:

```csharp
using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Replay;
using Xunit;

namespace SignalBot.UnitTests.Replay;

public class ReportWriterTests
{
    private static SignalRow Row()
    {
        var sig = new TradingSignal
        {
            Id = Guid.NewGuid(), Symbol = "NQ", Direction = SignalDirection.Short,
            SetupType = SetupType.BuyersNotRewarded, LevelPrice = 21050m, LevelType = "CALL_WALL",
            LevelStrength = 9, EntryReference = 21050m, Invalidation = 21052m,
            Target1 = 21048m, Target2 = 21046m, FinalScore = 8.9,
            AbsorptionScore = 10, LiquidityScore = 8, MarketContextScore = 5,
            Features = ImmutableFeatureSet.Empty, TimestampUtc = DateTime.UtcNow,
        };
        return new SignalRow(sig, new ReplayOutcome(8, 2, "TARGET1", 12.0));
    }

    [Fact]
    public void WritesCsvHeaderAndRow()
    {
        var path = Path.GetTempFileName();
        ReportWriter.WriteCsv(new ReplayResult(new[] { Row() }), path);
        var lines = File.ReadAllLines(path);
        lines[0].Should().Contain("finalScore").And.Contain("result").And.Contain("mfeTicks");
        lines.Should().HaveCount(2);
        lines[1].Should().Contain("TARGET1");
    }

    [Fact]
    public void WritesSummaryJson()
    {
        var path = Path.GetTempFileName();
        ReportWriter.WriteSummary(new ReplayResult(new[] { Row() }), path);
        var json = File.ReadAllText(path);
        json.Should().Contain("\"totalSignals\": 1").And.Contain("TARGET1");
    }
}
```

> NOTE: verify `ImmutableFeatureSet.Empty` exists (see `src/SignalBot.Core/Features/` and `tests/SignalBot.UnitTests/Signals/ImmutableFeatureSetTests.cs`). If the accessor differs, use the constructor that test file uses to make an empty set.

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test tests/SignalBot.UnitTests -c Release --filter "FullyQualifiedName~ReportWriterTests"`
Expected: FAIL — `ReportWriter` does not exist.

- [ ] **Step 3: Implement `ReportWriter`**

Create `src/SignalBot.Replay/ReportWriter.cs`:

```csharp
using System.Globalization;
using System.Text;
using System.Text.Json;
using SignalBot.Core.Enums;

namespace SignalBot.Replay;

public static class ReportWriter
{
    private static readonly FeatureKey[] FeatureCols = Enum.GetValues<FeatureKey>();

    public static void WriteCsv(ReplayResult result, string path)
    {
        var sb = new StringBuilder();
        var header = new List<string>
        {
            "timestampUtc","symbol","direction","setupType","levelPrice","levelType","levelStrength",
            "entryRef","invalidation","target1","target2",
            "finalScore","absorptionScore","liquidityScore","marketContextScore",
            "mfeTicks","maeTicks","result","secondsToResult"
        };
        foreach (var k in FeatureCols) header.Add("feat_" + k);
        sb.AppendLine(string.Join(",", header));

        foreach (var r in result.Signals)
        {
            var s = r.Signal;
            var cells = new List<string>
            {
                s.TimestampUtc.ToString("o", CultureInfo.InvariantCulture), s.Symbol,
                s.Direction.ToString(), s.SetupType.ToString(),
                Num(s.LevelPrice), s.LevelType, s.LevelStrength.ToString(CultureInfo.InvariantCulture),
                Num(s.EntryReference), Num(s.Invalidation), NumN(s.Target1), NumN(s.Target2),
                Num(s.FinalScore), Num(s.AbsorptionScore), Num(s.LiquidityScore), Num(s.MarketContextScore),
                r.Outcome.MfeTicks.ToString(CultureInfo.InvariantCulture),
                r.Outcome.MaeTicks.ToString(CultureInfo.InvariantCulture),
                r.Outcome.Result,
                r.Outcome.SecondsToResult?.ToString(CultureInfo.InvariantCulture) ?? ""
            };
            foreach (var k in FeatureCols) cells.Add(Num(s.Features.Get(k)));
            sb.AppendLine(string.Join(",", cells));
        }
        File.WriteAllText(path, sb.ToString());
    }

    public static void WriteSummary(ReplayResult result, string path)
    {
        var byResult = result.Signals
            .GroupBy(r => r.Outcome.Result)
            .ToDictionary(g => g.Key, g => g.Count());
        int total = result.Signals.Count;
        int wins = byResult.TryGetValue("TARGET1", out var t1) ? t1 : 0;
        wins += byResult.TryGetValue("TARGET2", out var t2) ? t2 : 0;

        var summary = new
        {
            totalSignals = total,
            winRate = total == 0 ? 0.0 : Math.Round((double)wins / total, 4),
            avgMfeTicks = total == 0 ? 0.0 : Math.Round(result.Signals.Average(r => r.Outcome.MfeTicks), 2),
            avgMaeTicks = total == 0 ? 0.0 : Math.Round(result.Signals.Average(r => r.Outcome.MaeTicks), 2),
            byResult,
            byLevel = result.Signals.GroupBy(r => r.Signal.LevelPrice)
                .ToDictionary(g => g.Key.ToString(CultureInfo.InvariantCulture), g => g.Count())
        };
        File.WriteAllText(path, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Num(decimal d) => d.ToString(CultureInfo.InvariantCulture);
    private static string Num(double d) => d.ToString(CultureInfo.InvariantCulture);
    private static string NumN(decimal? d) => d?.ToString(CultureInfo.InvariantCulture) ?? "";
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test tests/SignalBot.UnitTests -c Release --filter "FullyQualifiedName~ReportWriterTests"`
Expected: PASS (2 tests). (If `"totalSignals": 1` spacing differs from `System.Text.Json` indented output, adjust the test assertion to match `WriteIndented` formatting — it emits `"totalSignals": 1`.)

- [ ] **Step 5: Implement `Program` (CLI)**

Create `src/SignalBot.Replay/Program.cs`:

```csharp
using System.Globalization;
using SignalBot.Replay;

string? Get(string name)
{
    for (int i = 0; i < args.Length - 1; i++)
        if (args[i] == name) return args[i + 1];
    return null;
}

string fixture = Get("--fixture") ?? throw new ArgumentException("--fixture required");
string levels  = Get("--levels")  ?? throw new ArgumentException("--levels required");
string symbol  = Get("--symbol")  ?? "NQ";
decimal tick   = decimal.Parse(Get("--tick") ?? "0.25", CultureInfo.InvariantCulture);
int maxDist    = int.Parse(Get("--max-distance-ticks") ?? "20", CultureInfo.InvariantCulture);
int horizonMin = int.Parse(Get("--horizon-min") ?? "5", CultureInfo.InvariantCulture);
string outDir  = Get("--out") ?? "reports";

Directory.CreateDirectory(outDir);
string stem = Path.GetFileNameWithoutExtension(fixture);

var result = new ReplayRunner().Run(fixture, levels, symbol, tick, maxDist, TimeSpan.FromMinutes(horizonMin));

string csv = Path.Combine(outDir, stem + ".signals.csv");
string sum = Path.Combine(outDir, stem + ".summary.json");
ReportWriter.WriteCsv(result, csv);
ReportWriter.WriteSummary(result, sum);

Console.WriteLine($"Signals: {result.Signals.Count}");
Console.WriteLine($"CSV:     {csv}");
Console.WriteLine($"Summary: {sum}");
return 0;
```

- [ ] **Step 6: Create the levels template**

Create `config/nq-levels.template.json`:

```json
{
  "date": "2026-06-22",
  "levels": [
    { "source_symbol": "NDX", "trade_symbol": "NQ", "level": 21500.00, "type": "CALL_WALL", "bias": "RESISTANCE", "strength": 8, "notes": "fill in real GEX levels" },
    { "source_symbol": "NDX", "trade_symbol": "NQ", "level": 21000.00, "type": "PUT_WALL", "bias": "SUPPORT", "strength": 8, "notes": "" }
  ]
}
```

- [ ] **Step 7: Build the project + commit**

Run: `dotnet build src/SignalBot.Replay -c Release`
Expected: Build succeeded.

```bash
git add src/SignalBot.Replay/ReportWriter.cs src/SignalBot.Replay/Program.cs config/nq-levels.template.json tests/SignalBot.UnitTests/Replay/ReportWriterTests.cs
git commit -m "feat(replay): CSV + summary report writer and CLI entrypoint"
```

---

## Task 5: Python DBN → JSONL converter

**Files:**
- Create: `tools/backtest/dbn_to_fixture.py`
- Create: `tools/backtest/test_dbn_to_fixture.py`
- Create: `tools/backtest/requirements.txt`

**Interfaces:**
- Produces: pure function `diff_book(prev, curr) -> list[dict]` (prev/curr are `{"Bid": {price: size}, "Ask": {price: size}}`); returns `level2` event dicts for changed prices.
- Produces: CLI `python dbn_to_fixture.py <in.dbn.zst> --symbol NQ --out <out.jsonl> [--instrument-id N] [--start ISO] [--end ISO]`.

- [ ] **Step 1: Create requirements + install**

Create `tools/backtest/requirements.txt`:

```
databento>=0.40
```

Run: `python -m pip install -r tools/backtest/requirements.txt`
Expected: databento installed.

- [ ] **Step 2: Write the failing unit test (pure diff logic)**

Create `tools/backtest/test_dbn_to_fixture.py`:

```python
from dbn_to_fixture import diff_book

def test_diff_emits_add_update_delete():
    prev = {"Bid": {21050.00: 10}, "Ask": {21050.25: 5}}
    curr = {"Bid": {21050.00: 12, 21049.75: 8}, "Ask": {}}
    evs = diff_book(prev, curr)
    kinds = {(e["side"], e["action"], e["price"]) for e in evs}
    assert ("Bid", "Update", 21050.00) in kinds   # size changed 10 -> 12
    assert ("Bid", "Add", 21049.75) in kinds       # new level
    assert ("Ask", "Delete", 21050.25) in kinds    # removed
    assert all(e["kind"] == "level2" for e in evs)

def test_diff_no_change_is_empty():
    book = {"Bid": {21050.00: 10}, "Ask": {21050.25: 5}}
    assert diff_book(dict(Bid=dict(book["Bid"]), Ask=dict(book["Ask"])), book) == []
```

- [ ] **Step 3: Run test to verify it fails**

Run: `cd tools/backtest && python -m pytest test_dbn_to_fixture.py -q`
Expected: FAIL — `ModuleNotFoundError` / `diff_book` undefined. (Install pytest if missing: `python -m pip install pytest`.)

- [ ] **Step 4: Implement the converter**

Create `tools/backtest/dbn_to_fixture.py`:

```python
"""Convert a Databento MBP-10 DBN(.zst) file to the engine's JSONL session fixture.

Emits one `snapshot` (and on book resets), then incremental `level2` diffs and
`trade` events for the chosen front-month instrument. Off the hot path; not used
by the bot at runtime.
"""
import argparse
import json
import sys
from datetime import datetime, timezone

PRICE_SCALE = 1e-9  # DBN fixed-point integer price -> float


def diff_book(prev, curr):
    """Emit level2 events for prices that changed between prev and curr books.
    Books are {"Bid": {price: size}, "Ask": {price: size}}."""
    events = []
    for side in ("Bid", "Ask"):
        p, c = prev[side], curr[side]
        for price, size in c.items():
            if price not in p:
                events.append(_l2(side, "Add", price, size))
            elif p[price] != size:
                events.append(_l2(side, "Update", price, size))
        for price in p:
            if price not in c:
                events.append(_l2(side, "Delete", price, 0))
    return events


def _l2(side, action, price, size):
    return {"kind": "level2", "side": side, "action": action,
            "price": round(price, 6), "size": int(size)}


def _ts(ns):
    return datetime.fromtimestamp(ns / 1e9, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%f")[:-3] + "Z"


def _levels_to_book(rec):
    """Top-10 book from an MBP-10 record's levels[] (drop empty/zero-size prices)."""
    bid, ask = {}, {}
    for lvl in rec.levels:
        if lvl.bid_sz > 0 and lvl.bid_px > 0:
            bid[round(lvl.bid_px * PRICE_SCALE, 6)] = int(lvl.bid_sz)
        if lvl.ask_sz > 0 and lvl.ask_px > 0:
            ask[round(lvl.ask_px * PRICE_SCALE, 6)] = int(lvl.ask_sz)
    return {"Bid": bid, "Ask": ask}


def _aggressor(side_char):
    # Databento `side` for a trade = aggressor side. 'B' buy, 'A' sell, else unknown.
    return {"B": "Buy", "A": "Sell"}.get(side_char, "Unknown")


def pick_front_month(store, symbol_filter):
    """Pass 1: instrument_id with the most trade volume = front month."""
    vol = {}
    for rec in store:
        if getattr(rec, "action", "") == "T":
            iid = rec.instrument_id
            vol[iid] = vol.get(iid, 0) + int(rec.size)
    if not vol:
        raise SystemExit("No trade records found to pick a front month.")
    iid = max(vol, key=vol.get)
    return iid, vol[iid]


def convert(in_path, out_path, symbol, instrument_id, start_ns, end_ns):
    import databento as db
    store = db.DBNStore.from_file(in_path)

    if instrument_id is None:
        instrument_id, vol = pick_front_month(store, symbol)
        mapping = ""
        try:
            mapping = store.symbology_map.get(instrument_id, "")  # best effort
        except Exception:
            pass
        print(f"front-month instrument_id={instrument_id} volume={vol} symbol={mapping}", file=sys.stderr)

    prev_book = None
    seq = 0
    written = 0
    with open(out_path, "w") as out:
        for rec in store:
            if rec.instrument_id != instrument_id:
                continue
            ts = rec.ts_event
            if start_ns and ts < start_ns:
                continue
            if end_ns and ts > end_ns:
                break

            action = getattr(rec, "action", "")
            feed = _ts(rec.ts_event)
            recv = _ts(getattr(rec, "ts_recv", rec.ts_event))
            curr = _levels_to_book(rec)

            if prev_book is None or action == "R":
                seq += 1
                out.write(json.dumps({
                    "kind": "snapshot", "symbol": symbol, "feedTimeUtc": feed,
                    "recvTimeUtc": recv, "sequence": seq,
                    "bids": [{"price": p, "size": s} for p, s in sorted(curr["Bid"].items(), reverse=True)],
                    "asks": [{"price": p, "size": s} for p, s in sorted(curr["Ask"].items())],
                }) + "\n")
                written += 1
            else:
                for ev in diff_book(prev_book, curr):
                    seq += 1
                    ev.update({"symbol": symbol, "feedTimeUtc": feed, "recvTimeUtc": recv, "sequence": seq})
                    out.write(json.dumps(ev) + "\n")
                    written += 1

            if action == "T":
                seq += 1
                bid = max(curr["Bid"]) if curr["Bid"] else 0.0
                ask = min(curr["Ask"]) if curr["Ask"] else 0.0
                out.write(json.dumps({
                    "kind": "trade", "symbol": symbol, "feedTimeUtc": feed, "recvTimeUtc": recv,
                    "sequence": seq, "price": round(rec.price * PRICE_SCALE, 6), "size": int(rec.size),
                    "aggressor": _aggressor(getattr(rec, "side", "N")), "bestBid": bid, "bestAsk": ask,
                }) + "\n")
                written += 1

            prev_book = curr

    print(f"wrote {written} events to {out_path}", file=sys.stderr)


def _parse_iso_ns(s):
    if not s:
        return None
    return int(datetime.fromisoformat(s.replace("Z", "+00:00")).timestamp() * 1e9)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("input")
    ap.add_argument("--symbol", default="NQ")
    ap.add_argument("--out", required=True)
    ap.add_argument("--instrument-id", type=int, default=None)
    ap.add_argument("--start", default=None, help="UTC ISO, inclusive")
    ap.add_argument("--end", default=None, help="UTC ISO, exclusive")
    a = ap.parse_args()
    convert(a.input, a.out, a.symbol, a.instrument_id, _parse_iso_ns(a.start), _parse_iso_ns(a.end))


if __name__ == "__main__":
    main()
```

- [ ] **Step 5: Run unit test to verify it passes**

Run: `cd tools/backtest && python -m pytest test_dbn_to_fixture.py -q`
Expected: PASS (2 tests).

- [ ] **Step 6: Commit**

```bash
git add tools/backtest/dbn_to_fixture.py tools/backtest/test_dbn_to_fixture.py tools/backtest/requirements.txt
git commit -m "feat(backtest): DBN MBP-10 -> JSONL fixture converter"
```

---

## Task 6: End-to-end acceptance on real data

**Files:** none (verification task using real data + user-provided levels).

- [ ] **Step 1: Convert a slice of session 1**

The RTH-ish window for 2026-06-22 (from `metadata.json`, ts 1782133200e9 = 2026-06-22T13:00:00Z onward). Convert just the first 30 minutes to keep it fast:

Run:
```bash
python tools/backtest/dbn_to_fixture.py backtestdata/glbx-mdp3-20260622.mbp-10.dbn.zst \
  --symbol NQ --out fixtures/nq-2026-06-22.jsonl \
  --start 2026-06-22T13:30:00Z --end 2026-06-22T14:00:00Z
```
Expected (stderr): a `front-month instrument_id=… volume=…` line and `wrote N events`. Confirm the printed front-month looks like the active NQ contract.

- [ ] **Step 2: Validate the fixture parses in C#**

Run a one-off: build `SignalBot.Replay`, then run it pointed at the slice with a throwaway level placed where price actually trades (read the first snapshot's mid from the file and set one RESISTANCE level there) to confirm the whole path executes without error:

```bash
dotnet build src/SignalBot.Replay -c Release
dotnet run --project src/SignalBot.Replay -c Release -- \
  --fixture fixtures/nq-2026-06-22.jsonl --levels config/nq-levels.template.json \
  --symbol NQ --out reports
```
Expected: `Signals: N`, a CSV + summary path printed, no exceptions. (N may be 0 if no template level sits near price — that is acceptable; the point is the pipeline runs end to end.)

- [ ] **Step 3: Aggressor polarity sanity check**

Open `fixtures/nq-2026-06-22.jsonl`, find several `trade` lines, and confirm: trades tagged `"aggressor":"Buy"` print at/above the prevailing `bestAsk` and `"Sell"` at/below `bestBid` for the majority. If polarity is inverted, swap the `_aggressor` mapping in `dbn_to_fixture.py` and re-run. Document the confirmed mapping in a one-line comment.

- [ ] **Step 4: Run with the user's real levels**

Replace `config/nq-levels.template.json` values with the real NQ GEX/options levels for 2026-06-22 (user provides), then convert the full session and run:

```bash
python tools/backtest/dbn_to_fixture.py backtestdata/glbx-mdp3-20260622.mbp-10.dbn.zst --symbol NQ --out fixtures/nq-2026-06-22.jsonl
dotnet run --project src/SignalBot.Replay -c Release -- --fixture fixtures/nq-2026-06-22.jsonl --levels config/nq-levels.json --symbol NQ --out reports
```
Expected: a populated `reports/nq-2026-06-22.signals.csv` + `reports/nq-2026-06-22.summary.json`. Review signal count, win rate, MFE/MAE.

- [ ] **Step 5: Full suite green + commit artifacts**

Run: `dotnet test SignalBot.sln -c Release`
Expected: all tests pass (existing 348 + new).

```bash
git add fixtures/.gitignore   # ignore large generated fixtures/reports; keep dirs
git commit -m "chore(backtest): end-to-end replay verified on NQ 2026-06-22"
```

Add `fixtures/` and `reports/` to `.gitignore` (large generated artifacts) before committing.

---

## Self-Review

**Spec coverage:**
- §4 converter → Task 5. §5 fixture extension → Task 1. §6 runner (engine wiring, streaming, event-time clock, NQ config, outcome eval) → Tasks 2+3. §7 levels file → Task 4 Step 6. §8 outputs → Task 4. §9 testing → Tasks 1/2/3/5 tests. §10 out-of-scope respected (front-month only, no sweeps, no app UI). §11 risks: aggressor polarity → Task 6 Step 3; "levels are the gate" → summary reports counts, Task 6 accepts 0 signals; converter size/runtime → `--start/--end` slice in Task 5/6.

**Placeholder scan:** No "TBD"/"add error handling"/"similar to". Two `NOTE for implementer` blocks point at the authoritative compiling reference (`ReplayHarness.cs`) for exact type/ctor names rather than guessing — this is a deliberate safeguard, not a placeholder.

**Type consistency:** `ReplayOutcome(MfeTicks, MaeTicks, Result, SecondsToResult)`, `SignalRow(Signal, Outcome)`, `ReplayResult(Signals)`, `ReplayRunner.Run(...)`, `ReplayConfig.Build(...)`, `SessionFixtureReader.StreamFile`, `diff_book` — names used consistently across tasks 2/3/4 and the converter.
