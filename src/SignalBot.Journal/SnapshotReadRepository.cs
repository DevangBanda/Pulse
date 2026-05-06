using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using SignalBot.Core.Models;
using SignalBot.Journal.Data;
using SignalBot.Journal.Rows;

namespace SignalBot.Journal;

/// <summary>
/// Lightweight read-side view of a market snapshot row for query results.
/// </summary>
public sealed record SnapshotReadRow(string SnapshotType, string JsonPayload, DateTime FeedTimeUtc);

/// <summary>
/// Read-only query contract for market_snapshots and signal_outcomes.
/// Separated from the write-side repositories to keep read paths composable
/// without coupling to the mutation APIs.
/// </summary>
public interface ISnapshotReadRepository
{
    /// <summary>Returns all market snapshots for a signal, ordered by feed time.</summary>
    Task<IReadOnlyList<SnapshotReadRow>> ListForSignalAsync(Guid signalId, CancellationToken ct);

    /// <summary>Returns the outcome for a signal, or <c>null</c> if none has been recorded.</summary>
    Task<SignalOutcome?> GetOutcomeAsync(Guid signalId, CancellationToken ct);

    /// <summary>Returns the count of outcome rows for a signal (0 or 1 due to 1:1 constraint).</summary>
    Task<int> CountOutcomesForSignalAsync(Guid signalId, CancellationToken ct);
}

/// <summary>
/// Dapper-backed implementation of <see cref="ISnapshotReadRepository"/> over
/// <c>market_snapshots</c> and <c>signal_outcomes</c> (migrations 001/003).
/// </summary>
public sealed class SnapshotReadRepository : ISnapshotReadRepository
{
    private readonly SqliteConnectionFactory _factory;

    public SnapshotReadRepository(SqliteConnectionFactory factory) => _factory = factory;

    public async Task<IReadOnlyList<SnapshotReadRow>> ListForSignalAsync(Guid signalId, CancellationToken ct)
    {
        // Uses the new columns added in migration 003.
        const string sql = @"
SELECT snapshot_type AS SnapshotType,
       json_payload  AS JsonPayload,
       feed_time_utc AS FeedTimeUtc
FROM   market_snapshots
WHERE  signal_id = @SignalId
ORDER  BY feed_time_utc";

        await using var conn = _factory.Open();
        var rows = await conn.QueryAsync<(string SnapshotType, string JsonPayload, string FeedTimeUtc)>(
            new CommandDefinition(sql, new { SignalId = signalId.ToString() }, cancellationToken: ct));

        return rows
            .Select(r => new SnapshotReadRow(r.SnapshotType, r.JsonPayload, ParseUtc(r.FeedTimeUtc)))
            .ToList();
    }

    public async Task<int> CountOutcomesForSignalAsync(Guid signalId, CancellationToken ct)
    {
        const string sql = "SELECT COUNT(*) FROM signal_outcomes WHERE signal_id = @SignalId";

        await using var conn = _factory.Open();
        return await conn.ExecuteScalarAsync<int>(
            new CommandDefinition(sql, new { SignalId = signalId.ToString() }, cancellationToken: ct));
    }

    public async Task<SignalOutcome?> GetOutcomeAsync(Guid signalId, CancellationToken ct)
    {
        const string sql = @"
SELECT id                       AS Id,
       signal_id                AS SignalId,
       was_taken                AS WasTaken,
       result                   AS Result,
       entry_price              AS EntryPrice,
       exit_price               AS ExitPrice,
       stop_price               AS StopPrice,
       target_price             AS TargetPrice,
       mfe_ticks                AS MfeTicks,
       mae_ticks                AS MaeTicks,
       realized_r               AS RealizedR,
       max_possible_r           AS MaxPossibleR,
       time_to_mfe_seconds      AS TimeToMfeSeconds,
       time_to_mae_seconds      AS TimeToMaeSeconds,
       time_to_target_seconds   AS TimeToTargetSeconds,
       time_to_stop_seconds     AS TimeToStopSeconds,
       user_grade               AS UserGrade,
       user_notes               AS UserNotes,
       created_at_utc           AS CreatedAtUtc,
       updated_at_utc           AS UpdatedAtUtc
FROM   signal_outcomes
WHERE  signal_id = @SignalId
LIMIT  1";

        await using var conn = _factory.Open();
        var r = await conn.QuerySingleOrDefaultAsync<OutcomeRow>(
            new CommandDefinition(sql, new { SignalId = signalId.ToString() }, cancellationToken: ct));

        if (r is null) return null;

        return new SignalOutcome
        {
            // Guid.Empty is safe here: no V0 code path reads outcome rows that predate
            // migration 003 as a meaningful identity (those rows have no usable Id anyway).
            Id                    = r.Id is not null ? Guid.Parse(r.Id) : Guid.Empty,
            SignalId              = Guid.Parse(r.SignalId),
            WasTaken              = r.WasTaken is null ? null : r.WasTaken != 0,
            Result                = r.Result,
            EntryPrice            = (decimal?)r.EntryPrice,
            ExitPrice             = (decimal?)r.ExitPrice,
            StopPrice             = (decimal?)r.StopPrice,
            TargetPrice           = (decimal?)r.TargetPrice,
            MfeTicks              = (int?)r.MfeTicks,
            MaeTicks              = (int?)r.MaeTicks,
            RealizedR             = r.RealizedR,
            MaxPossibleR          = r.MaxPossibleR,
            TimeToMfeSeconds      = (int?)r.TimeToMfeSeconds,
            TimeToMaeSeconds      = (int?)r.TimeToMaeSeconds,
            TimeToTargetSeconds   = (int?)r.TimeToTargetSeconds,
            TimeToStopSeconds     = (int?)r.TimeToStopSeconds,
            UserGrade             = r.UserGrade,
            UserNotes             = r.UserNotes,
            CreatedAtUtc          = r.CreatedAtUtc is not null ? ParseUtc(r.CreatedAtUtc) : default,
            UpdatedAtUtc          = r.UpdatedAtUtc is not null ? ParseUtc(r.UpdatedAtUtc) : null
        };
    }

    // Guard against empty strings that can arise from rows inserted before migration 003,
    // where feed_time_utc (or similar columns) may have been stored as "".
    // Return DateTime.MinValue rather than throwing FormatException.
    private static DateTime ParseUtc(string s) =>
        string.IsNullOrEmpty(s)
            ? DateTime.MinValue
            : DateTime.Parse(s, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
}
