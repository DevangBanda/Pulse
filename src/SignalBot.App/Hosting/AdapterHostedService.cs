using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SignalBot.Core.Models;
using SignalBot.MarketData;

namespace SignalBot.App.Hosting;

/// <summary>
/// Owns adapter lifecycle and the pump from adapter.Events into the bounded input
/// channel, plus the ProcessingLoop. On start: start the adapter, then run two
/// long-lived tasks — pump and processing loop. On stop: stop the adapter and
/// complete the input channel so the loop drains and exits (02 §5 lifecycle).
/// </summary>
public sealed class AdapterHostedService : IHostedService
{
    private readonly IMarketDataAdapter _adapter;
    private readonly Channel<MarketDataEvent> _input;
    private readonly ProcessingLoop _loop;
    private readonly string[] _symbols;
    private readonly ILogger<AdapterHostedService> _log;
    private readonly CancellationTokenSource _cts = new();
    private Task? _pumpTask;
    private Task? _loopTask;

    public AdapterHostedService(
        IMarketDataAdapter adapter, Channel<MarketDataEvent> input, ProcessingLoop loop,
        string[] symbols, ILogger<AdapterHostedService> log)
    {
        _adapter = adapter;
        _input = input;
        _loop = loop;
        _symbols = symbols;
        _log = log;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _log.LogInformation("Starting market-data adapter for {Symbols}.", string.Join(",", _symbols));
        await _adapter.StartAsync(_symbols, cancellationToken);
        _pumpTask = Task.Run(() => PumpAsync(_cts.Token));
        _loopTask = Task.Run(() => _loop.RunAsync(_cts.Token));
    }

    private async Task PumpAsync(CancellationToken ct)
    {
        await foreach (var ev in _adapter.Events.ReadAllAsync(ct))
        {
            try
            {
                await _input.Writer.WriteAsync(ev, ct);
            }
            catch (ChannelClosedException)
            {
                // channel was completed before pump finished → exit cleanly
                return;
            }
            catch (OperationCanceledException)
            {
                // pump cancelled → exit cleanly
                return;
            }
        }
        _input.Writer.TryComplete(); // adapter stream ended → let the loop drain.
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _adapter.StopAsync(cancellationToken);
        _input.Writer.TryComplete();
        _cts.Cancel();
        if (_pumpTask is not null) await Task.WhenAny(_pumpTask, Task.Delay(2000));
        if (_loopTask is not null) await Task.WhenAny(_loopTask, Task.Delay(2000));
    }
}
