using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FluentAssertions;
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
using Xunit;

namespace SignalBot.IntegrationTests;

public class FakeFeedPipelineTests
{
    private sealed class CapturingSignalRepo : ISignalRepository
    {
        public readonly List<TradingSignal> Inserted = new();
        public Task InsertAsync(TradingSignal s, CancellationToken ct) { Inserted.Add(s); return Task.CompletedTask; }
        public Task<IReadOnlyList<SignalRow>> QueryAsync(SignalFilter f, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<SignalRow>)new List<SignalRow>());
        public Task<SignalRow?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult<SignalRow?>(null);
    }

    private sealed class NullSnapshotRepo : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }

    // Scripted absorption that fires on any trade within proximity of a level.
    private sealed class ScriptedAbsorption : AbsorptionEngine
    {
        private readonly OptionsLevel _level;
        private readonly int _maxDistanceTicks;
        private readonly decimal _tickSize;

        public ScriptedAbsorption(OptionsLevel level, int maxDistanceTicks = 12, decimal tickSize = 0.25m)
        {
            _level = level;
            _maxDistanceTicks = maxDistanceTicks;
            _tickSize = tickSize;
        }

        public override AbsorptionEvent? Evaluate(OptionsLevel level, MarketDataEvent ev, DateTime now)
        {
            if (ev is not TradeEvent trade)
                return null;
            if (!string.Equals(level.TradeSymbol, trade.Symbol, StringComparison.Ordinal))
                return null;
            int dist = Math.Abs(Px.FromPrice(trade.Price, _tickSize).Ticks -
                                Px.FromPrice(level.LevelPrice, _tickSize).Ticks);
            if (dist > _maxDistanceTicks)
                return null;

            return new AbsorptionEvent
            {
                Symbol = trade.Symbol, Level = level, SetupType = SetupType.BuyersNotRewarded,
                Direction = SignalDirection.Short,
                AggBuyVolume5s = 100, AggSellVolume5s = 10,
                AggBuyVolume30s = 200, AggSellVolume30s = 20,
                LargeBuyCount = 1, LargeSellCount = 0,
                MaxFavorableMoveTicks = 2, MaxAdverseMoveTicks = 5,
                BidDepthNear = 300, AskDepthNear = 900, BookImbalance = -0.5m,
                DistanceToLevelTicks = dist,
                ReloadApproximationScore = 7, PullApproximationScore = 1,
                DepthPersistenceScore = 8, LiquidityScore = 8.0,
                ReferencePrice = Px.FromPrice(trade.Price, _tickSize),
                FeedTimeUtc = now
            };
        }
    }

    [Fact]
    public async Task FakeFeed_ScriptedAbsorption_ProducesRepositoryRowAndWsFrame()
    {
        const decimal levelPrice = 6425.00m;
        const decimal tick = 0.25m;
        var level = new OptionsLevel
        {
            Id = Guid.NewGuid(), Source = "manual", SourceSymbol = "SPX", TradeSymbol = "ES",
            LevelPrice = levelPrice, LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 9,
            Notes = "", ValidFromUtc = new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), ValidUntilUtc = null,
        };

        var clock = new EventDrivenClock();
        var cache = new LevelCache(clock);
        cache.Replace(new List<OptionsLevel> { level });

        var input = Channel.CreateUnbounded<MarketDataEvent>();
        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();

        var book = new OrderBook();
        // Pre-seed the book so the HealthGate sees a sane 1-tick spread.
        // The fake adapter only emits QuoteEvents (not snapshots), so the
        // engine's internal book-update path won't populate it.
        book.ApplySnapshot(new SnapshotEvent("ES", new DateTime(2026, 6, 28, 14, 59, 59, DateTimeKind.Utc),
            new DateTime(2026, 6, 28, 14, 59, 59, DateTimeKind.Utc), 0,
            new[] { new DepthLevel(levelPrice - 0.25m, 120) },
            new[] { new DepthLevel(levelPrice, 800) }));

        var cfg = new SignalEngineConfig
        {
            Thresholds = new SignalThresholds
            {
                Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
                MinFinalScore = 7.5, CooldownSeconds = 300, MaxSignalsPerSymbolPerDay = 100,
                TargetRatio = new Dictionary<string, double> { ["ES"] = 50.0 }
            },
            LevelsFilter = new LevelsFilterConfig
            {
                MaxDistanceTicks = new Dictionary<string, int> { ["ES"] = 12 },
                MinLevelStrength = 1, MaxLevelAgeMinutes = 0
            },
            Instruments = new Dictionary<string, InstrumentConfig>
            {
                ["ES"] = new() { Symbol = "ES", TickSize = tick, MaxDistanceTicks = 12, TargetRatio = 50.0 }
            },
            TimezoneId = "America/New_York"
        };

        var engine = new SignalEngine(
            clock, book,
            new ScriptedAbsorption(level),
            cache,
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

        // Pump the scripted scenario into the input channel.
        await using var adapter = SignalBot.MarketData.FakeMarketDataAdapter.ScriptedBuyersNotRewarded("ES", levelPrice);
        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);
        await foreach (var ev in adapter.Events.ReadAllAsync())
            input.Writer.TryWrite(ev);
        input.Writer.Complete();

        // Run the loop (drains input, completes) then the journal writer.
        await new ProcessingLoop(input.Reader, clock, engine).RunAsync(CancellationToken.None);
        journal.Writer.Complete();
        var repo = new CapturingSignalRepo();
        await new JournalWriter(journal.Reader, repo, NullLogger<JournalWriter>.Instance).RunAsync(CancellationToken.None);

        // Assert: a signal row was persisted and a signal ws frame was produced.
        repo.Inserted.Should().ContainSingle();
        repo.Inserted[0].Symbol.Should().Be("ES");
        repo.Inserted[0].Direction.Should().Be(SignalDirection.Short);
        repo.Inserted[0].FinalScore.Should().BeGreaterThanOrEqualTo(7.5);

        ws.Writer.Complete();
        var wsFrames = new List<WsMessage>();
        await foreach (var m in ws.Reader.ReadAllAsync())
            wsFrames.Add(m);
        wsFrames.Should().ContainSingle().Which.Should().BeOfType<SignalEngineWsMessage>()
            .Which.Signal.Symbol.Should().Be("ES");
    }
}
