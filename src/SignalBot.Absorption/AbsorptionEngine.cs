using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.MarketData;

namespace SignalBot.Absorption;

/// <summary>
/// Pure analytics orchestrator (03 §3–6). Owns per-active-level rolling windows,
/// a displacement tracker, depth baselines, and a liquidity approximator; on each
/// event it updates state and runs both detectors, emitting one
/// <see cref="AbsorptionEvent"/> per firing. It does NOT score, alert, or persist
/// (those are milestones 0.4/0.5). Owned by the processing thread; not thread-safe.
///
/// Causality: every measurement reads only state derived from events up to and
/// including the current event; nothing reads future data.
/// </summary>
public class AbsorptionEngine
{
    private readonly OrderBook _book;
    private readonly IClock _clock;
    private readonly AbsorptionConfig _absorption;
    private readonly LiquidityConfig _liquidity;
    private readonly InstrumentConfig _instrument;

    private readonly RollingTradeWindow _w5;
    private readonly RollingTradeWindow _w30;
    private readonly PriceDisplacementTracker _tracker = new();
    private readonly LiquidityApproximator _approx;
    private readonly BuyersNotRewardedDetector _buyers;
    private readonly SellersNotRewardedDetector _sellers;

    private OptionsLevel? _level;
    private Px _levelPx;
    private SignalDirection _context;
    private bool _referenced;
    private int _baselineRestingSize;
    private long _lastWindowAggIntoSide;      // for reload/pull bookkeeping (approximation)
    private long _cumulativeRefilled;         // running sum of absorbed (refilled) volume since baseline

    /// <summary>
    /// Parameterless constructor for test subclasses that override <see cref="Evaluate"/>.
    /// The base state is left at safe defaults; OnEvent is not expected to be called on stubs.
    /// </summary>
    protected AbsorptionEngine()
    {
        _book = new OrderBook(0.25m, 20);
        _clock = null!;
        _absorption = null!;
        _liquidity = null!;
        _instrument = null!;
        _w5 = new RollingTradeWindow(TimeSpan.FromSeconds(5));
        _w30 = new RollingTradeWindow(TimeSpan.FromSeconds(30));
        _approx = null!;
        _buyers = null!;
        _sellers = null!;
    }

    public AbsorptionEngine(OrderBook book, IClock clock, AbsorptionConfig absorption,
        LiquidityConfig liquidity, InstrumentConfig instrument)
    {
        _book = book;
        _clock = clock;
        _absorption = absorption;
        _liquidity = liquidity;
        _instrument = instrument;
        _w5 = new RollingTradeWindow(TimeSpan.FromMilliseconds(absorption.WindowMs));
        _w30 = new RollingTradeWindow(TimeSpan.FromMilliseconds(absorption.ContextWindowMs));
        _approx = new LiquidityApproximator(liquidity);
        _buyers = new BuyersNotRewardedDetector(absorption, liquidity);
        _sellers = new SellersNotRewardedDetector(absorption, liquidity);
    }

    /// <summary>
    /// Activates a level as the detection target, resetting all per-level state.
    /// Pass null to disable emission.
    /// </summary>
    public void SetActiveLevel(OptionsLevel? level)
    {
        _level = level;
        _referenced = false;
        _baselineRestingSize = 0;
        _lastWindowAggIntoSide = 0;
        _cumulativeRefilled = 0;
        if (level is null) return;

        _levelPx = Px.FromPrice(level.LevelPrice, _instrument.TickSize);
        _context = level.Bias == LevelBias.Support ? SignalDirection.Long : SignalDirection.Short;
    }

    /// <summary>
    /// Process one market-data event. The processing thread must have already advanced
    /// the clock to ev.FeedTimeUtc before calling; this method uses ev.FeedTimeUtc as
    /// the window-expiry instant and clock.UtcNow as the stamped detection time (kept
    /// equal by the processing loop).
    /// </summary>
    public IReadOnlyList<AbsorptionEvent> OnEvent(MarketDataEvent ev)
    {
        // now = this event's feed time (processing thread keeps clock.UtcNow == ev.FeedTimeUtc).
        DateTime now = ev.FeedTimeUtc;

        // 1) Update book/windows from the event (state up to and including now only).
        switch (ev)
        {
            case SnapshotEvent s:
                // A snapshot signals a book rebuild (e.g. Sierra Chart restart after a gap).
                // Clear rolling windows and invalidate the current reference so pre-gap
                // aggression cannot be stitched with post-reconnect data (01 §3.4, 09 §4.6).
                _book.ApplySnapshot(s);
                _w5.Clear();
                _w30.Clear();
                _referenced = false;
                _baselineRestingSize = 0;
                _lastWindowAggIntoSide = 0;
                _cumulativeRefilled = 0;
                break;
            case Level2Event l2:
                _book.Apply(l2);
                break;
            case TradeEvent t:
                _w5.Add(t, now);
                _w30.Add(t, now);
                if (_level is not null && _referenced)
                    _tracker.Observe(Px.FromPrice(t.Price, _instrument.TickSize), now);
                break;
        }

        if (_level is null) return Array.Empty<AbsorptionEvent>();

        // 2) Establish window-start reference once both sides exist (window-start reference, not per-trade).
        if (!_referenced && !_book.BidsEmpty && !_book.AsksEmpty)
        {
            int midTicks = (_book.BestBid.price.Ticks + _book.BestAsk.price.Ticks) / 2;
            _tracker.Reset(new Px(midTicks), _context, now);
            _baselineRestingSize = RestingSizeNearLevel();
            _referenced = true;
        }
        if (!_referenced) return Array.Empty<AbsorptionEvent>();

        // 3) Measure inputs from the book + windows (resting side depends on context).
        int distance = Math.Abs(LastTradeOrMidTicks(ev) - _levelPx.Ticks);
        int restingNow = RestingSizeNearLevel();
        decimal imbalance = _book.BookImbalance(_levelPx, _absorption.DepthNearTicks);
        decimal favoringImbalance = _context == SignalDirection.Short ? -imbalance : imbalance;

        long aggIntoSide = _context == SignalDirection.Short ? _w5.AggBuyVolume : _w5.AggSellVolume;
        long delta = aggIntoSide - _lastWindowAggIntoSide;
        long aggThisStep = delta > 0 ? delta : 0;
        _lastWindowAggIntoSide = aggIntoSide;

        int restingDrop = _baselineRestingSize - restingNow;
        // Accumulate refilled: each step where resting held/grew despite buys counts as absorbed.
        if (restingDrop <= 0) _cumulativeRefilled += aggThisStep;
        long removed = restingDrop > 0 ? restingDrop : 0;

        var liq = _approx.Compute(new LiquidityInputs(
            baselineRestingSize: _baselineRestingSize,
            currentRestingSize: restingNow,
            aggressiveVolumeIntoSide: aggIntoSide,
            refilledSize: _cumulativeRefilled,
            removedSize: removed,
            favoringImbalance: favoringImbalance));

        var inputs = new DetectorInputs(
            Symbol: ev.Symbol,
            DistanceToLevelTicks: distance,
            AggBuyVolume5s: _w5.AggBuyVolume,
            AggSellVolume5s: _w5.AggSellVolume,
            MaxFavorableMoveTicks: _tracker.MaxFavorableMoveTicks,
            LiquidityScore: liq.Composite);

        var results = new List<AbsorptionEvent>();

        if (_buyers.Fires(_level, inputs, _instrument.MaxDistanceTicks))
            results.Add(BuildEvent(ev, SetupType.BuyersNotRewarded, SignalDirection.Short, inputs, liq, imbalance, distance));

        if (_sellers.Fires(_level, inputs, _instrument.MaxDistanceTicks))
            results.Add(BuildEvent(ev, SetupType.SellersNotRewarded, SignalDirection.Long, inputs, liq, imbalance, distance));

        return results;
    }

    private int RestingSizeNearLevel()
        => _context == SignalDirection.Short
            ? _book.AskDepthNear(_levelPx, _absorption.DepthNearTicks)   // asks rest above resistance
            : _book.BidDepthNear(_levelPx, _absorption.DepthNearTicks);  // bids rest below support

    private int LastTradeOrMidTicks(MarketDataEvent ev)
    {
        if (ev is TradeEvent t) return Px.FromPrice(t.Price, _instrument.TickSize).Ticks;
        if (!_book.BidsEmpty && !_book.AsksEmpty)
            return (_book.BestBid.price.Ticks + _book.BestAsk.price.Ticks) / 2;
        return _levelPx.Ticks;
    }

    private AbsorptionEvent BuildEvent(MarketDataEvent ev, SetupType setup, SignalDirection dir,
        DetectorInputs inputs, LiquidityScores liq, decimal imbalance, int distance)
        => new()
        {
            Symbol = ev.Symbol,
            Level = _level!,
            SetupType = setup,
            Direction = dir,
            AggBuyVolume5s = _w5.AggBuyVolume,
            AggSellVolume5s = _w5.AggSellVolume,
            AggBuyVolume30s = _w30.AggBuyVolume,
            AggSellVolume30s = _w30.AggSellVolume,
            LargeBuyCount = _w5.LargeBuyCount(LargeThreshold(ev.Symbol)),
            LargeSellCount = _w5.LargeSellCount(LargeThreshold(ev.Symbol)),
            MaxFavorableMoveTicks = _tracker.MaxFavorableMoveTicks,
            MaxAdverseMoveTicks = _tracker.MaxAdverseMoveTicks,
            BidDepthNear = _book.BidDepthNear(_levelPx, _absorption.DepthNearTicks),
            AskDepthNear = _book.AskDepthNear(_levelPx, _absorption.DepthNearTicks),
            BookImbalance = imbalance,
            DistanceToLevelTicks = distance,
            ReloadApproximationScore = liq.Reload,
            PullApproximationScore = liq.Pull,
            DepthPersistenceScore = liq.DepthPersistence,
            LiquidityScore = liq.Composite,
            ReferencePrice = new Px(_levelPx.Ticks),
            FeedTimeUtc = _clock.UtcNow
        };

    private int LargeThreshold(string symbol)
        => _absorption.LargeTradeThreshold.TryGetValue(symbol, out var v) ? v : int.MaxValue;

    /// <summary>
    /// Single-event absorption check scoped to one level. The SignalEngine calls
    /// this per (level, event) pair instead of SetActiveLevel/OnEvent so each level
    /// is evaluated independently without shared rolling-window state. Test
    /// subclasses override this to inject scripted results; the real implementation
    /// activates the level, processes the event, and returns the first emission if
    /// any. Virtual so test doubles can use <c>override</c>.
    /// </summary>
    public virtual AbsorptionEvent? Evaluate(OptionsLevel level, MarketDataEvent ev, DateTime now)
    {
        SetActiveLevel(level);
        var results = OnEvent(ev);
        SetActiveLevel(null);
        return results.Count > 0 ? results[0] : null;
    }
}
