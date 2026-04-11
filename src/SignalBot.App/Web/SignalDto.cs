using System.Collections.Generic;
using SignalBot.Core.Models;

namespace SignalBot.App.Web;

/// <summary>
/// Wire DTO for a TradingSignal (08 §6). Serialized camelCase, decimals → JSON
/// numbers, enums → strings, IFeatureSet flattened to a features object. This is
/// the single mapper; the dashboard signal card consumes exactly this shape.
/// </summary>
public sealed record SignalDto
{
    public string Id { get; init; } = "";
    public string Symbol { get; init; } = "";
    public string Direction { get; init; } = "";
    public string SetupType { get; init; } = "";
    public decimal LevelPrice { get; init; }
    public string LevelType { get; init; } = "";
    public int LevelStrength { get; init; }
    public string? LevelId { get; init; }
    public decimal EntryReference { get; init; }
    public decimal Invalidation { get; init; }
    public decimal? Target1 { get; init; }
    public decimal? Target2 { get; init; }
    public double AbsorptionScore { get; init; }
    public double LiquidityScore { get; init; }
    public double MarketContextScore { get; init; }
    public double FinalScore { get; init; }
    public string TimestampUtc { get; init; } = "";
    public IReadOnlyDictionary<string, double> Features { get; init; } = new Dictionary<string, double>();

    public static SignalDto From(TradingSignal s)
    {
        var features = new Dictionary<string, double>();
        foreach (var key in s.Features.Keys)
            features[key.ToString()] = s.Features.Get(key);

        return new SignalDto
        {
            Id = s.Id.ToString(),
            Symbol = s.Symbol,
            Direction = s.Direction.ToString(),
            SetupType = s.SetupType.ToString(),
            LevelPrice = s.LevelPrice,
            LevelType = s.LevelType,
            LevelStrength = s.LevelStrength,
            LevelId = s.LevelId?.ToString(),
            EntryReference = s.EntryReference,
            Invalidation = s.Invalidation,
            Target1 = s.Target1,
            Target2 = s.Target2,
            AbsorptionScore = s.AbsorptionScore,
            LiquidityScore = s.LiquidityScore,
            MarketContextScore = s.MarketContextScore,
            FinalScore = s.FinalScore,
            TimestampUtc = s.TimestampUtc.ToString("o"),
            Features = features,
        };
    }
}
