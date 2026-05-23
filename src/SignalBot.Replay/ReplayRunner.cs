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
