using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using SignalBot.Journal.Data;
using SignalBot.Journal.Rows;

namespace SignalBot.Journal;

/// <summary>
/// Persistence contract for <c>signal_tags</c> rows.
/// </summary>
public interface ITagRepository
{
    /// <summary>Adds a tag for the given signal. Silently ignores duplicates (signal_id, tag) pairs.</summary>
    Task AddAsync(Guid signalId, string tag, DateTime createdAtUtc, CancellationToken ct);

    /// <summary>Returns all tags for the given signal, ordered by creation time.</summary>
    Task<IReadOnlyList<string>> ListAsync(Guid signalId, CancellationToken ct);
}

/// <summary>
/// Dapper-backed implementation of <see cref="ITagRepository"/> over the
/// <c>signal_tags</c> SQLite table (migration 003).
/// </summary>
public sealed class TagRepository : ITagRepository
{
    private readonly SqliteConnectionFactory _factory;

    public TagRepository(SqliteConnectionFactory factory) => _factory = factory;

    public async Task AddAsync(Guid signalId, string tag, DateTime createdAtUtc, CancellationToken ct)
    {
        // INSERT OR IGNORE honours the UNIQUE(signal_id, tag) constraint without throwing.
        const string sql = @"
INSERT OR IGNORE INTO signal_tags (id, signal_id, tag, created_at_utc)
VALUES (@Id, @SignalId, @Tag, @CreatedAtUtc)";

        await using var conn = _factory.Open();
        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Id           = Guid.NewGuid().ToString(),
            SignalId     = signalId.ToString(),
            Tag          = tag,
            CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc)
                               .ToString("o", CultureInfo.InvariantCulture)
        }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<string>> ListAsync(Guid signalId, CancellationToken ct)
    {
        const string sql = @"
SELECT id AS Id, signal_id AS SignalId, tag AS Tag, created_at_utc AS CreatedAtUtc
FROM signal_tags
WHERE signal_id = @SignalId
ORDER BY created_at_utc";

        await using var conn = _factory.Open();
        var rows = await conn.QueryAsync<TagRow>(
            new CommandDefinition(sql, new { SignalId = signalId.ToString() }, cancellationToken: ct));
        return rows.Select(r => r.Tag).ToList();
    }
}
