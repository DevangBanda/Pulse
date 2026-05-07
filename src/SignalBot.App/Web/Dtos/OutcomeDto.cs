using System;
using SignalBot.Core.Models;
using SignalBot.Core.Time;

namespace SignalBot.App.Web.Dtos;

public sealed record OutcomeDto
{
    public bool? WasTaken { get; init; }
    public string? Result { get; init; }            // WIN / LOSS / SCRATCH / null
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

    public static OutcomeDto From(SignalOutcome o) => new()
    {
        WasTaken           = o.WasTaken,
        Result             = o.Result,
        EntryPrice         = o.EntryPrice,
        ExitPrice          = o.ExitPrice,
        StopPrice          = o.StopPrice,
        TargetPrice        = o.TargetPrice,
        MfeTicks           = o.MfeTicks,
        MaeTicks           = o.MaeTicks,
        RealizedR          = o.RealizedR,
        MaxPossibleR       = o.MaxPossibleR,
        TimeToMfeSeconds   = o.TimeToMfeSeconds,
        TimeToMaeSeconds   = o.TimeToMaeSeconds,
        TimeToTargetSeconds = o.TimeToTargetSeconds,
        TimeToStopSeconds  = o.TimeToStopSeconds,
        UserGrade          = o.UserGrade,
        UserNotes          = o.UserNotes
    };

    public SignalOutcome ToDomain(Guid signalId, IClock clock) => new()
    {
        Id                  = Guid.NewGuid(),
        SignalId            = signalId,
        WasTaken            = WasTaken,
        Result              = Result,
        EntryPrice          = EntryPrice,
        ExitPrice           = ExitPrice,
        StopPrice           = StopPrice,
        TargetPrice         = TargetPrice,
        MfeTicks            = MfeTicks,
        MaeTicks            = MaeTicks,
        RealizedR           = RealizedR,
        MaxPossibleR        = MaxPossibleR,
        TimeToMfeSeconds    = TimeToMfeSeconds,
        TimeToMaeSeconds    = TimeToMaeSeconds,
        TimeToTargetSeconds = TimeToTargetSeconds,
        TimeToStopSeconds   = TimeToStopSeconds,
        UserGrade           = UserGrade,
        UserNotes           = UserNotes,
        CreatedAtUtc        = clock.UtcNow,
        UpdatedAtUtc        = clock.UtcNow
    };
}
