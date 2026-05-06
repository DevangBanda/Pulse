namespace SignalBot.Journal.Rows;

// Dapper materialization target for signal_outcomes rows.
// Columns mapped explicitly via SQL aliases.
internal sealed class OutcomeRow
{
    // Nullable: ALTER TABLE ADD COLUMN without a DEFAULT means rows inserted before
    // migration 003 will have NULL here. Callers (e.g. GetOutcomeAsync) map null → Guid.Empty.
    public string? Id { get; init; }
    public string SignalId { get; init; } = "";
    public long? WasTaken { get; init; }
    public string? Result { get; init; }
    public double? EntryPrice { get; init; }
    public double? ExitPrice { get; init; }
    public double? StopPrice { get; init; }
    public double? TargetPrice { get; init; }
    public long? MfeTicks { get; init; }
    public long? MaeTicks { get; init; }
    public double? RealizedR { get; init; }
    public double? MaxPossibleR { get; init; }
    public long? TimeToMfeSeconds { get; init; }
    public long? TimeToMaeSeconds { get; init; }
    public long? TimeToTargetSeconds { get; init; }
    public long? TimeToStopSeconds { get; init; }
    public string? UserGrade { get; init; }
    public string? UserNotes { get; init; }
    public string? CreatedAtUtc { get; init; }
    public string? UpdatedAtUtc { get; init; }
}
