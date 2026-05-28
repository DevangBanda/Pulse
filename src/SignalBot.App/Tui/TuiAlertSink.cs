using System.Threading;
using System.Threading.Tasks;
using SignalBot.Alerts;
using SignalBot.Core.Models;

namespace SignalBot.App.Tui;

/// <summary>
/// Alert sink that forwards fired signals into the TUI's SignalFeed. No I/O, never
/// throws into the dispatcher; returns a completed task.
/// </summary>
public sealed class TuiAlertSink : IAlertSink
{
    private readonly SignalFeed _feed;

    public TuiAlertSink(SignalFeed feed) => _feed = feed;

    public Task DispatchAsync(string formattedText, TradingSignal s, CancellationToken ct)
    {
        _feed.Add(s, formattedText);
        return Task.CompletedTask;
    }
}
