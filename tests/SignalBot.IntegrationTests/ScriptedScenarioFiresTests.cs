using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FluentAssertions;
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
using Xunit;

namespace SignalBot.IntegrationTests;

/// <summary>
/// Regression guard for the live fake-feed demo path. The pre-existing pipeline/golden
/// tests proved firing only with a <c>ScriptedAbsorption</c> double AND a manually
/// pre-seeded book — masking the fact that the production wiring uses the REAL
/// <see cref="AbsorptionEngine"/> with an empty book, so the scripted scenario could
/// never fire (Quote/Trade events do not populate the engine's OrderBook; only the
/// scenario's opening SnapshotEvent does). This test drives the real engine with NO
/// pre-seed under PRODUCTION-strength gates (ES min aggressive volume 500, min liquidity
/// 6.0, min final score 7.5) and asserts the SHORT actually fires.
/// </summary>
public class ScriptedScenarioFiresTests
{
    private sealed class NullSnapshotRepo : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task ScriptedBuyersNotRewarded_RealEngine_NoPreSeed_FiresShortUnderProductionGates()
    {
        const decimal levelPrice = 6425.00m;
        const decimal tick = 0.25m;

        var level = new OptionsLevel
        {
            Id = Guid.NewGuid(), Source = "manual", SourceSymbol = "SPX", TradeSymbol = "ES",
            LevelPrice = levelPrice, LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 9,
            Notes = "", ValidFromUtc = new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc), ValidUntilUtc = null,
        };

        var clock = new EventDrivenClock();
        clock.Advance(new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc));
        var cache = new LevelCache(clock);
        cache.Replace(new List<OptionsLevel> { level });

        // Production-strength config (mirrors appsettings.json Engine section).
        var absorptionCfg = new AbsorptionConfig
        {
            WindowMs = 5_000, ContextWindowMs = 30_000, MaxRewardTicks = 4, DepthNearTicks = 4,
            MinAggressiveVolume = new Dictionary<string, int> { ["ES"] = 500 },
            LargeTradeThreshold = new Dictionary<string, int> { ["ES"] = 50 },
        };
        var liquidityCfg = new LiquidityConfig
        {
            ReloadWeight = 0.4, PullPenaltyWeight = 0.1, DepthPersistenceWeight = 0.3,
            ImbalanceWeight = 0.2, MinLiquidityScore = 6.0,
        };
        var inst = new InstrumentConfig { Symbol = "ES", TickSize = tick, MaxDistanceTicks = 20, TargetRatio = 2.0 };

        var cfg = new SignalEngineConfig
        {
            Absorption = absorptionCfg,
            Liquidity = liquidityCfg,
            Thresholds = new SignalThresholds
            {
                Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
                MinFinalScore = 7.5, CooldownSeconds = 120, MaxSignalsPerSymbolPerDay = 10,
            },
            LevelsFilter = new LevelsFilterConfig
            {
                MaxDistanceTicks = new Dictionary<string, int> { ["ES"] = 20 },
                MinLevelStrength = 1, MaxLevelAgeMinutes = 0,
            },
            Instruments = new Dictionary<string, InstrumentConfig> { ["ES"] = inst },
            TimezoneId = "America/New_York",
        };

        // REAL engine, REAL AbsorptionEngine, empty book — exactly as AddFakeFeedPipeline wires it.
        var book = new OrderBook(tick, depthLevels: 20);
        var absorption = new AbsorptionEngine(book, clock, absorptionCfg, liquidityCfg, inst);

        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();
        var input = Channel.CreateUnbounded<MarketDataEvent>();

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
            () => FeedHealthState.Connected);

        await using var adapter = FakeMarketDataAdapter.ScriptedBuyersNotRewarded("ES", levelPrice);
        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);
        await foreach (var ev in adapter.Events.ReadAllAsync())
            input.Writer.TryWrite(ev);
        input.Writer.Complete();

        // No book pre-seed: the scenario's opening SnapshotEvent must populate it.
        await new ProcessingLoop(input.Reader, clock, engine).RunAsync(CancellationToken.None);

        engine.EmittedForTest.Should().ContainSingle("the scripted scenario must fire exactly one SHORT");
        var s = engine.EmittedForTest[0];
        s.Symbol.Should().Be("ES");
        s.Direction.Should().Be(SignalDirection.Short);
        s.SetupType.Should().Be(SetupType.BuyersNotRewarded);
        s.LevelPrice.Should().Be(levelPrice);
        s.FinalScore.Should().BeGreaterThanOrEqualTo(7.5);
        s.LiquidityScore.Should().BeGreaterThanOrEqualTo(6.0);
        s.AlertText.Should().EndWith("Manual confirmation required.");
    }
}
