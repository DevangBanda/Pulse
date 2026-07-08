using Serilog;
using SignalBot.App;
using SignalBot.Core.Time;
using SignalBot.Journal.Data;
using SignalBot.Levels;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var app = CompositionRoot.Build(args);

    // Backup-on-start (05 §6). Whitelisted host wall-clock use for the stamp.
    var configuration = app.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
    var dbCfg = app.Services.GetRequiredService<SignalBot.Core.Config.AppConfig>();
    var dbPath = dbCfg.DatabasePath;
    var backupDir = configuration["Backup:BackupDirectory"] is { Length: > 0 } bd
        ? bd
        : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dbPath)) ?? "data", "backups");
    var retention = int.TryParse(configuration["Backup:RetentionCount"], out var r) ? r : 7;

    // Checkpoint any WAL left by a prior (possibly unclean) shutdown INTO signals.db
    // before copying, so the backup is a complete point-in-time file (the copy only
    // takes the .db, not the -wal). No-op when there is nothing to merge.
    if (File.Exists(dbPath))
    {
        try
        {
            var factory = app.Services.GetRequiredService<SignalBot.Journal.Data.SqliteConnectionFactory>();
            using var conn = factory.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            cmd.ExecuteNonQuery();
        }
        catch (Exception ckEx)
        {
            Log.Warning(ckEx, "Pre-backup WAL checkpoint failed (best-effort); backup may omit WAL-only rows.");
        }
    }

    var backup = SignalBot.Journal.DbBackupService.BackupOnStart(dbPath, backupDir, retention, DateTime.UtcNow);
    if (backup is not null)
        Log.Information("DB backup created at {BackupPath}", backup);

    var migrationRunner = app.Services.GetRequiredService<IMigrationRunner>();
    await migrationRunner.RunAsync();

    // Advance the event-driven clock to wall-clock time so ManualJsonLevelProvider
    // uses a non-default ValidFromUtc and the seed level is not filtered out.
    var edClock = (EventDrivenClock)app.Services.GetRequiredService<IClock>();
    edClock.Advance(DateTime.UtcNow);

    var levels = app.Services.GetRequiredService<ManualJsonLevelProvider>();
    await levels.LoadAsync(CancellationToken.None);

    StartupBanner.Log(Log.Logger, new[]
    {
        Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
        Path.Combine(AppContext.BaseDirectory, "config", "signal-thresholds.json"),
        Path.Combine(AppContext.BaseDirectory, "config", "instruments.json"),
        Path.Combine(AppContext.BaseDirectory, "config", "manual-levels.json"),
    });
    Log.Information("GEX-L2 Signal Bot starting");
    await app.RunAsync();
}
catch (Exception ex) when (ex is not OperationCanceledException)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

return 0;

public partial class Program { }
