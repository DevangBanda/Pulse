using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SignalBot.Journal.Data;

namespace SignalBot.App.Hosting;

/// <summary>
/// Checkpoints the SQLite WAL into the main database file on graceful shutdown
/// (05 §6 / 06 §7). Without this, journaled rows can sit in signals.db-wal across
/// the process boundary, and the copy-on-start backup (which copies only the .db
/// file) would miss them. Registered early so its StopAsync runs after the journal
/// consumer has drained. Best-effort: a failure is logged, never thrown.
/// </summary>
public sealed class DbCheckpointHostedService : IHostedService
{
    private readonly SqliteConnectionFactory _factory;
    private readonly ILogger<DbCheckpointHostedService> _log;

    public DbCheckpointHostedService(SqliteConnectionFactory factory, ILogger<DbCheckpointHostedService> log)
    {
        _factory = factory;
        _log = log;
    }

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopAsync(CancellationToken ct)
    {
        try
        {
            using var conn = _factory.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            cmd.ExecuteNonQuery();
            _log.LogInformation("WAL checkpoint completed on shutdown.");
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "WAL checkpoint on shutdown failed (best-effort).");
        }
        return Task.CompletedTask;
    }
}
