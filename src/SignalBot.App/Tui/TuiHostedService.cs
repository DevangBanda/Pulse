using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Serilog;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace SignalBot.App.Tui;

/// <summary>
/// Owns the terminal render loop. Reads the newest UiSnapshot each tick and redraws via
/// Spectre's Live display at the configured cadence. Runs only on an interactive console;
/// when stdout is redirected it becomes a no-op so the pipeline still runs headless.
/// A render exception is logged and swallowed so a bad frame never kills monitoring.
/// </summary>
public sealed class TuiHostedService : IHostedService
{
    private readonly ChannelReader<UiSnapshot> _snapshots;
    private readonly SignalFeed _signals;
    private readonly TuiRenderer _renderer;
    private readonly IAnsiConsole _console;
    private readonly Serilog.ILogger _log;
    private readonly TimeSpan _interval;
    private readonly bool _run;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public TuiHostedService(
        ChannelReader<UiSnapshot> snapshots, SignalFeed signals, TuiRenderer renderer,
        IAnsiConsole console, Serilog.ILogger log, int refreshHz, bool outputRedirected)
    {
        _snapshots = snapshots;
        _signals = signals;
        _renderer = renderer;
        _console = console;
        _log = log;
        _interval = TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, refreshHz));
        _run = ShouldRun(outputRedirected);
    }

    /// <summary>Testable guard: the live loop runs only on an interactive (non-redirected) console.</summary>
    public static bool ShouldRun(bool outputRedirected) => !outputRedirected;

    public Task StartAsync(CancellationToken ct)
    {
        if (!_run)
        {
            _log.Warning("TUI disabled: stdout is not an interactive console; running headless.");
            return Task.CompletedTask;
        }
        _loop = Task.Run(() => RunAsync(_cts.Token));
        return Task.CompletedTask;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        UiSnapshot? latest = null;
        try
        {
            await _console.Live(new Text(string.Empty)).StartAsync(async ctx =>
            {
                using var timer = new PeriodicTimer(_interval);
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    while (_snapshots.TryRead(out var s)) latest = s;
                    try
                    {
                        IRenderable frame = latest is null
                            ? new Text("Waiting for market data…")
                            : _renderer.Render(latest, _signals.Snapshot());
                        ctx.UpdateTarget(frame);
                        ctx.Refresh();
                    }
                    catch (Exception ex)
                    {
                        _log.Warning(ex, "TUI render frame failed; continuing.");
                    }
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // graceful shutdown
        }
    }

    public async Task StopAsync(CancellationToken ct)
    {
        _cts.Cancel();
        if (_loop is not null)
            await Task.WhenAny(_loop, Task.Delay(2000, ct)).ConfigureAwait(false);
    }
}
