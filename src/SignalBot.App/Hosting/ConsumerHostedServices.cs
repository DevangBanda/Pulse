using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using SignalBot.Alerts;
using SignalBot.App.Web;
using SignalBot.Core.Channels;
using SignalBot.Journal;

namespace SignalBot.App.Hosting;

/// <summary>
/// Background consumers for the three output channels (02 §2). Each owns its own
/// task and touches no engine state. Journal drains via JournalWriter; alerts via
/// the log-only stub sink; ws via the WebSocketHub broadcaster.
/// </summary>
public sealed class JournalConsumerHostedService : IHostedService
{
    private readonly JournalWriter _writer;
    private readonly CancellationTokenSource _cts = new();
    private Task? _task;
    public JournalConsumerHostedService(JournalWriter writer) => _writer = writer;
    public Task StartAsync(CancellationToken ct) { _task = Task.Run(() => _writer.RunAsync(_cts.Token)); return Task.CompletedTask; }
    public async Task StopAsync(CancellationToken ct) { _cts.Cancel(); if (_task is not null) await Task.WhenAny(_task, Task.Delay(2000, ct)); }
}

public sealed class AlertConsumerHostedService : IHostedService
{
    private readonly ChannelReader<AlertMessage> _reader;
    private readonly AlertDispatcher _dispatcher;
    private readonly CancellationTokenSource _cts = new();
    private Task? _task;
    public AlertConsumerHostedService(ChannelReader<AlertMessage> reader, AlertDispatcher dispatcher)
    { _reader = reader; _dispatcher = dispatcher; }
    public Task StartAsync(CancellationToken ct) { _task = Task.Run(() => _dispatcher.RunAsync(_reader, _cts.Token)); return Task.CompletedTask; }
    public async Task StopAsync(CancellationToken ct) { _cts.Cancel(); if (_task is not null) await Task.WhenAny(_task, Task.Delay(2000, ct)); }
}

public sealed class WsConsumerHostedService : IHostedService
{
    private readonly ChannelReader<WsMessage> _reader;
    private readonly WebSocketHub _hub;
    private readonly MetricsRegistry _metrics;
    private readonly CancellationTokenSource _cts = new();
    private Task? _task;

    public WsConsumerHostedService(ChannelReader<WsMessage> reader, WebSocketHub hub, MetricsRegistry metrics)
    { _reader = reader; _hub = hub; _metrics = metrics; }

    public Task StartAsync(CancellationToken ct) { _task = Task.Run(() => RunAsync(_cts.Token)); return Task.CompletedTask; }

    private async Task RunAsync(CancellationToken ct)
    {
        // Drain the WS message channel while also pushing a metrics frame every ~1 s.
        // PeriodicTimer is the idiomatic .NET 6+ non-blocking periodic trigger (02 §3).
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1000));

        var timerTask = PushMetricsLoopAsync(timer, ct);
        var drainTask = DrainAsync(ct);

        await Task.WhenAll(drainTask, timerTask).ConfigureAwait(false);
    }

    private async Task DrainAsync(CancellationToken ct)
    {
        await foreach (var msg in _reader.ReadAllAsync(ct))
            await _hub.BroadcastAsync(msg);
    }

    private async Task PushMetricsLoopAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                await _hub.BroadcastMetricsAsync(_metrics.Snapshot()).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    public async Task StopAsync(CancellationToken ct) { _cts.Cancel(); if (_task is not null) await Task.WhenAny(_task, Task.Delay(2000, ct)); }
}
