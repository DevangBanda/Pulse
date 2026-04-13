using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using SignalBot.Core.Models;
using SignalBot.Journal.Data;

namespace SignalBot.Journal;

/// <summary>
/// Durable signal repository backed by SQLite (05 §1). Owns its own connection
/// via SqliteConnectionFactory. InsertAsync persists to trading_signals; Query/Get
/// are minimal stubs returning empty/null — full implementation deferred to 0.6.
/// </summary>
public sealed class SignalRepository : ISignalRepository
{
    private readonly SqliteConnectionFactory _factory;

    public SignalRepository(SqliteConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task InsertAsync(TradingSignal s, CancellationToken ct)
    {
        var featuresJson = BuildFeaturesJson(s);
        var alertText = $"{s.Symbol} {s.Direction} WATCH — {s.LevelPrice} · score {s.FinalScore:0.0} / 10 · Manual confirmation required.";

        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO trading_signals
                (id, created_at_utc, symbol, direction, setup_type, level_id,
                 level_price, score, features_json, alert_text, session_date)
            VALUES
                (@id, @created_at_utc, @symbol, @direction, @setup_type, @level_id,
                 @level_price, @score, @features_json, @alert_text, @session_date)
            """;

        cmd.Parameters.AddWithValue("@id", s.Id.ToString());
        cmd.Parameters.AddWithValue("@created_at_utc", s.TimestampUtc.ToString("o"));
        cmd.Parameters.AddWithValue("@symbol", s.Symbol);
        cmd.Parameters.AddWithValue("@direction", s.Direction.ToString());
        cmd.Parameters.AddWithValue("@setup_type", s.SetupType.ToString());
        cmd.Parameters.AddWithValue("@level_id", s.LevelId?.ToString() ?? "");
        cmd.Parameters.AddWithValue("@level_price", (double)s.LevelPrice);
        cmd.Parameters.AddWithValue("@score", s.FinalScore);
        cmd.Parameters.AddWithValue("@features_json", featuresJson);
        cmd.Parameters.AddWithValue("@alert_text", alertText);
        cmd.Parameters.AddWithValue("@session_date", s.TimestampUtc.ToString("yyyy-MM-dd"));

        await cmd.ExecuteNonQueryAsync(ct);
    }

    public Task<IReadOnlyList<SignalRow>> QueryAsync(SignalFilter f, CancellationToken ct)
    {
        // Stub — full query implementation deferred to 0.6.
        return Task.FromResult<IReadOnlyList<SignalRow>>(Array.Empty<SignalRow>());
    }

    public Task<SignalRow?> GetAsync(Guid id, CancellationToken ct)
    {
        // Stub — full lookup implementation deferred to 0.6.
        return Task.FromResult<SignalRow?>(null);
    }

    private static string BuildFeaturesJson(TradingSignal s)
    {
        if (s.Features is null)
            return "{}";

        var dict = new Dictionary<string, double>();
        foreach (var key in s.Features.Keys)
            dict[key.ToString()] = s.Features.Get(key);

        return dict.Count == 0 ? "{}" : JsonSerializer.Serialize(dict);
    }
}
