using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SignalBot.Core.Channels;

namespace SignalBot.Journal;

/// <summary>
/// Drains the journal channel and persists durable records (05 §4). Owns no engine
/// state; uses the single read-write SQLite connection via ISignalRepository. In
/// 0.2 it handles SignalJournalMsg → InsertAsync; snapshot persistence arrives in
/// 0.5/0.6. Runs on its own task (block-with-alarm backpressure, 02 §3).
/// </summary>
public sealed class JournalWriter
{
    private readonly ChannelReader<JournalMsg> _reader;
    private readonly ISignalRepository _signals;
    private readonly ILogger<JournalWriter> _log;

    public JournalWriter(ChannelReader<JournalMsg> reader, ISignalRepository signals, ILogger<JournalWriter> log)
    {
        _reader = reader;
        _signals = signals;
        _log = log;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        await foreach (var msg in _reader.ReadAllAsync(ct))
        {
            switch (msg)
            {
                case SignalJournalMsg sig:
                    await _signals.InsertAsync(sig.Signal, ct);
                    _log.LogInformation("Journaled signal {Id} {Symbol} {Dir} score {Score}.",
                        sig.Signal.Id, sig.Signal.Symbol, sig.Signal.Direction, sig.Signal.FinalScore);
                    break;
                case SnapshotJournalMsg:
                    _log.LogDebug("SnapshotJournalMsg received — snapshot persistence deferred to 0.5/0.6, ignoring.");
                    break;
            }
        }
    }
}
