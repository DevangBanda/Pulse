using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SignalBot.Core.Models;

namespace SignalBot.Journal;

/// <summary>
/// Durable signal repository abstraction. Single writer (ISignalRepository owns the
/// SQLite connection), multiple readers. Implements the signal journal backing store (05 §1).
/// </summary>
public interface ISignalRepository
{
    /// <summary>
    /// Insert a new signal record into the journal.
    /// </summary>
    Task InsertAsync(TradingSignal s, CancellationToken ct);

    /// <summary>
    /// Query signals by filter (e.g., date range, symbol, setup type).
    /// </summary>
    Task<IReadOnlyList<SignalRow>> QueryAsync(SignalFilter f, CancellationToken ct);

    /// <summary>
    /// Retrieve a single signal by ID.
    /// </summary>
    Task<SignalRow?> GetAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// Query filter for signal lookups.
/// </summary>
public sealed class SignalFilter
{
    public SignalFilter() { }

    public DateTime? StartUtc { get; set; }
    public DateTime? EndUtc { get; set; }
    public string? Symbol { get; set; }
}

/// <summary>
/// Persisted signal row (read from journal).
/// </summary>
public sealed class SignalRow
{
    public Guid Id { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public required string Symbol { get; set; }
    public required string Direction { get; set; }
    public required string SetupType { get; set; }
    public Guid? LevelId { get; set; }
    public decimal LevelPrice { get; set; }
    public double Score { get; set; }
    public required string FeaturesJson { get; set; }
    public required string AlertText { get; set; }
    public required string SessionDate { get; set; }
}
