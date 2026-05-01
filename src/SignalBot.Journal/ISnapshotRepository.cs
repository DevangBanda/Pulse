using SignalBot.Core.Models;

namespace SignalBot.Journal;

/// <summary>
/// Write-side repository for market_snapshots rows. Implementations are SQLite
/// (production) or in-memory (tests). See 05 §3.
/// </summary>
public interface ISnapshotRepository
{
    /// <summary>
    /// Persist a single market snapshot. Called fire-and-forget from the hot
    /// path — the implementation must not throw synchronously.
    /// </summary>
    Task InsertAsync(MarketSnapshot snapshot, CancellationToken ct);
}
