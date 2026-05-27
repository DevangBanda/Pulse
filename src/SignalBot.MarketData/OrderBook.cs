using System.Linq;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.MarketData;

/// <summary>
/// Aggregated depth book (no MBO / queue position), capped at depthLevels per side.
/// Owned by the processing thread; not thread-safe by design (hot-path rule, 02 §1).
/// Bids sorted DESCENDING (best/highest first); asks ASCENDING (best/lowest first).
/// All distance math is integer-tick via <see cref="Px"/> (03 §1).
/// </summary>
public sealed class OrderBook
{
    private readonly decimal _tickSize;
    private readonly int _depthLevels;

    // key = tick index (Px.Ticks); value = aggregated size at that price.
    private readonly SortedDictionary<int, int> _bids = new(Comparer<int>.Create((a, b) => b.CompareTo(a)));
    private readonly SortedDictionary<int, int> _asks = new(); // ascending default

    /// <summary>Convenience ctor with ES/NQ defaults (tick=0.25, depth=20).</summary>
    public OrderBook() : this(0.25m, 20) { }

    public OrderBook(decimal tickSize, int depthLevels)
    {
        if (tickSize <= 0m) throw new ArgumentOutOfRangeException(nameof(tickSize));
        if (depthLevels <= 0) throw new ArgumentOutOfRangeException(nameof(depthLevels));
        _tickSize = tickSize;
        _depthLevels = depthLevels;
    }

    public bool BidsEmpty => _bids.Count == 0;
    public bool AsksEmpty => _asks.Count == 0;

    /// <summary>Current number of distinct price levels per side (for tests/diagnostics).</summary>
    public int BidLevelCount => _bids.Count;
    public int AskLevelCount => _asks.Count;

    public (Px price, int size) BestBid
        => _bids.Count == 0 ? (default, 0) : First(_bids);

    public (Px price, int size) BestAsk
        => _asks.Count == 0 ? (default, 0) : First(_asks);

    public int SpreadTicks
        => (_bids.Count == 0 || _asks.Count == 0) ? 0 : BestAsk.price.Ticks - BestBid.price.Ticks;

    /// <summary>Top-n bid levels, best (highest) first. Read-only; for display/diagnostics.</summary>
    public IReadOnlyList<(Px price, int size)> TopBids(int n) => Top(_bids, n);

    /// <summary>Top-n ask levels, best (lowest) first. Read-only; for display/diagnostics.</summary>
    public IReadOnlyList<(Px price, int size)> TopAsks(int n) => Top(_asks, n);

    /// <summary>Clear + rebuild from a full snapshot, then cap each side to depthLevels.</summary>
    public void ApplySnapshot(SnapshotEvent s)
    {
        _bids.Clear();
        _asks.Clear();
        foreach (var lvl in s.Bids)
        {
            if (lvl.Size <= 0) continue;
            _bids[Px.FromPrice(lvl.Price, _tickSize).Ticks] = lvl.Size;
        }
        foreach (var lvl in s.Asks)
        {
            if (lvl.Size <= 0) continue;
            _asks[Px.FromPrice(lvl.Price, _tickSize).Ticks] = lvl.Size;
        }
        TrimToDepth(_bids);
        TrimToDepth(_asks);
    }

    /// <summary>
    /// Apply one incremental depth op. Add/Update set the aggregated size at the price
    /// (size &lt;= 0 removes the level); Delete removes; a Snapshot action on an
    /// incremental is treated as Update. Side is re-capped to depthLevels afterwards.
    /// </summary>
    public void Apply(Level2Event u)
    {
        var book = u.Side == DepthSide.Bid ? _bids : _asks;
        int tick = Px.FromPrice(u.Price, _tickSize).Ticks;

        switch (u.Action)
        {
            case DepthAction.Delete:
                book.Remove(tick);
                break;
            case DepthAction.Add:
            case DepthAction.Update:
            case DepthAction.Snapshot:
                if (u.Size <= 0) book.Remove(tick);
                else book[tick] = u.Size;
                break;
        }

        TrimToDepth(book);
    }

    private static (Px price, int size) First(SortedDictionary<int, int> book)
    {
        foreach (var kv in book) return (new Px(kv.Key), kv.Value); // first in sort order
        return (default, 0);
    }

    private void TrimToDepth(SortedDictionary<int, int> book)
    {
        if (book.Count <= _depthLevels) return;
        // Remove worst levels (those after the first depthLevels in sort order).
        var keep = book.Keys.Take(_depthLevels).ToHashSet();
        foreach (var key in book.Keys.Where(k => !keep.Contains(k)).ToList())
            book.Remove(key);
    }

    /// <summary>Sum bid size at ticks in [center-ticks, center] (inclusive).</summary>
    public int BidDepthNear(Px center, int ticks)
    {
        int lo = center.Ticks - ticks, hi = center.Ticks;
        int sum = 0;
        foreach (var kv in _bids)
            if (kv.Key >= lo && kv.Key <= hi) sum += kv.Value;
        return sum;
    }

    /// <summary>Sum ask size at ticks in [center, center+ticks] (inclusive).</summary>
    public int AskDepthNear(Px center, int ticks)
    {
        int lo = center.Ticks, hi = center.Ticks + ticks;
        int sum = 0;
        foreach (var kv in _asks)
            if (kv.Key >= lo && kv.Key <= hi) sum += kv.Value;
        return sum;
    }

    /// <summary>(bidNear - askNear) / (bidNear + askNear), in [-1, +1]; 0 when no depth.</summary>
    public decimal BookImbalance(Px center, int ticks)
    {
        int b = BidDepthNear(center, ticks);
        int a = AskDepthNear(center, ticks);
        return (b + a) == 0 ? 0m : (decimal)(b - a) / (b + a);
    }

    private static IReadOnlyList<(Px price, int size)> Top(SortedDictionary<int, int> book, int n)
    {
        if (n <= 0 || book.Count == 0) return System.Array.Empty<(Px, int)>();
        var list = new List<(Px price, int size)>(System.Math.Min(n, book.Count));
        foreach (var kv in book)          // sorted by comparer: bids desc, asks asc
        {
            list.Add((new Px(kv.Key), kv.Value));
            if (list.Count >= n) break;
        }
        return list;
    }
}
