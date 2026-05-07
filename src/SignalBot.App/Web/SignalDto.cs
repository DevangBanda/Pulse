using System;
using System.Collections.Generic;
using System.Text.Json;
using SignalBot.Core.Models;
using SignalBot.Journal;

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

    /// <summary>
    /// Maps a persisted <see cref="SignalRow"/> (read from the DB) to the wire DTO.
    /// Per-component scores (Absorption/Liquidity/MarketContext) are not stored in the
    /// trading_signals table; they default to 0 for rows read from persistence.
    /// Features are deserialized from the stored JSON blob.
    /// </summary>
    public static SignalDto From(SignalRow r)
    {
        Dictionary<string, double> features;
        try
        {
            features = string.IsNullOrWhiteSpace(r.FeaturesJson)
                ? new Dictionary<string, double>()
                : JsonSerializer.Deserialize<Dictionary<string, double>>(r.FeaturesJson)
                  ?? new Dictionary<string, double>();
        }
        catch (JsonException)
        {
            features = new Dictionary<string, double>();
        }

        return new SignalDto
        {
            Id                 = r.Id.ToString(),
            Symbol             = r.Symbol,
            Direction          = r.Direction,
            SetupType          = r.SetupType,
            LevelPrice         = r.LevelPrice,
            LevelType          = "",          // not stored in trading_signals (V0)
            LevelStrength      = 0,           // not stored in trading_signals (V0)
            LevelId            = r.LevelId?.ToString(),
            EntryReference     = r.LevelPrice, // best available proxy from the stored row
            Invalidation       = 0m,
            Target1            = null,
            Target2            = null,
            AbsorptionScore    = 0d,
            LiquidityScore     = 0d,
            MarketContextScore = 0d,
            FinalScore         = r.Score,
            TimestampUtc       = r.CreatedAtUtc.ToString("o"),
            Features           = features,
        };
    }
}
