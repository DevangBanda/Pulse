using System.Threading.Channels;
using FluentAssertions;
using SignalBot.Absorption;
using SignalBot.Core.Channels;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Levels;
using SignalBot.MarketData;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.IntegrationTests;

public class SignalEngineTests
{
    private static readonly DateTime T = new(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);
    private const decimal Tick = 0.25m;

    private sealed class TestClock : IClock
    {
        public DateTime UtcNow { get; private set; } = T;
        public void Advance(DateTime feedTimeUtc) { if (feedTimeUtc > UtcNow) UtcNow = feedTimeUtc; }
    }

    private sealed class NullSnapshotRepo : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }

    // Test double for the 0.3 AbsorptionEngine: returns a scripted event for the
    // first matching level, else null. (The real engine is exercised in golden tests.)
    private sealed class StubbedAbsorption : AbsorptionEngine
    {
        public AbsorptionEvent? Next;
        public override AbsorptionEvent? Evaluate(OptionsLevel level, MarketDataEvent ev, DateTime now) => Next;
    }

    private static OptionsLevel ResistanceLevel() => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = 6000.00m,
        LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 9,
        ValidFromUtc = T.AddHours(-1)
    };

    private static AbsorptionEvent BuyersNotRewarded(OptionsLevel lvl, double rewardFailureRatio)
    {
        // choose volumes so reward_failure_ratio = aggBuy / max(1, favMove) matches target.
        long aggBuy = (long)(rewardFailureRatio * 2); // favMove 2 → ratio = aggBuy/2
        return new AbsorptionEvent
        {
            Symbol = "ES", Level = lvl, SetupType = SetupType.BuyersNotRewarded,
            Direction = SignalDirection.Short,
            AggBuyVolume5s = aggBuy, AggSellVolume5s = 100,
            AggBuyVolume30s = aggBuy * 2, AggSellVolume30s = 300,
            LargeBuyCount = 4, LargeSellCount = 1,
            MaxFavorableMoveTicks = 2, MaxAdverseMoveTicks = 5,
            BidDepthNear = 300, AskDepthNear = 900, BookImbalance = -0.5m,
            DistanceToLevelTicks = 2,
            ReloadApproximationScore = 7, PullApproximationScore = 1,
            DepthPersistenceScore = 8, LiquidityScore = 8.0,
            ReferencePrice = Px.FromPrice(6000.50m, Tick),
            FeedTimeUtc = T
        };
    }

    private static SignalEngineConfig Config(double minFinal = 7.5, int cooldown = 120, int cap = 10) => new()
    {
        Thresholds = new SignalThresholds
        {
            Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
            MinFinalScore = minFinal, CooldownSeconds = cooldown, MaxSignalsPerSymbolPerDay = cap,
            TargetRatio = new Dictionary<string, double> { ["ES"] = 50.0 }
        },
        LevelsFilter = new LevelsFilterConfig
        {
            MaxDistanceTicks = new Dictionary<string, int> { ["ES"] = 12 },
            MinLevelStrength = 5, MaxLevelAgeMinutes = 0
        },
        Instruments = new Dictionary<string, InstrumentConfig>
        {
            ["ES"] = new() { Symbol = "ES", TickSize = Tick, MaxDistanceTicks = 12, TargetRatio = 50.0 }
        },
        TimezoneId = "America/New_York"
    };

    private sealed class LevelCacheStub : LevelCache
    {
        private readonly IReadOnlyList<OptionsLevel> _levels;
        public LevelCacheStub(IReadOnlyList<OptionsLevel> levels) => _levels = levels;
        public override IReadOnlyList<OptionsLevel> ActiveLevels => _levels;
    }

    private static (SignalEngine engine, StubbedAbsorption abs, Channel<JournalMsg> j,
        Channel<AlertMessage> a, Channel<WsMessage> w, FeedHealthState[] health) Build(
        SignalEngineConfig cfg, OptionsLevel level)
    {
        var clock = new TestClock();
        var book = new OrderBook();
        // Seed a sane 1-tick book at the level so the HealthGate passes.
        book.ApplySnapshot(new SnapshotEvent("ES", T, T, 0,
            new[] { new DepthLevel(6000.00m, 120) }, new[] { new DepthLevel(6000.25m, 90) }));
        var abs = new StubbedAbsorption();
        var levels = new LevelCacheStub(new[] { level });
        var j = Channel.CreateUnbounded<JournalMsg>();
        var a = Channel.CreateUnbounded<AlertMessage>();
        var w = Channel.CreateUnbounded<WsMessage>();
        var health = new[] { FeedHealthState.Connected };

        var engine = new SignalEngine(
            clock, book, abs, levels,
            new LevelProximityTrigger(),
            new AbsoluteThresholdFeatureSource(),
            new SignalScorer(),
            new CooldownFilter(),
            new DailyCapFilter(),
            new HealthGate(),
            new SignalReferenceCalculator(),
            new OutcomeTracker(new NullSnapshotRepo(), clock),
            cfg, j.Writer, a.Writer, w.Writer,
            () => health[0]);

        return (engine, abs, j, a, w, health);
    }

    private static TradeEvent Trade(DateTime feedTime, decimal price = 6000.50m) =>
        new("ES", feedTime, feedTime, 1, price, 1, AggressorSide.Buy, 6000.00m, 6000.25m);

    [Fact]
    public void Above_gate_absorption_emits_signal_to_all_channels()
    {
        var lvl = ResistanceLevel();
        var (engine, abs, j, a, w, _) = Build(Config(minFinal: 7.5), lvl);
        // ratio 50 → absorption 10; strength 9; liquidity 8; context 5 →
        // 0.35*9 + 0.40*10 + 0.15*8 + 0.10*5 = 3.15+4+1.2+0.5 = 8.85 ≥ 7.5
        abs.Next = BuyersNotRewarded(lvl, rewardFailureRatio: 50.0);

        engine.OnEvent(Trade(T.AddSeconds(1)));

        engine.EmittedForTest.Should().HaveCount(1);
        var sig = engine.EmittedForTest[0];
        sig.Symbol.Should().Be("ES");
        sig.Direction.Should().Be(SignalDirection.Short);
        sig.SetupType.Should().Be(SetupType.BuyersNotRewarded);
        sig.FinalScore.Should().BeApproximately(8.85, 1e-9);

        j.Reader.TryRead(out var jmsg).Should().BeTrue();
        jmsg.Should().BeOfType<SignalJournalMsg>();
        a.Reader.TryRead(out _).Should().BeTrue();
        w.Reader.TryRead(out _).Should().BeTrue();
    }

    [Fact]
    public void Below_gate_records_watch_and_emits_no_alert()
    {
        var lvl = ResistanceLevel();
        var (engine, abs, j, a, w, _) = Build(Config(minFinal: 9.5), lvl); // raise gate above 8.85
        abs.Next = BuyersNotRewarded(lvl, rewardFailureRatio: 50.0);

        engine.OnEvent(Trade(T.AddSeconds(1)));

        engine.EmittedForTest.Should().BeEmpty("score below gate");
        engine.WatchCount.Should().Be(1, "below-gate absorption is recorded as a watch");
        a.Reader.TryRead(out _).Should().BeFalse("no alert below gate");
    }

    [Fact]
    public void Far_from_level_does_nothing_and_never_calls_absorption()
    {
        var lvl = ResistanceLevel();
        var (engine, abs, _, _, _, _) = Build(Config(), lvl);
        abs.Next = BuyersNotRewarded(lvl, 50.0); // would fire if reached
        // price 50 ticks away (6012.50) → proximity false (max 12)
        engine.OnEvent(Trade(T.AddSeconds(1), price: 6012.50m));
        engine.EmittedForTest.Should().BeEmpty();
    }

    [Fact]
    public void Cooldown_blocks_second_signal_within_window()
    {
        var lvl = ResistanceLevel();
        var (engine, abs, _, _, _, _) = Build(Config(minFinal: 7.5, cooldown: 120), lvl);
        abs.Next = BuyersNotRewarded(lvl, 50.0);

        engine.OnEvent(Trade(T.AddSeconds(1)));
        engine.OnEvent(Trade(T.AddSeconds(60))); // within 120s
        engine.EmittedForTest.Should().HaveCount(1, "second signal cooled down");
    }

    [Fact]
    public void Daily_cap_blocks_after_max()
    {
        var lvl = ResistanceLevel();
        var (engine, abs, _, _, _, _) = Build(Config(minFinal: 7.5, cooldown: 0, cap: 2), lvl);
        abs.Next = BuyersNotRewarded(lvl, 50.0);

        engine.OnEvent(Trade(T.AddSeconds(1)));
        engine.OnEvent(Trade(T.AddSeconds(2)));
        engine.OnEvent(Trade(T.AddSeconds(3))); // 3rd exceeds cap 2
        engine.EmittedForTest.Should().HaveCount(2);
    }

    [Fact]
    public void Health_gate_suppresses_when_not_connected()
    {
        var lvl = ResistanceLevel();
        var (engine, abs, _, a, _, health) = Build(Config(minFinal: 7.5), lvl);
        abs.Next = BuyersNotRewarded(lvl, 50.0);
        health[0] = FeedHealthState.Degraded;

        engine.OnEvent(Trade(T.AddSeconds(1)));
        engine.EmittedForTest.Should().BeEmpty("degraded feed suppresses emission");
        a.Reader.TryRead(out _).Should().BeFalse();
    }
}
