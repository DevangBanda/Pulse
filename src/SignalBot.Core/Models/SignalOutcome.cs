namespace SignalBot.Core.Models;

public sealed record SignalOutcome
{
    public Guid Id { get; init; }
    public Guid SignalId { get; init; }
    public bool? WasTaken { get; init; }
    public string? Result { get; init; }
    public decimal? EntryPrice { get; init; }
    public decimal? ExitPrice { get; init; }
    public decimal? StopPrice { get; init; }
    public decimal? TargetPrice { get; init; }
    public int? MfeTicks { get; init; }
    public int? MaeTicks { get; init; }
    public double? RealizedR { get; init; }
    public double? MaxPossibleR { get; init; }
    public int? TimeToMfeSeconds { get; init; }
    public int? TimeToMaeSeconds { get; init; }
    public int? TimeToTargetSeconds { get; init; }
    public int? TimeToStopSeconds { get; init; }
    public string? UserGrade { get; init; }
    public string? UserNotes { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? UpdatedAtUtc { get; init; }
}
