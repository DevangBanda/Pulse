using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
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

    public ProcessingLoop(ChannelReader<MarketDataEvent> input, EventDrivenClock clock, SignalEngine engine)
    {
        _input = input;
        _clock = clock;
        _engine = engine;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        await foreach (var ev in _input.ReadAllAsync(ct))
        {
            _clock.Advance(ev.FeedTimeUtc); // FIRST — before any book/window/score logic.
            _engine.OnEvent(ev);
        }
    }
}
