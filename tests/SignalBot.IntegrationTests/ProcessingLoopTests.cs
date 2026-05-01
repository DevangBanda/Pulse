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

public class ProcessingLoopTests
{
    // Minimal scripted absorption engine: fires a BuyersNotRewarded on any trade
    // at or near the configured level price.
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
    public async Task RunAsync_AdvancesClockBeforeEngine_AndEmitsOnTrade()
    {
        var level = new OptionsLevel
        {
            Id = Guid.NewGuid(), Source = "manual", SourceSymbol = "SPX", TradeSymbol = "ES",
            LevelPrice = 6425.00m, LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 9,
            Notes = "", ValidFromUtc = new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), ValidUntilUtc = null,
        };

        var clock = new EventDrivenClock();
        var cache = new LevelCache(clock);
        cache.Replace(new List<OptionsLevel> { level });

        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();

        var book = new OrderBook();
        var t0 = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
        book.ApplySnapshot(new SnapshotEvent("ES", t0, t0, 0,
            new[] { new DepthLevel(6424.75m, 100) }, new[] { new DepthLevel(6425.00m, 80) }));

        var cfg = new SignalEngineConfig
        {
            Thresholds = new SignalThresholds
            {
                Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
                MinFinalScore = 7.5, CooldownSeconds = 0, MaxSignalsPerSymbolPerDay = 100,
                TargetRatio = new Dictionary<string, double> { ["ES"] = 50.0 }
            },
            LevelsFilter = new LevelsFilterConfig
            {
                MaxDistanceTicks = new Dictionary<string, int> { ["ES"] = 12 },
                MinLevelStrength = 1, MaxLevelAgeMinutes = 0
            },
            Instruments = new Dictionary<string, InstrumentConfig>
            {
                ["ES"] = new() { Symbol = "ES", TickSize = 0.25m, MaxDistanceTicks = 12, TargetRatio = 50.0 }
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
            new OutcomeTracker(new NullSnapshotRepoForLoop(), clock),
            cfg, journal.Writer, alerts.Writer, ws.Writer,
            () => FeedHealthState.Connected);

        var input = Channel.CreateUnbounded<MarketDataEvent>();
        input.Writer.TryWrite(new QuoteEvent("ES", t0, t0, 1, 6424.75m, 10, 6425.00m, 20));
        input.Writer.TryWrite(new TradeEvent("ES", t0.AddSeconds(1), t0.AddSeconds(1), 2, 6425.00m, 500, AggressorSide.Buy, 6424.75m, 6425.00m));
        input.Writer.Complete();

        var loop = new ProcessingLoop(input.Reader, clock, engine);
        await loop.RunAsync(CancellationToken.None);

        clock.UtcNow.Should().Be(t0.AddSeconds(1));   // advanced from the last event
        journal.Reader.TryRead(out var jm).Should().BeTrue();
        ((SignalJournalMsg)jm!).Signal.TimestampUtc.Should().Be(t0.AddSeconds(1));
    }

    private sealed class NullSnapshotRepoForLoop : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }
}
