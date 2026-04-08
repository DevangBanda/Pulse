using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;

namespace SignalBot.Levels;

/// <summary>
/// Reads config/manual-levels.json into the LevelCache. Degrades gracefully:
/// a missing or malformed file logs a warning and leaves the cache unchanged
/// (09 §5 — levels degrade gracefully, never crash the app). Invalid rows are
/// skipped, valid rows kept. Time defaults use the injected IClock (determinism).
/// </summary>
public sealed class ManualJsonLevelProvider : ILevelProvider
{
    private readonly string _filePath;
    private readonly LevelCache _cache;
    private readonly LevelValidator _validator;
    private readonly IClock _clock;
    private readonly ILogger<ManualJsonLevelProvider> _log;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public ManualJsonLevelProvider(
        string filePath, LevelCache cache, LevelValidator validator,
        IClock clock, ILogger<ManualJsonLevelProvider> log)
    {
        _filePath = filePath;
        _cache = cache;
        _validator = validator;
        _clock = clock;
        _log = log;
    }

    public async Task LoadAsync(CancellationToken ct)
    {
        if (!File.Exists(_filePath))
        {
            _log.LogWarning("Manual levels file not found at {Path}; keeping current levels.", _filePath);
            return;
        }

        FileDoc? doc;
        try
        {
            await using var stream = File.OpenRead(_filePath);
            doc = await JsonSerializer.DeserializeAsync<FileDoc>(stream, JsonOpts, ct);
        }
        catch (JsonException ex)
        {
            _log.LogWarning(ex, "Manual levels file at {Path} is malformed; keeping current levels.", _filePath);
            return;
        }

        if (doc?.Levels is null)
        {
            _log.LogWarning("Manual levels file at {Path} has no levels; keeping current levels.", _filePath);
            return;
        }

        var validFrom = _clock.UtcNow;
        var accepted = new List<OptionsLevel>();
        foreach (var row in doc.Levels)
        {
            var level = Map(row, validFrom);
            var errors = _validator.Validate(level);
            if (errors.Count == 0)
                accepted.Add(level);
            else
                _log.LogWarning("Skipping invalid level {Type}@{Price}: {Errors}",
                    row.Type, row.Level, string.Join("; ", errors));
        }

        _cache.Replace(accepted);
        _log.LogInformation("Loaded {Count} manual level(s) from {Path}.", accepted.Count, _filePath);
    }

    public Task<IReadOnlyList<OptionsLevel>> GetActiveLevelsAsync(CancellationToken ct)
        => Task.FromResult(_cache.All);

    private static OptionsLevel Map(LevelRow row, DateTime validFromUtc) => new()
    {
        Id = Guid.NewGuid(),
        Source = "manual",
        SourceSymbol = row.SourceSymbol ?? "",
        TradeSymbol = row.TradeSymbol ?? "",
        LevelPrice = row.Level,
        LevelType = row.Type ?? "",
        Bias = ParseBias(row.Bias),
        Strength = row.Strength,
        Notes = row.Notes ?? "",
        ValidFromUtc = validFromUtc,
        ValidUntilUtc = null,
    };

    private static LevelBias ParseBias(string? bias) => bias?.Trim().ToUpperInvariant() switch
    {
        "SUPPORT" => LevelBias.Support,
        "RESISTANCE" => LevelBias.Resistance,
        "MAGNET" => LevelBias.Magnet,
        _ => LevelBias.Magnet,
    };

    private sealed record FileDoc(
        [property: JsonPropertyName("date")] string? Date,
        [property: JsonPropertyName("levels")] List<LevelRow>? Levels);

    private sealed record LevelRow(
        [property: JsonPropertyName("source_symbol")] string? SourceSymbol,
        [property: JsonPropertyName("trade_symbol")] string? TradeSymbol,
        [property: JsonPropertyName("level")] decimal Level,
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("bias")] string? Bias,
        [property: JsonPropertyName("strength")] int Strength,
        [property: JsonPropertyName("notes")] string? Notes);
}
