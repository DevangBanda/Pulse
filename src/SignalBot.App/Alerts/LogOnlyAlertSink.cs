using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SignalBot.Alerts;
using SignalBot.Core.Models;

namespace SignalBot.App.Alerts;

/// <summary>
/// Always-on logging sink — keeps every alert observable in structured logs
/// regardless of whether desktop/sound sinks are enabled. Implements IAlertSink
/// so it participates in the AlertDispatcher fan-out alongside the real sinks.
/// </summary>
public sealed class LogOnlyAlertSink : IAlertSink
{
    private readonly ILogger<LogOnlyAlertSink> _log;

    public LogOnlyAlertSink(ILogger<LogOnlyAlertSink> log) => _log = log;

    public Task DispatchAsync(string formattedText, TradingSignal s, CancellationToken ct)
    {
        _log.LogInformation("[ALERT] {Symbol} score={Score:F1}\n{AlertText}",
            s.Symbol, s.FinalScore, formattedText);
        return Task.CompletedTask;
    }
}
