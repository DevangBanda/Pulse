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
            if (!OperatingSystem.IsWindows())
            {
                _log.Information("ALERT {SignalId} {Symbol} {Score}: {Title}",
                    s.Id, s.Symbol, s.FinalScore, FirstLine(formattedText));
                return Task.CompletedTask;
            }

            // Title = first line (e.g. "ES SHORT WATCH — 6425.00"); body = rest.
            var title = FirstLine(formattedText);
            var body = formattedText.Length > title.Length
                ? formattedText[(title.Length)..].TrimStart('\r', '\n')
                : "Manual confirmation required.";

#if WINDOWS
            WindowsToast.Show(title, body);
#else
            _log.Information("ALERT {SignalId} {Symbol} {Score}: {Title}",
                s.Id, s.Symbol, s.FinalScore, title);
#endif
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "DesktopNotificationSink failed for {SignalId}", s.Id);
        }
        return Task.CompletedTask;
    }

    private static string FirstLine(string text)
    {
        var nl = text.IndexOf('\n');
        return nl < 0 ? text : text[..nl].TrimEnd('\r');
    }
}
