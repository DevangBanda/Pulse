using FluentAssertions;
using Microsoft.Data.Sqlite;
using SignalBot.Journal.Data;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class SchemaShapeTests : IDisposable
{
    private readonly string _dbPath;
    private readonly SqliteConnectionFactory _factory;

    public SchemaShapeTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"signalbot_schema_{Guid.NewGuid():N}.db");
        _factory = new SqliteConnectionFactory(_dbPath);
        new MigrationRunner(_factory).RunAsync().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(path)) File.Delete(path);
    }

    [Theory]
    [InlineData("schema_version")]
    [InlineData("trading_signals")]
    [InlineData("signal_outcomes")]
    [InlineData("market_snapshots")]
    public void AllRequiredTablesExist(string tableName)
    {
        TableExists(tableName).Should().BeTrue($"table '{tableName}' must exist");
    }

    [Theory]
    [InlineData("ix_trading_signals_symbol_created")]
    [InlineData("ix_trading_signals_session_date")]
    [InlineData("ix_market_snapshots_signal_id")]
    public void AllRequiredIndexesExist(string indexName)
    {
        IndexExists(indexName).Should().BeTrue($"index '{indexName}' must exist");
    }

    [Theory]
    [InlineData("trading_signals", "id")]
    [InlineData("trading_signals", "created_at_utc")]
    [InlineData("trading_signals", "symbol")]
    [InlineData("trading_signals", "direction")]
    [InlineData("trading_signals", "setup_type")]
    [InlineData("trading_signals", "level_id")]
    [InlineData("trading_signals", "level_price")]
    [InlineData("trading_signals", "score")]
    [InlineData("trading_signals", "features_json")]
    [InlineData("trading_signals", "alert_text")]
    [InlineData("trading_signals", "session_date")]
    [InlineData("signal_outcomes", "signal_id")]
    [InlineData("signal_outcomes", "outcome_recorded_at_utc")]
    [InlineData("signal_outcomes", "max_favorable_ticks")]
    [InlineData("signal_outcomes", "max_adverse_ticks")]
    [InlineData("signal_outcomes", "outcome_label")]
    [InlineData("signal_outcomes", "notes")]
    [InlineData("market_snapshots", "id")]
    [InlineData("market_snapshots", "signal_id")]
    [InlineData("market_snapshots", "snapshot_type")]
    [InlineData("market_snapshots", "captured_at_utc")]
    [InlineData("market_snapshots", "payload_json")]
    [InlineData("schema_version", "version")]
    [InlineData("schema_version", "applied_at")]
    public void RequiredColumnExists(string table, string column)
    {
        ColumnExists(table, column).Should().BeTrue($"column '{table}.{column}' must exist");
    }

    private bool TableExists(string name)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@n";
        cmd.Parameters.AddWithValue("@n", name);
        return (long)(cmd.ExecuteScalar() ?? 0L) == 1;
    }

    private bool IndexExists(string name)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name=@n";
        cmd.Parameters.AddWithValue("@n", name);
        return (long)(cmd.ExecuteScalar() ?? 0L) == 1;
    }

    private bool ColumnExists(string table, string column)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table})";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            if (reader.GetString(1) == column) return true;
        return false;
    }
}
