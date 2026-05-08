using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Serilog;
using SignalBot.Core.Models;

namespace SignalBot.Alerts;

// Plays a short sound on each new signal. Windows-only (System.Media); on any
// other OS or a missing file it logs and no-ops — a sound failure never blocks
// the dispatcher (06 §4). NOT a logic assembly: real I/O is allowed here.
public sealed class SoundSink : IAlertSink
{
    private readonly string? _wavPath;
    private readonly ILogger _log;

    public SoundSink(string? wavPath, ILogger log)
    {
        _wavPath = wavPath;
        _log = log;
    }

    public Task DispatchAsync(string formattedText, TradingSignal s, CancellationToken ct)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                _log.Debug("SoundSink no-op (non-Windows) for {SignalId}", s.Id);
                return Task.CompletedTask;
            }

#if WINDOWS
            if (!string.IsNullOrWhiteSpace(_wavPath) && File.Exists(_wavPath))
            {
                using var player = new System.Media.SoundPlayer(_wavPath);
                player.Play(); // async fire-and-forget within the OS
            }
            else
            {
                System.Media.SystemSounds.Exclamation.Play();
            }
#endif
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "SoundSink failed for {SignalId}", s.Id);
        }
        return Task.CompletedTask;
    }
}
