using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using SignalBot.Core.Models;
using SignalBot.Journal.Data;

namespace SignalBot.Journal;

/// <summary>
/// Persistence contract for <see cref="SignalOutcome"/> rows.
/// 1:1 with trading_signals: at most one outcome per signal_id.
/// </summary>
public interface IOutcomeRepository
{
    /// <summary>
    /// Insert or update the outcome for the given signal. The uniqueness is on
    /// signal_id — a second call with the same signal_id updates the existing row
    /// regardless of the supplied <see cref="SignalOutcome.Id"/>.
    /// </summary>
    Task UpsertAsync(SignalOutcome outcome, CancellationToken ct);
}

/// <summary>
/// Dapper-backed implementation of <see cref="IOutcomeRepository"/> over
/// the <c>signal_outcomes</c> SQLite table (migration 003). All timestamps
/// stored as ISO-8601 UTC strings; prices stored as REAL (double) and cast
/// to decimal at the I/O boundary per project rules.
/// </summary>
public sealed class OutcomeRepository : IOutcomeRepository
{
    private readonly SqliteConnectionFactory _factory;

    public OutcomeRepository(SqliteConnectionFactory factory) => _factory = factory;

    // 1:1 with signals. The PRIMARY KEY on signal_id (migration 001) guarantees
    // at most one outcome per signal. ON CONFLICT(signal_id) updates all mutable
    // fields regardless of the supplied row id.
    public async Task UpsertAsync(SignalOutcome o, CancellationToken ct)
    {
        const string sql = @"
INSERT INTO signal_outcomes
  (id, signal_id, was_taken, result, entry_price, exit_price, stop_price, target_price,
   mfe_ticks, mae_ticks, realized_r, max_possible_r,
   time_to_mfe_seconds, time_to_mae_seconds, time_to_target_seconds, time_to_stop_seconds,
   user_grade, user_notes, created_at_utc, updated_at_utc)
VALUES
  (@Id, @SignalId, @WasTaken, @Result, @EntryPrice, @ExitPrice, @StopPrice, @TargetPrice,
   @MfeTicks, @MaeTicks, @RealizedR, @MaxPossibleR,
   @TimeToMfeSeconds, @TimeToMaeSeconds, @TimeToTargetSeconds, @TimeToStopSeconds,
   @UserGrade, @UserNotes, @CreatedAtUtc, @UpdatedAtUtc)
ON CONFLICT(signal_id) DO UPDATE SET
   -- created_at_utc is intentionally excluded: it is written on first INSERT and
   -- must never be overwritten by a subsequent upsert (creation timestamp is immutable).
   id                      = excluded.id,
   was_taken               = excluded.was_taken,
   result                  = excluded.result,
   entry_price             = excluded.entry_price,
   exit_price              = excluded.exit_price,
   stop_price              = excluded.stop_price,
   target_price            = excluded.target_price,
   mfe_ticks               = excluded.mfe_ticks,
   mae_ticks               = excluded.mae_ticks,
   realized_r              = excluded.realized_r,
   max_possible_r          = excluded.max_possible_r,
   time_to_mfe_seconds     = excluded.time_to_mfe_seconds,
   time_to_mae_seconds     = excluded.time_to_mae_seconds,
   time_to_target_seconds  = excluded.time_to_target_seconds,
   time_to_stop_seconds    = excluded.time_to_stop_seconds,
   user_grade              = excluded.user_grade,
   user_notes              = excluded.user_notes,
   updated_at_utc          = excluded.updated_at_utc";

        await using var conn = _factory.Open();
        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Id                   = o.Id.ToString(),
            SignalId             = o.SignalId.ToString(),
            WasTaken             = o.WasTaken is null ? (long?)null : (o.WasTaken.Value ? 1L : 0L),
            o.Result,
            EntryPrice           = (double?)o.EntryPrice,
            ExitPrice            = (double?)o.ExitPrice,
            StopPrice            = (double?)o.StopPrice,
            TargetPrice          = (double?)o.TargetPrice,
            MfeTicks             = (long?)o.MfeTicks,
            MaeTicks             = (long?)o.MaeTicks,
            o.RealizedR,
            o.MaxPossibleR,
            TimeToMfeSeconds     = (long?)o.TimeToMfeSeconds,
            TimeToMaeSeconds     = (long?)o.TimeToMaeSeconds,
            TimeToTargetSeconds  = (long?)o.TimeToTargetSeconds,
            TimeToStopSeconds    = (long?)o.TimeToStopSeconds,
            o.UserGrade,
            o.UserNotes,
            CreatedAtUtc         = Iso(o.CreatedAtUtc),
            UpdatedAtUtc         = o.UpdatedAtUtc is { } u ? Iso(u) : (string?)null
        }, cancellationToken: ct));
    }

    private static string Iso(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("o", CultureInfo.InvariantCulture);
}
