using System.Threading.Channels;
using SignalBot.Absorption;
using SignalBot.Core.Channels;
using SignalBot.Core.Config;
using SignalBot.Core.Diagnostics;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Levels;
using SignalBot.MarketData;

namespace SignalBot.Signals;

/// <summary>
/// Concrete WsMessage carrying a TradingSignal. Written by the engine on the hot
/// path; the WS broadcaster (M0.6 Task 13) maps it to the "signal" frame.
/// Defined here so the engine has a typed payload without depending on the App
/// project.
/// </summary>
public sealed record SignalEngineWsMessage(long Seq, TradingSignal Signal) : WsMessage(Seq);

/// <summary>
/// The real V0 signal engine (replaces the 0.2 stub). Runs the full 04 §1
/// pipeline on the processing thread for every event:
///   advance clock → update book → outcome horizons → proximity early-out →
///   AbsorptionEngine.Evaluate (0.3) → feature assembly (causal) → score →
///   gate (below = watch, no alert) → cooldown + daily cap → health gate →
///   emit TradingSignal to journal + alert + ws channels, and schedule outcome
///   snapshots.
/// Single writer of all engine state; no locks, no I/O on the hot path beyond
/// non-blocking channel writes (alerts/ws TryWrite-drop; journal TryWrite).
/// Never reads wall-clock — all time via IClock.
/// </summary>
public sealed class SignalEngine
{
    // Health-gate spread bound: 8 ticks is generous for ES/NQ.
    private const int MaxSpreadTicks = 8;
    private const int InvalidationTicks = 8;
    private const int Target1Ticks = 8;
    private const int Target2Ticks = 16;

    private readonly IClock _clock;
    private readonly OrderBook _book;
    private readonly AbsorptionEngine _absorption;
    private readonly LevelCache _levels;
    private readonly LevelProximityTrigger _proximity;
    private readonly IFeatureSource _featureSource;
    private readonly SignalScorer _scorer;
    private readonly CooldownFilter _cooldown;
    private readonly DailyCapFilter _dailyCap;
    private readonly HealthGate _healthGate;
    private readonly SignalReferenceCalculator _references;
    private readonly OutcomeTracker _outcomeTracker;
    private readonly SignalEngineConfig _config;
    private readonly ChannelWriter<JournalMsg> _journal;
    private readonly ChannelWriter<AlertMessage> _alerts;
    private readonly ChannelWriter<WsMessage> _ws;
    private readonly Func<FeedHealthState> _healthProvider;
    private readonly IEngineMetrics _metrics;

    private long _wsSeq;
    private int _watchCount;
    private readonly List<TradingSignal> _emittedForTest = new();

    /// <summary>
    /// Last health state received via a <see cref="FeedStatusEvent"/> on the hot
    /// path. When non-null, overrides <see cref="_healthProvider"/> so that the
    /// engine's own event stream drives the health gate without needing an external
    /// closure update. Null until the first status event arrives, at which point the
    /// provider fallback (<see cref="_healthProvider"/>) is still used.
    /// </summary>
    private FeedHealthState? _trackedFeedHealth;

    public SignalEngine(
        IClock clock,
        OrderBook book,
        AbsorptionEngine absorption,
        LevelCache levels,
        LevelProximityTrigger proximity,
        IFeatureSource featureSource,
        SignalScorer scorer,
        CooldownFilter cooldown,
        DailyCapFilter dailyCap,
        HealthGate healthGate,
        SignalReferenceCalculator references,
        OutcomeTracker outcomeTracker,
        SignalEngineConfig config,
        ChannelWriter<JournalMsg> journal,
        ChannelWriter<AlertMessage> alerts,
        ChannelWriter<WsMessage> ws,
        Func<FeedHealthState> healthProvider,
        IEngineMetrics? metrics = null)
    {
        _clock = clock;
        _book = book;
        _absorption = absorption;
        _levels = levels;
        _proximity = proximity;
        _featureSource = featureSource;
        _scorer = scorer;
        _cooldown = cooldown;
        _dailyCap = dailyCap;
        _healthGate = healthGate;
        _references = references;
        _outcomeTracker = outcomeTracker;
        _config = config;
        _journal = journal;
        _alerts = alerts;
        _ws = ws;
        _healthProvider = healthProvider;
        _metrics = metrics ?? NullEngineMetrics.Instance;
    }

    /// <summary>All signals emitted (for test assertions).</summary>
    public IReadOnlyList<TradingSignal> EmittedForTest => _emittedForTest;

    /// <summary>Count of below-gate absorptions recorded as "watch" (for tests).</summary>
    public int WatchCount => _watchCount;

    public void OnEvent(MarketDataEvent ev)
    {
        // Clock-first rule (02 §3): advance before any logic reads the clock.
        if (_clock is EventDrivenClock edc)
            edc.Advance(ev.FeedTimeUtc);
        DateTime now = _clock.UtcNow;

        // Guard: only process events for configured instruments so NQ events
        // cannot corrupt the ES book (or vice-versa) when multi-symbol is enabled.
        if (!_config.Instruments.TryGetValue(ev.Symbol, out var inst))
            return;

        // Track feed health transitions so the HealthGate reflects status events
        // arriving on the hot path (06 §2 fail-safe matrix).
        if (ev is FeedStatusEvent fse)
        {
            _trackedFeedHealth = fse.State;
            // A status event carries no price/book data, so skip the signal pipeline.
            return;
        }

        // Keep the book current so proximity/health/snapshots use live depth.
        switch (ev)
        {
            case SnapshotEvent s: _book.ApplySnapshot(s); break;
            case Level2Event l2: _book.Apply(l2); break;
        }

        // Let outcome horizons fire on every event (causal, event-driven).
        _outcomeTracker.OnEvent(ev, BuildSnapshotJson());

        Px price = CurrentPrice(ev, inst);

        // Proximity early-out: evaluate each active level for this symbol.
        foreach (var level in _levels.ActiveLevels)
        {
            if (!string.Equals(level.TradeSymbol, ev.Symbol, StringComparison.Ordinal))
                continue;
            if (!_proximity.IsActive(level, price, now, _config.LevelsFilter, inst))
                continue;

            AbsorptionEvent? abs = _absorption.Evaluate(level, ev, now);
            if (abs is null)
                continue;

            ProcessAbsorption(abs, level, inst, now);
        }
    }

    private void ProcessAbsorption(AbsorptionEvent abs, OptionsLevel level, InstrumentConfig inst, DateTime now)
    {
        // Feature assembly (causal): only data known at/before `now`.
        IFeatureSet features = _featureSource.Build(new AbsorptionContext(abs, level, now));

        var (absorption, liquidity, context, final) =
            _scorer.Score(features, level, abs.LiquidityScore, _config.Thresholds, abs.Symbol);

        // Gate: below min → record as a "watch" (diagnostic only), NO alert.
        if (final < _config.Thresholds.MinFinalScore)
        {
            _watchCount++;
            _metrics.OnSignalSuppressed("below_threshold");
            return;
        }

        // Cooldown + daily cap (event time).
        if (!_cooldown.Allow(abs.Symbol, level.Id, abs.Direction, now, _config.Thresholds.CooldownSeconds))
        {
            _metrics.OnSignalSuppressed("cooldown");
            return;
        }
        if (!_dailyCap.Allow(abs.Symbol, now, _config.Thresholds.MaxSignalsPerSymbolPerDay, _config.TimezoneId))
        {
            _metrics.OnSignalSuppressed("daily_cap");
            return;
        }

        // Health gate: feed Connected + spread sane.
        // Prefer the state tracked from FeedStatusEvent (hot-path events);
        // fall back to the injected provider (used by live adapter + harness overrides).
        FeedHealthState currentHealth = _trackedFeedHealth ?? _healthProvider();
        if (!_healthGate.CanEmit(currentHealth, _book.SpreadTicks, MaxSpreadTicks))
        {
            _metrics.OnSignalSuppressed("health_gate");
            return;
        }

        var (entry, invalidation, t1, t2) = _references.Compute(
            abs.Direction, level.LevelPrice, abs.ReferencePrice, inst,
            InvalidationTicks, Target1Ticks, Target2Ticks);

        var signal = new TradingSignal
        {
            Id = Guid.NewGuid(),
            Symbol = abs.Symbol,
            Direction = abs.Direction,
            SetupType = abs.SetupType,
            LevelPrice = level.LevelPrice,
            LevelType = level.LevelType,
            LevelStrength = level.Strength,
            LevelId = level.Id,
            EntryReference = entry,
            Invalidation = invalidation,
            Target1 = t1,
            Target2 = t2,
            Features = features,
            AbsorptionScore = absorption,
            LiquidityScore = liquidity,
            MarketContextScore = context,
            FinalScore = final,
            TimestampUtc = now,
            AlertText = $"{abs.Symbol} {abs.Direction.ToString().ToUpperInvariant()} WATCH — {level.LevelPrice} · score {final:0.0} / 10 · Manual confirmation required.",
        };

        Emit(signal);
    }

    private void Emit(TradingSignal signal)
    {
        _emittedForTest.Add(signal);
        _metrics.OnSignalEmitted(signal.Symbol, signal.Direction.ToString());

        // Journal: TryWrite (non-blocking; unbounded channel in V0).
        _journal.TryWrite(new SignalJournalMsg(signal));

        // Alert + WS: never block the hot path.
        _alerts.TryWrite(new AlertMessage(signal));
        _ws.TryWrite(new SignalEngineWsMessage(
            System.Threading.Interlocked.Increment(ref _wsSeq), signal));

        // AT_SIGNAL snapshot + schedule POST_* outcome snapshots.
        _outcomeTracker.RecordAtSignal(signal, BuildSnapshotJson(), signal.TimestampUtc);
    }

    private string BuildSnapshotJson()
    {
        var (bidPx, bidSz) = _book.BestBid;
        var (askPx, askSz) = _book.BestAsk;
        // tick size: use the first configured instrument, fallback ES default.
        decimal tick = _config.Instruments.Values.FirstOrDefault()?.TickSize ?? 0.25m;
        Px center = bidPx;
        return MarketSnapshotJson.Build(
            bestBid: bidPx.ToPrice(tick), bestBidSize: bidSz,
            bestAsk: askPx.ToPrice(tick), bestAskSize: askSz,
            bidDepthNear: _book.BidDepthNear(center, MaxSpreadTicks),
            askDepthNear: _book.AskDepthNear(center, MaxSpreadTicks),
            bookImbalance: _book.BookImbalance(center, MaxSpreadTicks),
            spreadTicks: _book.SpreadTicks);
    }

    private static Px CurrentPrice(MarketDataEvent ev, InstrumentConfig inst) => ev switch
    {
        TradeEvent t => Px.FromPrice(t.Price, inst.TickSize),
        QuoteEvent q => Px.FromPrice((q.BestBid + q.BestAsk) / 2m, inst.TickSize),
        Level2Event l2 => Px.FromPrice(l2.Price, inst.TickSize),
        SnapshotEvent s when s.Bids.Count > 0 && s.Asks.Count > 0
            => Px.FromPrice((s.Bids[0].Price + s.Asks[0].Price) / 2m, inst.TickSize),
        _ => default,
    };
}
