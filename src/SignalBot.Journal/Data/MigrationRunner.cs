using Microsoft.Data.Sqlite;
using System.Reflection;

namespace SignalBot.Journal.Data;

public sealed class MigrationRunner(SqliteConnectionFactory factory) : IMigrationRunner
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        await using var conn = factory.Open();

        EnsureSchemaVersionTable(conn);

        var applied = GetAppliedVersions(conn);
        var migrations = DiscoverMigrations();

        foreach (var (version, sql) in migrations.Where(m => !applied.Contains(m.version)))
        {
            ct.ThrowIfCancellationRequested();
            using var tx = conn.BeginTransaction();
            try
            {
                ExecuteSql(conn, tx, sql);
                RecordVersion(conn, tx, version);
                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }
    }

    private static void EnsureSchemaVersionTable(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS schema_version (
                version    INTEGER PRIMARY KEY,
                applied_at TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    private static HashSet<int> GetAppliedVersions(SqliteConnection conn)
    {
        var set = new HashSet<int>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT version FROM schema_version";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) set.Add(reader.GetInt32(0));
        return set;
    }

    private static IEnumerable<(int version, string sql)> DiscoverMigrations()
    {
        var asm = typeof(MigrationRunner).Assembly;
        var prefix = $"{asm.GetName().Name}.Migrations.";

        return asm.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".sql"))
            .Select(name =>
            {
                var file = name[prefix.Length..];
                var versionStr = file.Split('_')[0];
                if (!int.TryParse(versionStr, out var version))
                    throw new InvalidOperationException($"Cannot parse version from migration '{name}'.");
                using var stream = asm.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                return (version, reader.ReadToEnd());
            })
            .OrderBy(m => m.version);
    }

    private static void ExecuteSql(SqliteConnection conn, SqliteTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void RecordVersion(SqliteConnection conn, SqliteTransaction tx, int version)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT OR IGNORE INTO schema_version (version, applied_at) VALUES (@v, @ts)";
        cmd.Parameters.AddWithValue("@v", version);
        cmd.Parameters.AddWithValue("@ts", DateTimeOffset.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }
}
