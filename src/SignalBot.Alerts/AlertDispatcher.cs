using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Serilog;
using SignalBot.Core.Channels;

namespace SignalBot.Alerts;

// Drains the alert channel, formats each signal ONCE, and fans out to every sink.
// Each sink call is isolated: a throwing/slow sink is logged and skipped, never
// blocking the engine or the other sinks (06 §4).
public sealed class AlertDispatcher
{
    private readonly AlertFormatter _formatter;
    private readonly IReadOnlyList<IAlertSink> _sinks;
    private readonly ILogger _log;

    public AlertDispatcher(AlertFormatter formatter, IReadOnlyList<IAlertSink> sinks, ILogger log)
    {
        _formatter = formatter;
        _sinks = sinks;
        _log = log;
    }

    public async Task RunAsync(ChannelReader<AlertMessage> reader, CancellationToken ct)
    {
        try
        {
            while (await reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                while (reader.TryRead(out var msg))
                {
                    var text = _formatter.Format(msg.Signal);
                    foreach (var sink in _sinks)
                    {
                        try
                        {
                            await sink.DispatchAsync(text, msg.Signal, ct).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            _log.Warning(ex, "Alert sink {Sink} failed for signal {SignalId}",
                                sink.GetType().Name, msg.Signal.Id);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // graceful shutdown
        }
    }
}
