using System.Collections.Generic;

namespace SignalBot.MarketData;

/// <summary>
/// Tiny per-symbol top-of-book cache owned by the adapter thread (01 §5).
/// Single-threaded by contract (only the adapter read loop touches it), so no
/// locks. Reflects the latest BBO seen in stream order; a trade is paired with
/// Get(symbol) at the moment it is processed, which is the BBO at the trade's
/// FeedTimeUtc because the adapter consumes one ordered stream.
/// </summary>
public sealed class BboCache
{
    private readonly Dictionary<string, Bbo> _book = new();

    public void UpdateBidAsk(string symbol, decimal bid, decimal bidSize, decimal ask, decimal askSize)
    {
        _book[symbol] = new Bbo(bid, ask, HasBid: bid > 0m, HasAsk: ask > 0m);
    }

    public void UpdateBid(string symbol, decimal bid, decimal bidSize)
    {
        var cur = _book.TryGetValue(symbol, out var b) ? b : Bbo.None;
        _book[symbol] = cur with { BestBid = bid, HasBid = bid > 0m };
    }

    public void UpdateAsk(string symbol, decimal ask, decimal askSize)
    {
        var cur = _book.TryGetValue(symbol, out var b) ? b : Bbo.None;
        _book[symbol] = cur with { BestAsk = ask, HasAsk = ask > 0m };
    }

    public Bbo Get(string symbol) => _book.TryGetValue(symbol, out var b) ? b : Bbo.None;
}
