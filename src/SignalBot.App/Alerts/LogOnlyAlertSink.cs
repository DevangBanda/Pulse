using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SignalBot.Core.Channels;

namespace SignalBot.App.Alerts;

/// <summary>
/// STUB — real desktop/sound sinks ship in milestone 0.6.
/// Logs the alert with the mandatory "Manual confirmation required." disclaimer so
/// the end-to-end path is observable in 0.2 without OS integration (ADR-0006).
/// </summary>
public sealed class LogOnlyAlertSink
{
    private readonly ILogger<LogOnlyAlertSink> _log;

    public LogOnlyAlertSink(ILogger<LogOnlyAlertSink> log) => _log = log;

    public Task DispatchAsync(AlertMessage msg, CancellationToken ct)
    {
        _log.LogInformation("{AlertText}", msg.Signal.AlertText);
        return Task.CompletedTask;
    }
}
