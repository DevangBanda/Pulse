using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using SignalBot.App.Alerts;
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
    private readonly LogOnlyAlertSink _sink;
    private readonly CancellationTokenSource _cts = new();
    private Task? _task;
    public AlertConsumerHostedService(ChannelReader<AlertMessage> reader, LogOnlyAlertSink sink)
    { _reader = reader; _sink = sink; }
    public Task StartAsync(CancellationToken ct) { _task = Task.Run(() => DrainAsync(_cts.Token)); return Task.CompletedTask; }
    private async Task DrainAsync(CancellationToken ct)
    {
        await foreach (var msg in _reader.ReadAllAsync(ct))
            await _sink.DispatchAsync(msg, ct);
    }
    public async Task StopAsync(CancellationToken ct) { _cts.Cancel(); if (_task is not null) await Task.WhenAny(_task, Task.Delay(2000, ct)); }
}

public sealed class WsConsumerHostedService : IHostedService
{
    private readonly ChannelReader<WsMessage> _reader;
    private readonly WebSocketHub _hub;
    private readonly CancellationTokenSource _cts = new();
    private Task? _task;
    public WsConsumerHostedService(ChannelReader<WsMessage> reader, WebSocketHub hub)
    { _reader = reader; _hub = hub; }
    public Task StartAsync(CancellationToken ct) { _task = Task.Run(() => DrainAsync(_cts.Token)); return Task.CompletedTask; }
    private async Task DrainAsync(CancellationToken ct)
    {
        await foreach (var msg in _reader.ReadAllAsync(ct))
            await _hub.BroadcastAsync(msg);
    }
    public async Task StopAsync(CancellationToken ct) { _cts.Cancel(); if (_task is not null) await Task.WhenAny(_task, Task.Delay(2000, ct)); }
}
