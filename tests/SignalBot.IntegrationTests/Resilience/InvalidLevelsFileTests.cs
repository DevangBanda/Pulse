// tests/SignalBot.IntegrationTests/Resilience/InvalidLevelsFileTests.cs
// Milestone 0.7 Task 2 — invalid / missing levels file degrades gracefully.
// Covers 07 §8, 09 §4.6, manual guide F.2.
//
// These tests exercise ManualJsonLevelProvider and LevelValidator directly
// (no SignalEngine needed) to prove that bad file paths and malformed JSON
// never crash the process, and that invalid level rows are dropped quietly.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Levels;
using Xunit;

namespace SignalBot.IntegrationTests.Resilience;

public sealed class InvalidLevelsFileTests : IDisposable
{
    // Isolated temp directory — deleted in Dispose so no test-run litter.
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "sb-levels-" + Guid.NewGuid().ToString("N"));

    // Shared fixed clock (event-timestamp determinism; never DateTime.Now/UtcNow).
    private static readonly IClock Clock =
        new FixedClock(new DateTime(2026, 6, 26, 14, 30, 0, DateTimeKind.Utc));

    public InvalidLevelsFileTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch { /* best-effort */ }
    }

    // ─── helpers ─────────────────────────────────────────────────────────────

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>
    /// Build a ManualJsonLevelProvider wired to <paramref name="path"/>.
    /// Uses a fresh LevelCache so each test starts with an empty cache.
    /// </summary>
    private static ManualJsonLevelProvider Provider(string path)
        => new(path, new LevelCache(Clock), new LevelValidator(), Clock,
               NullLogger<ManualJsonLevelProvider>.Instance);

    // ─── tests ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Missing file → LoadAsync must not throw and GetActiveLevelsAsync returns
    /// an empty list (09 §4.6 — zero levels, not a crash).
    /// </summary>
    [Fact]
    public async Task Missing_file_does_not_throw_and_yields_no_levels()
    {
        var provider = Provider(Path.Combine(_dir, "does-not-exist.json"));

        var act = async () =>
        {
            await provider.LoadAsync(CancellationToken.None);
            return await provider.GetActiveLevelsAsync(CancellationToken.None);
        };

        var levels = (await act.Should().NotThrowAsync()).Subject;
        levels.Should().BeEmpty("missing file must result in zero levels, not a crash");
    }

    /// <summary>
    /// Malformed JSON → LoadAsync must not throw and GetActiveLevelsAsync
    /// returns an empty list (07 §8 — rejected gracefully).
    /// </summary>
    [Fact]
    public async Task Malformed_json_does_not_throw_and_yields_no_levels()
    {
        var path = WriteFile("manual-levels.json", "{ this is not valid json ");
        var provider = Provider(path);

        var act = async () =>
        {
            await provider.LoadAsync(CancellationToken.None);
            return await provider.GetActiveLevelsAsync(CancellationToken.None);
        };

        var levels = (await act.Should().NotThrowAsync()).Subject;
        levels.Should().BeEmpty("malformed JSON must result in zero levels, not a crash");
    }

    /// <summary>
    /// Empty levels array → provider loads fine but returns no active levels.
    /// The engine receives 0 levels and must emit 0 signals (09 §4.6).
    /// </summary>
    [Fact]
    public async Task Empty_levels_array_yields_no_active_levels()
    {
        var path = WriteFile("manual-levels.json", """
        {
          "date": "2026-06-26",
          "levels": []
        }
        """);
        var provider = Provider(path);

        await provider.LoadAsync(CancellationToken.None);
        var levels = await provider.GetActiveLevelsAsync(CancellationToken.None);

        levels.Should().BeEmpty("empty levels array must not produce any active levels");
    }

    /// <summary>
    /// Rows missing required fields are dropped; fully-valid rows survive.
    /// The first level row is missing trade_symbol (required) and has strength 0
    /// (out of range 1–10). The second row is fully valid and must be kept.
    /// </summary>
    [Fact]
    public async Task Rows_missing_required_fields_are_dropped_valid_rows_survive()
    {
        var path = WriteFile("manual-levels.json", """
        {
          "date": "2026-06-26",
          "levels": [
            { "source_symbol": "SPX", "level": 6425.00, "type": "CALL_WALL",
              "bias": "Resistance", "strength": 0 },
            { "source_symbol": "SPX", "trade_symbol": "ES", "level": 6450.00,
              "type": "PUT_WALL", "bias": "Support", "strength": 8 }
          ]
        }
        """);
        var provider = Provider(path);

        await provider.LoadAsync(CancellationToken.None);
        var levels = await provider.GetActiveLevelsAsync(CancellationToken.None);

        levels.Should().ContainSingle("only the valid row must survive");
        levels[0].TradeSymbol.Should().Be("ES");
        levels[0].LevelPrice.Should().Be(6450.00m);
        levels[0].Strength.Should().Be(8);
    }

    /// <summary>
    /// LevelValidator.Validate returns a non-empty list for each violated
    /// required field — it must never throw (07 §2, 08 §6).
    /// </summary>
    [Fact]
    public void LevelValidator_reports_each_required_field_violation_without_throwing()
    {
        var validator = new LevelValidator();
        var bad = new OptionsLevel
        {
            Id           = Guid.NewGuid(),
            Source       = "manual",
            SourceSymbol = "SPX",
            TradeSymbol  = "",           // required → error
            LevelPrice   = -1m,          // must be > 0 → error
            LevelType    = "CALL_WALL",
            Bias         = LevelBias.Resistance,
            Strength     = 0,            // must be 1–10 → error
            ValidFromUtc = Clock.UtcNow,
        };

        var errors = validator.Validate(bad);

        errors.Should().NotBeEmpty();
        errors.Should().Contain(e => e.Contains("TradeSymbol",  StringComparison.OrdinalIgnoreCase),
            "missing TradeSymbol must be reported");
        errors.Should().Contain(e => e.Contains("price",        StringComparison.OrdinalIgnoreCase)
                                   || e.Contains("LevelPrice",  StringComparison.OrdinalIgnoreCase),
            "non-positive price must be reported");
        errors.Should().Contain(e => e.Contains("strength",     StringComparison.OrdinalIgnoreCase)
                                   || e.Contains("Strength",    StringComparison.OrdinalIgnoreCase),
            "out-of-range strength must be reported");
    }

    // ─── FixedClock ──────────────────────────────────────────────────────────

    private sealed class FixedClock : IClock
    {
        private readonly DateTime _now;
        public FixedClock(DateTime now) => _now = now;
        public DateTime UtcNow => _now;
    }
}
