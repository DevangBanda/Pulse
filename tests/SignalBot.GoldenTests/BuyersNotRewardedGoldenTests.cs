using System;
using System.Collections.Generic;
using System.IO;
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

namespace SignalBot.GoldenTests;

public class BuyersNotRewardedGoldenTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", "sessions", name);

    private static SignalEngineConfig GoldenConfig() => new()
    {
        Thresholds = new SignalThresholds
        {
            Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
            MinFinalScore = 7.5, CooldownSeconds = 120, MaxSignalsPerSymbolPerDay = 100,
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

    // Scripted absorption: fires BuyersNotRewarded on any buy-aggressor trade near the level.
    // Deterministic — identical output for same input, enabling the round-trip assertion.
    private sealed class GoldenAbsorption : AbsorptionEngine
    {
        private readonly decimal _tickSize;
        private readonly int _maxDist;

        public GoldenAbsorption(decimal tickSize = 0.25m, int maxDist = 12)
        {
            _tickSize = tickSize;
            _maxDist = maxDist;
        }

        public override AbsorptionEvent? Evaluate(OptionsLevel level, MarketDataEvent ev, DateTime now)
        {
            if (ev is not TradeEvent trade || trade.Aggressor != AggressorSide.Buy)
                return null;
            if (!string.Equals(level.TradeSymbol, trade.Symbol, StringComparison.Ordinal))
                return null;
            int dist = Math.Abs(Px.FromPrice(trade.Price, _tickSize).Ticks -
                                Px.FromPrice(level.LevelPrice, _tickSize).Ticks);
            if (dist > _maxDist)
                return null;

            return new AbsorptionEvent
            {
                Symbol = trade.Symbol, Level = level, SetupType = SetupType.BuyersNotRewarded,
                Direction = SignalDirection.Short,
                AggBuyVolume5s = trade.Size, AggSellVolume5s = 0,
                AggBuyVolume30s = trade.Size, AggSellVolume30s = 0,
                LargeBuyCount = 1, LargeSellCount = 0,
                MaxFavorableMoveTicks = 0, MaxAdverseMoveTicks = 0,
                BidDepthNear = 120, AskDepthNear = 800, BookImbalance = -0.74m,
                DistanceToLevelTicks = dist,
                ReloadApproximationScore = 5d, PullApproximationScore = 5d,
                DepthPersistenceScore = 5d, LiquidityScore = 5.0d,
                ReferencePrice = Px.FromPrice(trade.Price, _tickSize),
                FeedTimeUtc = now
            };
        }
    }

    private sealed class NullSnapshotRepo : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }

    private static async Task<TradingSignal?> RunOnce(string levelsFile, string sessionFile)
    {
        var clock = new EventDrivenClock();
        var cache = new LevelCache(clock);
        var validator = new LevelValidator();
        clock.Advance(new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc));
        var provider = new ManualJsonLevelProvider(
            levelsFile, cache, validator, clock,
            NullLogger<ManualJsonLevelProvider>.Instance);
        await provider.LoadAsync(CancellationToken.None);

        var input = Channel.CreateUnbounded<MarketDataEvent>();
        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();
        var book = new OrderBook();
        // Pre-seed the book so the HealthGate sees a sane 1-tick spread.
        // The fixture only contains QuoteEvents and TradeEvents (no snapshots),
        // so the engine's internal book-update path won't populate it.
        book.ApplySnapshot(new SnapshotEvent("ES",
            new DateTime(2026, 6, 28, 14, 59, 59, DateTimeKind.Utc),
            new DateTime(2026, 6, 28, 14, 59, 59, DateTimeKind.Utc), 0,
            new[] { new DepthLevel(6424.75m, 120) },
            new[] { new DepthLevel(6425.00m, 800) }));

        var engine = new SignalEngine(
            clock, book,
            new GoldenAbsorption(),
            cache,
            new LevelProximityTrigger(),
            new AbsoluteThresholdFeatureSource(),
            new SignalScorer(),
            new CooldownFilter(),
            new DailyCapFilter(),
            new HealthGate(),
            new SignalReferenceCalculator(),
            new OutcomeTracker(new NullSnapshotRepo(), clock),
            GoldenConfig(),
            journal.Writer, alerts.Writer, ws.Writer,
            () => FeedHealthState.Connected);

        await using var adapter = FakeMarketDataAdapter.FromFixture(sessionFile);
        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);
        await foreach (var ev in adapter.Events.ReadAllAsync())
        {
            if (ev is SnapshotEvent snap)
                book.ApplySnapshot(snap);
            input.Writer.TryWrite(ev);
        }
        input.Writer.Complete();
        await new ProcessingLoop(input.Reader, clock, engine).RunAsync(CancellationToken.None);

        journal.Writer.Complete();
        await foreach (var m in journal.Reader.ReadAllAsync())
            if (m is SignalJournalMsg sm) return sm.Signal;
        return null;
    }

    [Fact]
    public async Task BuyersNotRewardedSession_ProducesExactExpectedSignal()
    {
        var s = await RunOnce(
            Fixture("buyers-not-rewarded.levels.json"),
            Fixture("buyers-not-rewarded.jsonl"));

        s.Should().NotBeNull();
        s!.Symbol.Should().Be("ES");
        s.Direction.Should().Be(SignalDirection.Short);
        s.SetupType.Should().Be(SetupType.BuyersNotRewarded);
        s.LevelPrice.Should().Be(6425.00m);
        s.LevelType.Should().Be("CALL_WALL");
        s.LevelStrength.Should().Be(9);
        // Score: Strength=9, Absorption=clamp(10*300/1/50,0,10)=clamp(60,0,10)=10
        //        Liquidity=5.0, Context=5.0 (neutral)
        // Final = 0.35*9 + 0.40*10 + 0.15*5 + 0.10*5 = 3.15+4+0.75+0.5 = 8.40
        s.FinalScore.Should().BeApproximately(8.40, 1e-9);
        s.AbsorptionScore.Should().Be(10.0);
        s.LiquidityScore.Should().Be(5.0);
        s.MarketContextScore.Should().Be(5.0);
        // Invalidation: Short above resistance by 8 ticks = 6425 + 8*0.25 = 6427.00
        s.Invalidation.Should().Be(6427.00m);
    }

    [Fact]
    public async Task BuyersNotRewardedSession_RunTwice_IsByteIdenticalOnLogicFields()
    {
        var a = await RunOnce(
            Fixture("buyers-not-rewarded.levels.json"),
            Fixture("buyers-not-rewarded.jsonl"));
        var b = await RunOnce(
            Fixture("buyers-not-rewarded.levels.json"),
            Fixture("buyers-not-rewarded.jsonl"));

        a.Should().NotBeNull();
        b.Should().NotBeNull();

        // Compare every logic-derived field; Id and LevelId (random per-run Guids) are excluded by design.
        (a! with { Id = Guid.Empty, LevelId = null, Features = null! })
            .Should().Be(b! with { Id = Guid.Empty, LevelId = null, Features = null! });
        a.Features.Get(FeatureKey.AggBuyVolume5s).Should().Be(b.Features.Get(FeatureKey.AggBuyVolume5s));
    }
}
