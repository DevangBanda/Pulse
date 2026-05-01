using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;

namespace SignalBot.Journal;

/// <summary>
/// Schedules market_snapshots around a signal. Writes AT_SIGNAL immediately at
/// emission and POST_SIGNAL_30S / POST_SIGNAL_5M when the EVENT-TIME horizon is
/// reached by subsequent events (causal, event-driven — no timers, no wall
/// clock; 05 §4). POST_* snapshots are OUTCOME/diagnostic data and must NEVER
/// feed a decision. Single-threaded — owned by the processing thread; it only
/// hands rows to the snapshot repository (via the journal writer in production).
/// </summary>
public sealed class OutcomeTracker
{
    private static readonly TimeSpan Post30S = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Post5M  = TimeSpan.FromMinutes(5);

    private readonly ISnapshotRepository _snapshots;
    private readonly IClock _clock;

    // Pending POST_* horizons keyed by signal; each has a deadline and whether it fired.
    private sealed class Pending
    {
        public required Guid SignalId { get; init; }
        public required string Symbol { get; init; }
        public required DateTime Deadline { get; init; }
        public required SnapshotType Type { get; init; }
    }

    private readonly List<Pending> _pending = new();

    public OutcomeTracker(ISnapshotRepository snapshots, IClock clock)
    {
        _snapshots = snapshots;
        _clock     = clock;
    }

    public void RecordAtSignal(TradingSignal signal, string snapshotJson, DateTime feedTimeUtc)
    {
        // Write AT_SIGNAL now (fire-and-forget — no await by design).
        _snapshots.InsertAsync(new MarketSnapshot
        {
            Id           = Guid.NewGuid(),
            SignalId     = signal.Id,
            Symbol       = signal.Symbol,
            SnapshotType = SnapshotType.AtSignal,
            JsonPayload  = snapshotJson,
            FeedTimeUtc  = feedTimeUtc,
            CreatedAtUtc = feedTimeUtc
        }, CancellationToken.None);

        // Schedule the two outcome/diagnostic horizons on EVENT time.
        _pending.Add(new Pending
        {
            SignalId = signal.Id, Symbol = signal.Symbol,
            Deadline = feedTimeUtc + Post30S, Type = SnapshotType.PostSignal30S
        });
        _pending.Add(new Pending
        {
            SignalId = signal.Id, Symbol = signal.Symbol,
            Deadline = feedTimeUtc + Post5M,  Type = SnapshotType.PostSignal5M
        });
    }

    public void OnEvent(MarketDataEvent ev, string snapshotJsonAtNow)
    {
        DateTime now = _clock.UtcNow;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var p = _pending[i];
            if (now >= p.Deadline)
            {
                // POST_* is diagnostic/outcome — must NEVER feed a decision.
                _snapshots.InsertAsync(new MarketSnapshot
                {
                    Id           = Guid.NewGuid(),
                    SignalId     = p.SignalId,
                    Symbol       = p.Symbol,
                    SnapshotType = p.Type,
                    JsonPayload  = snapshotJsonAtNow,
                    FeedTimeUtc  = now,
                    CreatedAtUtc = now
                }, CancellationToken.None);
                _pending.RemoveAt(i);
            }
        }
    }
}
