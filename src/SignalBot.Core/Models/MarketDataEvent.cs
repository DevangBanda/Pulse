using SignalBot.Core.Enums;

namespace SignalBot.Core.Models;

public abstract record MarketDataEvent(string Symbol, DateTime FeedTimeUtc, DateTime RecvTimeUtc, long Sequence);

public sealed record Level2Event(
    string Symbol, DateTime FeedTimeUtc, DateTime RecvTimeUtc, long Sequence,
    DepthSide Side, decimal Price, int Size, DepthAction Action)
    : MarketDataEvent(Symbol, FeedTimeUtc, RecvTimeUtc, Sequence);

public sealed record TradeEvent(
    string Symbol, DateTime FeedTimeUtc, DateTime RecvTimeUtc, long Sequence,
    decimal Price, int Size, AggressorSide Aggressor, decimal BestBid, decimal BestAsk)
    : MarketDataEvent(Symbol, FeedTimeUtc, RecvTimeUtc, Sequence);

public sealed record QuoteEvent(
    string Symbol, DateTime FeedTimeUtc, DateTime RecvTimeUtc, long Sequence,
    decimal BestBid, int BestBidSize, decimal BestAsk, int BestAskSize)
    : MarketDataEvent(Symbol, FeedTimeUtc, RecvTimeUtc, Sequence);

public sealed record SnapshotEvent(
    string Symbol, DateTime FeedTimeUtc, DateTime RecvTimeUtc, long Sequence,
    IReadOnlyList<DepthLevel> Bids, IReadOnlyList<DepthLevel> Asks)
    : MarketDataEvent(Symbol, FeedTimeUtc, RecvTimeUtc, Sequence);

public sealed record FeedStatusEvent(
    string Symbol, DateTime FeedTimeUtc, DateTime RecvTimeUtc, long Sequence,
    FeedHealthState State, string Reason)
    : MarketDataEvent(Symbol, FeedTimeUtc, RecvTimeUtc, Sequence);
