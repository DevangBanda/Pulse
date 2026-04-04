using FluentAssertions;
using Microsoft.Data.Sqlite;
using SignalBot.Journal.Data;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class MigrationRunnerTests : IDisposable
{
    private readonly string _dbPath;
    private readonly SqliteConnectionFactory _factory;

    public MigrationRunnerTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"signalbot_test_{Guid.NewGuid():N}.db");
        _factory = new SqliteConnectionFactory(_dbPath);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(path)) File.Delete(path);
    }

    [Fact]
    public async Task RunAsync_CreatesSchemaVersionTable()
    {
        var runner = new MigrationRunner(_factory);
        await runner.RunAsync();

        await using var conn = _factory.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='schema_version'";
        var count = (long)(cmd.ExecuteScalar() ?? 0L);
        count.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_IsIdempotent()
    {
        var runner = new MigrationRunner(_factory);
        await runner.RunAsync();
        var act = async () => await runner.RunAsync();
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task RunAsync_RecordsMigrationVersion()
    {
        var runner = new MigrationRunner(_factory);
        await runner.RunAsync();

        await using var conn = _factory.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT version FROM schema_version ORDER BY version";
        await using var reader = cmd.ExecuteReader();
        reader.Read().Should().BeTrue();
        reader.GetInt32(0).Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_CreatesCoreTablesFromMigration001()
    {
        var runner = new MigrationRunner(_factory);
        await runner.RunAsync();

        await using var conn = _factory.Open();
        var tables = new[] { "trading_signals", "signal_outcomes", "market_snapshots" };
        foreach (var table in tables)
        {
            var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='{table}'";
            var count = (long)(cmd.ExecuteScalar() ?? 0L);
            count.Should().Be(1, $"table '{table}' should exist");
        }
    }
}
