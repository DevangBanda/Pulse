using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using SignalBot.Absorption;
using SignalBot.App;
using SignalBot.Core.Channels;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Levels;
using SignalBot.MarketData;
using SignalBot.Signals;

namespace SignalBot.GoldenTests;

/// <summary>
/// Builds the real SignalEngine (same stack as production) and drives it
/// synchronously over a fixture session. Never uses wall-clock; all time comes
/// from event FeedTimeUtc via EventDrivenClock (02 §3, 07 §6).
/// </summary>
internal static class ReplayHarness
{
    // Same config used across all golden sessions so scores are reproducible.
    internal static SignalEngineConfig GoldenConfig() => new()
    {
        Thresholds = new SignalThresholds
        {
            Weights = new ScoringWeights
            {
                Strength   = 0.35,
                Absorption = 0.40,
                Liquidity  = 0.15,
                Context    = 0.10
            },
            MinFinalScore = 7.5,
            CooldownSeconds = 120,
            MaxSignalsPerSymbolPerDay = 100,
            TargetRatio = new Dictionary<string, double> { ["ES"] = 50.0 }
        },
        LevelsFilter = new LevelsFilterConfig
        {
            MaxDistanceTicks = new Dictionary<string, int> { ["ES"] = 12 },
            MinLevelStrength = 1,
            MaxLevelAgeMinutes = 0
        },
        Absorption = new AbsorptionConfig
        {
            WindowMs        = 5_000,
            ContextWindowMs = 30_000,
            MaxRewardTicks  = 4,
            DepthNearTicks  = 4,
            MinAggressiveVolume    = new Dictionary<string, int> { ["ES"] = 50 },
            LargeTradeThreshold    = new Dictionary<string, int> { ["ES"] = 200 }
        },
        Liquidity = new LiquidityConfig
        {
            DepthPersistenceWeight = 0.3,
            ReloadWeight           = 0.4,
            ImbalanceWeight        = 0.2,
            PullPenaltyWeight      = 0.1,
            MinLiquidityScore      = 0.0   // never gate on liquidity in tests
        },
        Instruments = new Dictionary<string, InstrumentConfig>
        {
            ["ES"] = new() { Symbol = "ES", TickSize = 0.25m, MaxDistanceTicks = 12, TargetRatio = 50.0 }
        },
        TimezoneId = "America/New_York"
    };

    private static string SessionsDir =>
        Path.Combine(AppContext.BaseDirectory, "fixtures", "sessions");

    private sealed class NullSnapshotRepo : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>
    /// Replay a named session through the real SignalEngine.
    /// Looks for {session}.jsonl and {session}.levels.json under fixtures/sessions/.
    /// Returns all emitted TradingSignals in event-time order.
    /// </summary>
    public static IReadOnlyList<TradingSignal> Run(string session)
    {
        var sessionsDir = SessionsDir;
        var sessionFile = Path.Combine(sessionsDir, session + ".jsonl");
        var levelsFile  = Path.Combine(sessionsDir, session + ".levels.json");

        return RunAsync(sessionFile, levelsFile,
            session == "degraded-feed" ? FeedHealthState.Degraded : FeedHealthState.Connected)
            .GetAwaiter().GetResult();
    }

    private static async Task<IReadOnlyList<TradingSignal>> RunAsync(
        string sessionFile, string levelsFile, FeedHealthState health)
    {
        var clock = new EventDrivenClock();
        // Seed clock before levels load so ValidFromUtc comparison works.
        clock.Advance(new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc));

        var cache     = new LevelCache(clock);
        var validator = new LevelValidator();

        if (File.Exists(levelsFile))
        {
            var provider = new ManualJsonLevelProvider(
                levelsFile, cache, validator, clock,
                NullLogger<ManualJsonLevelProvider>.Instance);
            await provider.LoadAsync(CancellationToken.None);
        }

        var config = GoldenConfig();

        // Each session gets its own AbsorptionEngine (with fresh rolling windows).
        var book       = new OrderBook(0.25m, 20);
        var absorption = new AbsorptionEngine(
            book, clock, config.Absorption, config.Liquidity,
            config.Instruments["ES"]);

        // Pre-seed the book so HealthGate sees a sane 1-tick spread from the start.
        // The fixture may only have QuoteEvents/TradeEvents (no L2 snapshots).
        book.ApplySnapshot(new SnapshotEvent("ES",
            new DateTime(2026, 6, 28, 14, 59, 59, DateTimeKind.Utc),
            new DateTime(2026, 6, 28, 14, 59, 59, DateTimeKind.Utc), 0,
            new[] { new DepthLevel(6424.75m, 120) },
            new[] { new DepthLevel(6425.00m, 800) }));

        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts  = Channel.CreateUnbounded<AlertMessage>();
        var ws      = Channel.CreateUnbounded<WsMessage>();
        var input   = Channel.CreateUnbounded<MarketDataEvent>();

        // healthProvider: degraded-feed uses Degraded so HealthGate blocks signals.
        var capturedHealth = health;

        var engine = new SignalEngine(
            clock, book, absorption,
            cache,
            new LevelProximityTrigger(),
            new AbsoluteThresholdFeatureSource(),
            new SignalScorer(),
            new CooldownFilter(),
            new DailyCapFilter(),
            new HealthGate(),
            new SignalReferenceCalculator(),
            new OutcomeTracker(new NullSnapshotRepo(), clock),
            config,
            journal.Writer, alerts.Writer, ws.Writer,
            () => capturedHealth);

        // Read all fixture events into input channel.
        await using var adapter = FakeMarketDataAdapter.FromFixture(sessionFile);
        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);
        await foreach (var ev in adapter.Events.ReadAllAsync())
        {
            if (ev is SnapshotEvent snap)
                book.ApplySnapshot(snap);
            input.Writer.TryWrite(ev);
        }
        input.Writer.Complete();

        // Drive all events through the engine synchronously on this thread.
        await new ProcessingLoop(input.Reader, clock, engine).RunAsync(CancellationToken.None);

        journal.Writer.Complete();
        return engine.EmittedForTest;
    }
}
