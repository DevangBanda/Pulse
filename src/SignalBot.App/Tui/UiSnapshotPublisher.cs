using System.Diagnostics;
using System.Threading.Channels;
using SignalBot.Core.Models;

namespace SignalBot.App.Tui;

/// <summary>
/// Bridges the ProcessingLoop hot path to the TUI: observes each event into the
/// aggregator and writes a throttled snapshot to the latest-wins UI channel. The write
/// is non-blocking (channel is DropOldest); Stopwatch is diagnostics-only. Single-threaded
/// (called only by the ProcessingLoop thread).
/// </summary>
public sealed class UiSnapshotPublisher
{
    private readonly UiStateAggregator _aggregator;
    private readonly ChannelWriter<UiSnapshot> _writer;
    private readonly int _throttleMs;
    private long _lastTs;

    public UiSnapshotPublisher(UiStateAggregator aggregator, ChannelWriter<UiSnapshot> writer, int throttleMs)
    {
        _aggregator = aggregator;
        _writer = writer;
        _throttleMs = throttleMs < 0 ? 0 : throttleMs;
    }

    public void Observe(MarketDataEvent ev)
    {
        _aggregator.Observe(ev);
        long now = Stopwatch.GetTimestamp();
        if (_lastTs == 0 || Stopwatch.GetElapsedTime(_lastTs, now).TotalMilliseconds >= _throttleMs)
        {
            _writer.TryWrite(_aggregator.BuildSnapshot());
            _lastTs = now;
        }
    }

    /// <summary>Force a final snapshot (called when the feed ends) so the last state is shown.</summary>
    public void Flush() => _writer.TryWrite(_aggregator.BuildSnapshot());
}
