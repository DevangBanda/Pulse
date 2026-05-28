using System;
using System.Collections.Generic;
using System.Diagnostics;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;

namespace SignalBot.App.Tui;

/// <summary>
/// Display-only projection of market state, touched ONLY by the ProcessingLoop thread
/// (single-threaded; no locks). Maintains its own OrderBook (separate from the engine's
/// authoritative book) plus a ring of recent trades. Wall-clock (Stopwatch) is used only
/// for the events/sec estimate; it never feeds signal logic.
/// </summary>
public sealed class UiStateAggregator
{
    private readonly string _symbol;
    private readonly decimal _tickSize;
    private readonly int _depthLevels;
    private readonly int _tradeCapacity;
    private readonly OrderBook _book;
    private readonly Queue<TradeRow> _trades;

    private FeedHealthState _health = FeedHealthState.Disconnected;
    private DateTime _lastEventUtc;
    private long _eventCount;

    // events/sec over a tumbling ~1 s wall-clock window (diagnostics only).
    private long _rateWindowStartTs;
    private int _rateWindowCount;
    private double _eventsPerSec;

    public UiStateAggregator(string symbol, decimal tickSize, int depthLevels, int tradeCapacity)
    {
        _symbol = symbol;
        _tickSize = tickSize;
        _depthLevels = depthLevels < 1 ? 1 : depthLevels;
        _tradeCapacity = tradeCapacity < 1 ? 1 : tradeCapacity;
        _book = new OrderBook(tickSize, Math.Max(_depthLevels, 20));
        _trades = new Queue<TradeRow>(_tradeCapacity);
    }

    public void Observe(MarketDataEvent ev)
    {
        // Feed status carries no price/book data and applies to the whole feed.
        if (ev is FeedStatusEvent fse) { _health = fse.State; return; }

        if (!string.Equals(ev.Symbol, _symbol, StringComparison.Ordinal)) return;

        switch (ev)
        {
            case SnapshotEvent s: _book.ApplySnapshot(s); break;
            case Level2Event l2: _book.Apply(l2); break;
            case TradeEvent t:
                if (_trades.Count >= _tradeCapacity) _trades.Dequeue();
                _trades.Enqueue(new TradeRow(t.FeedTimeUtc, t.Price, t.Size, t.Aggressor));
                break;
        }

        _eventCount++;
        _lastEventUtc = ev.FeedTimeUtc;
        UpdateRate();
    }

    private void UpdateRate()
    {
        long now = Stopwatch.GetTimestamp();
        if (_rateWindowStartTs == 0) { _rateWindowStartTs = now; _rateWindowCount = 0; }
        _rateWindowCount++;
        double elapsedSec = Stopwatch.GetElapsedTime(_rateWindowStartTs, now).TotalSeconds;
        if (elapsedSec >= 1.0)
        {
            _eventsPerSec = _rateWindowCount / elapsedSec;
            _rateWindowStartTs = now;
            _rateWindowCount = 0;
        }
    }

    public UiSnapshot BuildSnapshot()
    {
        (Px price, int size) bb = _book.BestBid;
        (Px price, int size) ba = _book.BestAsk;
        return new UiSnapshot
        {
            Symbol = _symbol,
            BestBidPrice = _book.BidsEmpty ? null : bb.price.ToPrice(_tickSize),
            BestBidSize = bb.size,
            BestAskPrice = _book.AsksEmpty ? null : ba.price.ToPrice(_tickSize),
            BestAskSize = ba.size,
            SpreadTicks = _book.SpreadTicks,
            Bids = ToRows(_book.TopBids(_depthLevels)),
            Asks = ToRows(_book.TopAsks(_depthLevels)),
            RecentTrades = _trades.ToArray(),
            EventsPerSec = _eventsPerSec,
            Health = _health,
            LastEventTimeUtc = _lastEventUtc,
            EventCount = _eventCount,
        };
    }

    private IReadOnlyList<DepthRow> ToRows(IReadOnlyList<(Px price, int size)> levels)
    {
        var rows = new DepthRow[levels.Count];
        for (int i = 0; i < levels.Count; i++)
            rows[i] = new DepthRow(levels[i].price.ToPrice(_tickSize), levels[i].size);
        return rows;
    }
}
