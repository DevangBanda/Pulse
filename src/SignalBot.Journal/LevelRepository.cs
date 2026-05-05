using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal.Data;
using SignalBot.Journal.Rows;

namespace SignalBot.Journal;

/// <summary>
/// Dapper-backed implementation of <see cref="ILevelRepository"/> over the
/// <c>manual_levels</c> SQLite table (migration 002). All timestamps are
/// stored as ISO-8601 UTC strings; enums are stored as upper-case text.
/// </summary>
public sealed class LevelRepository : ILevelRepository
{
    private readonly SqliteConnectionFactory _factory;
    private readonly IClock _clock;

    public LevelRepository(SqliteConnectionFactory factory, IClock clock)
    {
        _factory = factory;
        _clock   = clock;
    }

    public async Task<IReadOnlyList<OptionsLevel>> ListAsync(string? symbol, bool activeOnly, CancellationToken ct)
    {
        const string sql = @"
SELECT id              AS Id,
       source          AS Source,
       source_symbol   AS SourceSymbol,
       trade_symbol    AS TradeSymbol,
       level_price     AS LevelPrice,
       level_type      AS LevelType,
       bias            AS Bias,
       strength        AS Strength,
       notes           AS Notes,
       valid_from_utc  AS ValidFromUtc,
       valid_until_utc AS ValidUntilUtc
FROM manual_levels
WHERE (@symbol IS NULL OR trade_symbol = @symbol)
  AND (@activeOnly = 0 OR valid_until_utc IS NULL)
ORDER BY trade_symbol, level_price";

        await using var conn = _factory.Open();
        var rows = await conn.QueryAsync<LevelRow>(
            new CommandDefinition(sql, new { symbol, activeOnly = activeOnly ? 1 : 0 }, cancellationToken: ct));
        return rows.Select(Map).ToList();
    }

    public async Task<Guid> CreateAsync(OptionsLevel l, CancellationToken ct)
    {
        const string sql = @"
INSERT INTO manual_levels
  (id, source, source_symbol, trade_symbol, level_price, level_type, bias, strength, notes,
   valid_from_utc, valid_until_utc, created_at_utc, updated_at_utc)
VALUES
  (@Id, @Source, @SourceSymbol, @TradeSymbol, @LevelPrice, @LevelType, @Bias, @Strength, @Notes,
   @ValidFromUtc, @ValidUntilUtc, @CreatedAtUtc, NULL)";

        await using var conn = _factory.Open();
        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Id           = l.Id.ToString(),
            l.Source,
            l.SourceSymbol,
            l.TradeSymbol,
            LevelPrice   = (double)l.LevelPrice,
            l.LevelType,
            Bias         = l.Bias.ToString().ToUpperInvariant(),
            l.Strength,
            l.Notes,
            ValidFromUtc  = Iso(l.ValidFromUtc),
            ValidUntilUtc = l.ValidUntilUtc is { } u ? Iso(u) : (string?)null,
            CreatedAtUtc  = Iso(_clock.UtcNow)
        }, cancellationToken: ct));
        return l.Id;
    }

    public async Task<bool> UpdateAsync(OptionsLevel l, CancellationToken ct)
    {
        const string sql = @"
UPDATE manual_levels SET
  source_symbol   = @SourceSymbol,
  trade_symbol    = @TradeSymbol,
  level_price     = @LevelPrice,
  level_type      = @LevelType,
  bias            = @Bias,
  strength        = @Strength,
  notes           = @Notes,
  valid_from_utc  = @ValidFromUtc,
  valid_until_utc = @ValidUntilUtc,
  updated_at_utc  = @UpdatedAtUtc
WHERE id = @Id";

        await using var conn = _factory.Open();
        var rows = await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Id            = l.Id.ToString(),
            l.SourceSymbol,
            l.TradeSymbol,
            LevelPrice    = (double)l.LevelPrice,
            l.LevelType,
            Bias          = l.Bias.ToString().ToUpperInvariant(),
            l.Strength,
            l.Notes,
            ValidFromUtc  = Iso(l.ValidFromUtc),
            ValidUntilUtc = l.ValidUntilUtc is { } u ? Iso(u) : (string?)null,
            UpdatedAtUtc  = Iso(_clock.UtcNow)
        }, cancellationToken: ct));
        return rows > 0;
    }

    public async Task<bool> SoftDeleteAsync(Guid id, DateTime validUntilUtc, CancellationToken ct)
    {
        const string sql = @"
UPDATE manual_levels
SET valid_until_utc = @ValidUntilUtc,
    updated_at_utc  = @UpdatedAtUtc
WHERE id = @Id";

        await using var conn = _factory.Open();
        var rows = await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Id            = id.ToString(),
            ValidUntilUtc = Iso(validUntilUtc),
            UpdatedAtUtc  = Iso(_clock.UtcNow)
        }, cancellationToken: ct));
        return rows > 0;
    }

    // --- helpers ---

    private static string Iso(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc)
                .ToString("o", CultureInfo.InvariantCulture);

    private static DateTime ParseUtc(string s) =>
        DateTime.Parse(s, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private static OptionsLevel Map(LevelRow r) => new()
    {
        Id           = Guid.Parse(r.Id),
        Source       = r.Source,
        SourceSymbol = r.SourceSymbol,
        TradeSymbol  = r.TradeSymbol,
        LevelPrice   = (decimal)r.LevelPrice,
        LevelType    = r.LevelType,
        Bias         = Enum.Parse<LevelBias>(
                           char.ToUpperInvariant(r.Bias[0]) + r.Bias[1..].ToLowerInvariant()),
        Strength     = (int)r.Strength,
        Notes        = r.Notes ?? "",
        ValidFromUtc  = ParseUtc(r.ValidFromUtc),
        ValidUntilUtc = r.ValidUntilUtc is null ? null : ParseUtc(r.ValidUntilUtc)
    };
}
