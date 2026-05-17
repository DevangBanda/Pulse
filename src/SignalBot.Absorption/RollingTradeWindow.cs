using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Absorption;

/// <summary>
/// Event-time rolling window of trades. Aggressive buy/sell volume are maintained
/// incrementally on add/expire (O(1) reads); expiry is driven by the supplied
/// <c>now</c> (= clock.UtcNow), never wall-clock (02 §3, 03 §3). Owned by the
/// processing thread; not thread-safe by design.
/// </summary>
public sealed class RollingTradeWindow
{
    private readonly Queue<TradeEvent> _trades = new();
    private readonly TimeSpan _window;
    private long _aggBuyVol;
    private long _aggSellVol;

    public RollingTradeWindow(TimeSpan window)
    {
        if (window <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(window));
        _window = window;
    }

    public void Add(TradeEvent t, DateTime now)
    {
        _trades.Enqueue(t);
        if (t.Aggressor == AggressorSide.Buy) _aggBuyVol += t.Size;
        else if (t.Aggressor == AggressorSide.Sell) _aggSellVol += t.Size;
        Expire(now);
    }

    private void Expire(DateTime now)
    {
        while (_trades.Count > 0 && now - _trades.Peek().FeedTimeUtc > _window)
        {
            var e = _trades.Dequeue();
            if (e.Aggressor == AggressorSide.Buy) _aggBuyVol -= e.Size;
            else if (e.Aggressor == AggressorSide.Sell) _aggSellVol -= e.Size;
        }
    }

    /// <summary>
    /// Discard all queued trades and reset volume accumulators. Called when a
    /// <see cref="SnapshotEvent"/> signals a book rebuild (e.g. Sierra Chart restart)
    /// so pre-gap aggression cannot be stitched together with post-reconnect data.
    /// </summary>
    public void Clear()
    {
        _trades.Clear();
        _aggBuyVol = 0;
        _aggSellVol = 0;
    }

    public long AggBuyVolume => _aggBuyVol;
    public long AggSellVolume => _aggSellVol;
    public int Count => _trades.Count;

    public int LargeBuyCount(int threshold)
    {
        int n = 0;
        foreach (var t in _trades)
            if (t.Aggressor == AggressorSide.Buy && t.Size >= threshold) n++;
        return n;
    }

    public int LargeSellCount(int threshold)
    {
        int n = 0;
        foreach (var t in _trades)
            if (t.Aggressor == AggressorSide.Sell && t.Size >= threshold) n++;
        return n;
    }
}
