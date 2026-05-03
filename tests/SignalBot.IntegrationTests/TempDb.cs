using System;
using System.IO;
using System.Threading;
using SignalBot.Journal.Data;

namespace SignalBot.IntegrationTests;

/// <summary>
/// Creates a temporary SQLite database, runs all migrations, and cleans up on dispose.
/// Used as a per-test fixture to get a fully-migrated, isolated database.
/// </summary>
public sealed class TempDb : IDisposable
{
    private readonly string _path = Path.Combine(
        Path.GetTempPath(), $"sbtest-{Guid.NewGuid():N}.db");

    public SqliteConnectionFactory Factory { get; }

    public TempDb()
    {
        Factory = new SqliteConnectionFactory(_path);
        new MigrationRunner(Factory).RunAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        try { File.Delete(_path); }           catch { /* best effort */ }
        try { File.Delete(_path + "-wal"); }  catch { /* best effort */ }
        try { File.Delete(_path + "-shm"); }  catch { /* best effort */ }
    }
}
