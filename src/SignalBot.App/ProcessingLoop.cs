using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using SignalBot.App.Tui;
using SignalBot.App.Web;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Signals;

namespace SignalBot.App;

/// <summary>
/// The permanent processing thread (02 §1,§3). It is the ONLY reader of the input
/// channel and the only writer of engine state. For every event it advances the
/// event-driven clock FIRST (clock-first rule), then calls SignalEngine.OnEvent.
/// Returns when the input channel completes (finite replay or graceful shutdown).
/// No DB/UI/file/network work happens here.
/// </summary>
public sealed class ProcessingLoop
{
    private readonly ChannelReader<MarketDataEvent> _input;
    private readonly EventDrivenClock _clock;
    private readonly SignalEngine _engine;
    private readonly MetricsRegistry? _metrics;
    private readonly UiSnapshotPublisher? _uiPublisher;

    // Diagnostics-only rate bucket. Uses wall-clock (Stopwatch) deliberately: this is
    // observability, not signal logic, so the "no wall-clock on the hot path" rule
    // (which guards signal determinism) does not apply here.
    private long _bucketStartTs;
    private int _bucketCount;
    private string? _bucketSymbol;

    public ProcessingLoop(ChannelReader<MarketDataEvent> input, EventDrivenClock clock, SignalEngine engine,
        MetricsRegistry? metrics = null, UiSnapshotPublisher? uiPublisher = null)
    {
        _input = input;
        _clock = clock;
        _engine = engine;
        _metrics = metrics;
        _uiPublisher = uiPublisher;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        await foreach (var ev in _input.ReadAllAsync(ct))
        {
            long startTs = Stopwatch.GetTimestamp();
            _clock.Advance(ev.FeedTimeUtc); // FIRST — before any book/window/score logic.
            _engine.OnEvent(ev);
            _uiPublisher?.Observe(ev);

            if (_metrics is not null)
            {
                _metrics.RecordProcessingLatencyMs(Stopwatch.GetElapsedTime(startTs).TotalMilliseconds);
                _metrics.SetChannelDepth("input", _input.Count);
                RecordEventRate(ev.Symbol, startTs);
            }
        }

        // Flush the final partial bucket so a short/one-shot feed (e.g. the scripted
        // scenario) still reports the rate it processed rather than leaving it empty.
        if (_metrics is not null && _bucketCount > 0 && _bucketSymbol is not null)
        {
            var elapsed = Stopwatch.GetElapsedTime(_bucketStartTs).TotalSeconds;
            if (elapsed > 0) _metrics.SetEventsPerSec(_bucketSymbol, _bucketCount / elapsed);
        }

        _uiPublisher?.Flush();
    }

    // Tumbling ~1 s window → events-per-second per symbol.
    private void RecordEventRate(string symbol, long nowTs)
    {
        if (_bucketStartTs == 0) { _bucketStartTs = nowTs; _bucketSymbol = symbol; }
        _bucketCount++;
        var elapsed = Stopwatch.GetElapsedTime(_bucketStartTs, nowTs);
        if (elapsed.TotalMilliseconds >= 1000)
        {
            _metrics!.SetEventsPerSec(_bucketSymbol ?? symbol, _bucketCount / elapsed.TotalSeconds);
            _bucketStartTs = nowTs;
            _bucketCount = 0;
            _bucketSymbol = symbol;
        }
    }
}
