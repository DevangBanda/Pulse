using System.Threading;
using System.Threading.Tasks;
using SignalBot.Core.Models;

namespace SignalBot.Alerts;

/// <summary>
/// Contract for any channel that delivers a formatted alert to the user.
/// Implementations: LogOnlyAlertSink (0.2 stub), DesktopNotificationSink, SoundSink.
/// Each sink receives pre-formatted text so Format() runs only once per signal.
/// A throwing sink must never block or cancel other sinks — isolation is the
/// dispatcher's responsibility (06 §4).
/// </summary>
public interface IAlertSink
{
    /// <param name="formattedText">Human-readable alert text produced by AlertFormatter.</param>
    /// <param name="s">The originating signal (for metadata / routing decisions).</param>
    /// <param name="ct">Cancellation token — honour it promptly.</param>
    Task DispatchAsync(string formattedText, TradingSignal s, CancellationToken ct);
}
