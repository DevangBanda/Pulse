using System.Threading.Channels;
using SignalBot.Core.Enums;

namespace SignalBot.Core.Models;

/// <summary>
/// Provider abstraction for market data feed (Foundation §Canonical interface contract).
/// Implementations emit normalized MarketDataEvent objects, either live (fake for testing/dev)
/// or replayed from fixtures. The engine consumes Events in order and checks Health to detect feed degradation.
/// </summary>
public interface IMarketDataAdapter : IAsyncDisposable
{
    /// <summary>
    /// Channel reader for incoming market data events.
    /// After StartAsync, implementations write events in order, then call Writer.Complete()
    /// when the feed is exhausted (finite for replay/fake, continuous for live).
    /// </summary>
    ChannelReader<MarketDataEvent> Events { get; }

    /// <summary>
    /// Current feed health state (Connected, Degraded, Stale, Disconnected).
    /// </summary>
    FeedHealthState Health { get; }

    /// <summary>
    /// Start the feed and begin emitting events on the Events channel.
    /// </summary>
    Task StartAsync(IReadOnlyList<string> symbols, CancellationToken ct);

    /// <summary>
    /// Stop the feed and close the Events channel.
    /// </summary>
    Task StopAsync(CancellationToken ct);
}
