using System;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;

namespace SignalBot.App.Web.Dtos;

// Wire shape for /api/levels (camelCase via JSON options). Bias is the enum name
// ("Support"/"Resistance"/"Magnet"); the validator + repo are authoritative.
public sealed record LevelDto
{
    public string? Id { get; init; }
    public string Source { get; init; } = "manual";
    public string SourceSymbol { get; init; } = "";
    public string TradeSymbol { get; init; } = "";
    public decimal LevelPrice { get; init; }
    public string LevelType { get; init; } = "";
    public string Bias { get; init; } = "";
    public int Strength { get; init; }
    public string Notes { get; init; } = "";
    public DateTime? ValidFromUtc { get; init; }
    public DateTime? ValidUntilUtc { get; init; }

    public static LevelDto From(OptionsLevel l) => new()
    {
        Id = l.Id.ToString(),
        Source = l.Source,
        SourceSymbol = l.SourceSymbol,
        TradeSymbol = l.TradeSymbol,
        LevelPrice = l.LevelPrice,
        LevelType = l.LevelType,
        Bias = l.Bias.ToString(),
        Strength = l.Strength,
        Notes = l.Notes,
        ValidFromUtc = l.ValidFromUtc,
        ValidUntilUtc = l.ValidUntilUtc
    };

    // id: pass the route id for PUT; for POST a new Guid is minted.
    public OptionsLevel ToDomain(Guid id, IClock clock) => new()
    {
        Id = id,
        Source = string.IsNullOrWhiteSpace(Source) ? "manual" : Source,
        SourceSymbol = SourceSymbol,
        TradeSymbol = TradeSymbol,
        LevelPrice = LevelPrice,
        LevelType = LevelType,
        Bias = Enum.TryParse<LevelBias>(Bias, ignoreCase: true, out var b) ? b : default,
        Strength = Strength,
        Notes = Notes ?? "",
        ValidFromUtc = ValidFromUtc ?? clock.UtcNow,
        ValidUntilUtc = ValidUntilUtc
    };
}
