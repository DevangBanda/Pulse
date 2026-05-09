using System;
using System.Threading;
using System.Threading.Tasks;
using Serilog;
using SignalBot.Core.Models;

namespace SignalBot.Alerts;

// Fires a desktop notification for each new signal. Fired by the BACKEND (08 §7)
// so alerts work even when the browser tab is backgrounded. V0 uses a balloon
// notification on Windows via NotifyIcon; any failure is isolated and logged.
public sealed class DesktopNotificationSink : IAlertSink
{
    private readonly ILogger _log;

    public DesktopNotificationSink(ILogger log) => _log = log;

    public Task DispatchAsync(string formattedText, TradingSignal s, CancellationToken ct)
    {
        try
        {
#if WINDOWS
            var title = $"{s.Symbol} {s.Direction} WATCH";
            WindowsToast.Show(title, formattedText);
#else
            _log.Information("[Desktop sink — Windows only, skipped on this OS]");
#endif
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "DesktopNotificationSink failed for {SignalId}", s.Id);
        }
        return Task.CompletedTask;
    }
}
