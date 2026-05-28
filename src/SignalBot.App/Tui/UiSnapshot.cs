using System;
using System.Collections.Generic;
using SignalBot.Core.Enums;

namespace SignalBot.App.Tui;

/// <summary>One depth level for display (already converted to price).</summary>
public sealed record DepthRow(decimal Price, int Size);

/// <summary>One trade print for the Time &amp; Sales panel.</summary>
public sealed record TradeRow(DateTime TimeUtc, decimal Price, int Size, AggressorSide Aggressor);

/// <summary>
/// Immutable one-frame view of market state for the TUI. Built on the ProcessingLoop
/// thread and handed to the render thread through a latest-wins channel — safe to read
/// because it never mutates after construction.
/// </summary>
public sealed record UiSnapshot
{
    public string Symbol { get; init; } = "";
    public decimal? BestBidPrice { get; init; }
    public int BestBidSize { get; init; }
    public decimal? BestAskPrice { get; init; }
    public int BestAskSize { get; init; }
    public int SpreadTicks { get; init; }
    public IReadOnlyList<DepthRow> Bids { get; init; } = Array.Empty<DepthRow>();
    public IReadOnlyList<DepthRow> Asks { get; init; } = Array.Empty<DepthRow>();
    public IReadOnlyList<TradeRow> RecentTrades { get; init; } = Array.Empty<TradeRow>();
    public double EventsPerSec { get; init; }
    public FeedHealthState Health { get; init; } = FeedHealthState.Disconnected;
    public DateTime LastEventTimeUtc { get; init; }
    public long EventCount { get; init; }
}
