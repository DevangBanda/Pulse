// tests/SignalBot.IntegrationTests/Resilience/FailureTestHarness.cs
// Shared test scaffold for Milestone 0.7 resilience/failure tests (Tasks 1–8).
// Wires the REAL SignalEngine (same one live and replay use) to in-memory capture
// lists so failure tests can assert exactly which signals were emitted.
// Never touches a real socket or DB.

using System.Threading.Channels;
using FluentAssertions;
using SignalBot.Absorption;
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

namespace SignalBot.IntegrationTests.Resilience;

// ─── Harness ─────────────────────────────────────────────────────────────────

/// <summary>
/// Wires the real <see cref="SignalEngine"/> to in-memory channels so failure
/// tests can drive events and assert on emitted/suppressed signals without any
/// real I/O. Tasks 2–8 use this as their shared fixture.
/// </summary>
public sealed class FailureTestHarness
{
    private readonly SignalEngine _engine;
    private readonly Channel<JournalMsg> _journalChannel;
    private readonly Channel<AlertMessage> _alertChannel;
    private readonly Channel<WsMessage> _wsChannel;

    /// <summary>
    /// The event-driven clock shared with the engine. Tests may advance it by
    /// feeding events; failure tests can also call <see cref="EventDrivenClock.Advance"/>
    /// directly.
    /// </summary>
    public EventDrivenClock Clock { get; }

    /// <summary>All signals that passed every gate and were emitted by the engine.</summary>
    public IReadOnlyList<TradingSignal> EmittedSignals => _engine.EmittedForTest;

    /// <summary>
    /// Count of below-gate absorptions ("watch" records). The engine records a
    /// watch whenever score &lt; MinFinalScore, before the cooldown / cap / health
    /// checks. Use this to confirm suppression without a full signal.
    /// </summary>
    public int SuppressedCount => _engine.WatchCount;

    /// <summary>
    /// Optional override for the feed health state. When null, the feed is always
    /// <see cref="FeedHealthState.Connected"/>. Set before calling <see cref="Build"/>
    /// or assign to an instance if the harness is constructed via the factory.
    /// Tasks that need to simulate disconnection set this to a lambda returning
    /// <see cref="FeedHealthState.Disconnected"/>.
    /// </summary>
    public Func<FeedHealthState>? HealthProvider { get; set; }

    private FailureTestHarness(SignalEngine engine, EventDrivenClock clock,
        Channel<JournalMsg> journalChannel,
        Channel<AlertMessage> alertChannel,
        Channel<WsMessage> wsChannel)
    {
        _engine = engine;
        Clock = clock;
        _journalChannel = journalChannel;
        _alertChannel = alertChannel;
        _wsChannel = wsChannel;
    }

    /// <summary>
    /// Build a fully wired harness. Accepts optional levels and an optional config
    /// override. When <paramref name="config"/> is null, <see cref="TestConfig.Default"/>
    /// is used. When <see cref="HealthProvider"/> is null, the feed is always
    /// <see cref="FeedHealthState.Connected"/>.
    /// </summary>
    public static FailureTestHarness Build(
        IReadOnlyList<OptionsLevel> levels,
        SignalEngineConfig? config = null)
    {
        var cfg = config ?? TestConfig.Default();
        var clock = new EventDrivenClock();

        // LevelCache needs a clock for ActiveLevels expiry; we pass the same
        // EventDrivenClock so replay and live both use event timestamps.
        var levelCache = new LevelCache(clock);
        levelCache.Replace(levels);

        // The AbsorptionEngine requires per-instrument config. Pick the first
        // configured instrument (ES by default) for the shared book/engine.
        var instEntry = cfg.Instruments.Values.FirstOrDefault()
            ?? new InstrumentConfig { Symbol = "ES", TickSize = 0.25m, MaxDistanceTicks = 12 };
        var book = new OrderBook(instEntry.TickSize, depthLevels: 20);

        var absorption = new AbsorptionEngine(
            book, clock, cfg.Absorption, cfg.Liquidity, instEntry);

        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts  = Channel.CreateUnbounded<AlertMessage>();
        var ws      = Channel.CreateUnbounded<WsMessage>();

        // Use a holder array (single-element) so we can wire the closure to read
        // from the harness instance after it is constructed, breaking the cycle:
        // engine ctor needs a Func<FeedHealthState>; harness ctor needs the engine.
        FailureTestHarness[] holder = new FailureTestHarness[1];

        Func<FeedHealthState> health = () =>
            holder[0]?.HealthProvider?.Invoke() ?? FeedHealthState.Connected;

        var engine = new SignalEngine(
            clock:           clock,
            book:            book,
            absorption:      absorption,
            levels:          levelCache,
            proximity:       new LevelProximityTrigger(),
            featureSource:   new AbsoluteThresholdFeatureSource(),
            scorer:          new SignalScorer(),
            cooldown:        new CooldownFilter(),
            dailyCap:        new DailyCapFilter(),
            healthGate:      new HealthGate(),
            references:      new SignalReferenceCalculator(),
            outcomeTracker:  new OutcomeTracker(new NullSnapshotRepository(), clock),
            config:          cfg,
            journal:         journal.Writer,
            alerts:          alerts.Writer,
            ws:              ws.Writer,
            healthProvider:  health);

        holder[0] = new FailureTestHarness(engine, clock, journal, alerts, ws);
        return holder[0];
    }

    /// <summary>
    /// Feed an ordered sequence of market-data events into the engine. The engine
    /// advances <see cref="Clock"/> from each event's <c>FeedTimeUtc</c> before
    /// processing, so causality is preserved exactly as in live/replay mode.
    /// </summary>
    public void Feed(IEnumerable<MarketDataEvent> events)
    {
        foreach (var ev in events)
            _engine.OnEvent(ev);
    }

    // ── Null snapshot repo (no DB required) ──────────────────────────────────

    private sealed class NullSnapshotRepository : ISnapshotRepository
    {
        public Task InsertAsync(MarketSnapshot snapshot, CancellationToken ct) => Task.CompletedTask;
    }

    // ─── Self-tests ───────────────────────────────────────────────────────────

    public sealed class SelfTests
    {
        [Fact]
        public void Build_then_feed_empty_stream_emits_no_signals()
        {
            var harness = FailureTestHarness.Build(levels: Array.Empty<OptionsLevel>());

            harness.Feed(Array.Empty<MarketDataEvent>());

            harness.EmittedSignals.Should().BeEmpty();
            harness.SuppressedCount.Should().Be(0);
        }

        [Fact]
        public void Build_with_default_config_does_not_throw()
        {
            var act = () => FailureTestHarness.Build(
                levels: new[] { Make.Level() },
                config: TestConfig.Default());

            act.Should().NotThrow();
        }

        [Fact]
        public void Feed_single_snapshot_does_not_emit_signal()
        {
            var harness = FailureTestHarness.Build(levels: new[] { Make.Level() });

            harness.Feed(new[] { Make.Snapshot() });

            harness.EmittedSignals.Should().BeEmpty("a lone snapshot cannot trigger absorption");
        }

        [Fact]
        public void Clock_advances_with_fed_events()
        {
            var harness = FailureTestHarness.Build(levels: Array.Empty<OptionsLevel>());
            var t1 = Make.Base0.AddSeconds(5);

            harness.Feed(new[] { Make.Trade(t: t1) });

            harness.Clock.UtcNow.Should().Be(t1);
        }

        [Fact]
        public void Make_Level_defaults_are_valid()
        {
            var level = Make.Level();

            level.TradeSymbol.Should().Be("ES");
            level.LevelPrice.Should().Be(6000m);
            level.Strength.Should().Be(9);
            level.Bias.Should().Be(LevelBias.Resistance);
            level.ValidUntilUtc.Should().BeNull("default level has no expiry");
        }
    }
}

// ─── TestConfig ──────────────────────────────────────────────────────────────

/// <summary>
/// Minimal, fully-valid <see cref="SignalEngineConfig"/> used by every resilience
/// test. Failure tests receive a copy (with keyword syntax) and perturb the
/// fields they care about.
/// </summary>
public static class TestConfig
{
    /// <summary>
    /// Returns a new default config. Values are fixed by 04 §4,§5 and
    /// Foundation §Config file shapes and must not change between tasks.
    /// </summary>
    public static SignalEngineConfig Default() => new()
    {
        Thresholds = new SignalThresholds
        {
            Weights = new ScoringWeights
            {
                Strength   = 0.35,
                Absorption = 0.40,
                Liquidity  = 0.15,
                Context    = 0.10,
            },
            MinFinalScore            = 7.5,
            CooldownSeconds          = 120,
            MaxSignalsPerSymbolPerDay = 10,
        },
        Instruments = new Dictionary<string, InstrumentConfig>
        {
            ["ES"] = new() { Symbol = "ES", TickSize = 0.25m, TickValue = 12.50m, MaxDistanceTicks = 12, TargetRatio = 2.0 },
            ["NQ"] = new() { Symbol = "NQ", TickSize = 0.25m, TickValue =  5.00m, MaxDistanceTicks = 40, TargetRatio = 2.0 },
        },
        LevelsFilter = new LevelsFilterConfig
        {
            MinLevelStrength   = 1,
            MaxLevelAgeMinutes = 24 * 60,           // 24 h — effectively no expiry in tests
            MaxDistanceTicks   = new Dictionary<string, int> { ["ES"] = 12, ["NQ"] = 40 },
        },
        Absorption = new AbsorptionConfig
        {
            WindowMs        = 5_000,                // 5 s short window
            ContextWindowMs = 30_000,               // 30 s long window
            MaxRewardTicks  = 4,
            MinAggressiveVolume  = new Dictionary<string, int> { ["ES"] = 100, ["NQ"] = 50 },
            LargeTradeThreshold  = new Dictionary<string, int> { ["ES"] =  25, ["NQ"] = 15 },
        },
        Liquidity = new LiquidityConfig(),          // all defaults from Core
        TimezoneId = "America/New_York",
    };
}

// ─── Make ─────────────────────────────────────────────────────────────────────

/// <summary>
/// Factory helpers that produce strongly-typed test fixtures (levels, events)
/// with sane defaults. Sequence numbers are monotonically increasing per
/// <see cref="Make"/> instance so events fed to the engine are causally ordered.
/// </summary>
public static class Make
{
    /// <summary>Base feed time used by all factory methods (RTH open proxy).</summary>
    public static readonly DateTime Base0 = new(2026, 6, 26, 14, 30, 0, DateTimeKind.Utc);

    private static long _seq;

    private static long NextSeq() => System.Threading.Interlocked.Increment(ref _seq);

    // ── Levels ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Build an <see cref="OptionsLevel"/> with sensible defaults. <paramref name="validUntil"/>
    /// defaults to null (no expiry) so levels are always active in tests unless
    /// the test explicitly sets a past time.
    /// </summary>
    public static OptionsLevel Level(
        string       tradeSymbol = "ES",
        decimal      price       = 6000m,
        int          strength    = 9,
        LevelBias    bias        = LevelBias.Resistance,
        DateTime?    validUntil  = null) => new()
    {
        Id           = Guid.NewGuid(),
        Source       = "manual",
        SourceSymbol = tradeSymbol == "ES" ? "SPX" : "NDX",
        TradeSymbol  = tradeSymbol,
        LevelPrice   = price,
        LevelType    = "CALL_WALL",
        Bias         = bias,
        Strength     = strength,
        Notes        = "",
        ValidFromUtc  = Base0.AddHours(-1),
        ValidUntilUtc = validUntil,
    };

    // ── Events ───────────────────────────────────────────────────────────────

    /// <summary>Build a <see cref="TradeEvent"/> at the given time (defaults to <see cref="Base0"/>).</summary>
    public static TradeEvent Trade(
        string       sym     = "ES",
        decimal      price   = 6000.00m,
        int          size    = 1,
        AggressorSide agg    = AggressorSide.Buy,
        decimal      bestBid = 5999.75m,
        decimal      bestAsk = 6000.00m,
        DateTime?    t       = null)
    {
        var ts = t ?? Base0;
        return new TradeEvent(sym, ts, ts, NextSeq(), price, size, agg, bestBid, bestAsk);
    }

    /// <summary>Build a <see cref="QuoteEvent"/> at the given time (defaults to <see cref="Base0"/>).</summary>
    public static QuoteEvent Quote(
        string  sym    = "ES",
        decimal bid    = 5999.75m,
        int     bidSz  = 100,
        decimal ask    = 6000.00m,
        int     askSz  = 100,
        DateTime? t    = null)
    {
        var ts = t ?? Base0;
        return new QuoteEvent(sym, ts, ts, NextSeq(), bid, bidSz, ask, askSz);
    }

    /// <summary>Build a <see cref="SnapshotEvent"/> at the given time (defaults to <see cref="Base0"/>).</summary>
    public static SnapshotEvent Snapshot(
        string                   sym  = "ES",
        IReadOnlyList<DepthLevel>? bids = null,
        IReadOnlyList<DepthLevel>? asks = null,
        DateTime?                t    = null)
    {
        var ts = t ?? Base0;
        var b  = bids ?? new[] { new DepthLevel(5999.75m, 120) };
        var a  = asks ?? new[] { new DepthLevel(6000.00m,  90) };
        return new SnapshotEvent(sym, ts, ts, NextSeq(), b, a);
    }

    /// <summary>Build a <see cref="FeedStatusEvent"/> at the given time (defaults to <see cref="Base0"/>).</summary>
    public static FeedStatusEvent Status(
        string         sym    = "ES",
        FeedHealthState state  = FeedHealthState.Connected,
        string         reason = "",
        DateTime?      t      = null)
    {
        var ts = t ?? Base0;
        return new FeedStatusEvent(sym, ts, ts, NextSeq(), state, reason);
    }
}

