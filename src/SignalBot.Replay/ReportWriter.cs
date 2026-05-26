using System.Globalization;
using System.Text;
using System.Text.Json;
using SignalBot.Core.Enums;

namespace SignalBot.Replay;

/// <summary>
/// Writes replay results to CSV (per-signal rows) and summary JSON.
/// Research / decision-support output only — no execution, no orders.
/// </summary>
public static class ReportWriter
{
    private static readonly FeatureKey[] FeatureCols = Enum.GetValues<FeatureKey>();

    // Precondition: all CSV fields are enum/numeric/controlled strings (no commas, quotes, or
    // newlines), so RFC-4180 escaping is intentionally omitted; revisit if a free-text column is added.
    public static void WriteCsv(ReplayResult result, string path)
    {
        var sb = new StringBuilder();
        var header = new List<string>
        {
            "timestampUtc", "symbol", "direction", "setupType", "levelPrice", "levelType", "levelStrength",
            "entryRef", "invalidation", "target1", "target2",
            "finalScore", "absorptionScore", "liquidityScore", "marketContextScore",
            "mfeTicks", "maeTicks", "result", "secondsToResult"
        };
        foreach (var k in FeatureCols) header.Add("feat_" + k);
        sb.AppendLine(string.Join(",", header));

        foreach (var r in result.Signals)
        {
            var s = r.Signal;
            var presentKeys = new HashSet<FeatureKey>(s.Features.Keys);
            var cells = new List<string>
            {
                s.TimestampUtc.ToString("o", CultureInfo.InvariantCulture),
                s.Symbol,
                s.Direction.ToString(),
                s.SetupType.ToString(),
                Num(s.LevelPrice),
                s.LevelType,
                s.LevelStrength.ToString(CultureInfo.InvariantCulture),
                Num(s.EntryReference),
                Num(s.Invalidation),
                NumN(s.Target1),
                NumN(s.Target2),
                Num(s.FinalScore),
                Num(s.AbsorptionScore),
                Num(s.LiquidityScore),
                Num(s.MarketContextScore),
                r.Outcome.MfeTicks.ToString(CultureInfo.InvariantCulture),
                r.Outcome.MaeTicks.ToString(CultureInfo.InvariantCulture),
                r.Outcome.Result,
                r.Outcome.SecondsToResult?.ToString(CultureInfo.InvariantCulture) ?? ""
            };
            foreach (var k in FeatureCols)
                cells.Add(presentKeys.Contains(k) ? Num(s.Features.Get(k)) : "");
            sb.AppendLine(string.Join(",", cells));
        }
        File.WriteAllText(path, sb.ToString());
    }

    public static void WriteSummary(ReplayResult result, string path)
    {
        var byResult = result.Signals
            .GroupBy(r => r.Outcome.Result)
            .ToDictionary(g => g.Key, g => g.Count());
        int total = result.Signals.Count;
        int wins = (byResult.TryGetValue("TARGET1", out var t1) ? t1 : 0)
                 + (byResult.TryGetValue("TARGET2", out var t2) ? t2 : 0);

        var summary = new
        {
            totalSignals = total,
            winRate = total == 0 ? 0.0 : Math.Round((double)wins / total, 4),
            avgMfeTicks = total == 0 ? 0.0 : Math.Round(result.Signals.Average(r => r.Outcome.MfeTicks), 2),
            avgMaeTicks = total == 0 ? 0.0 : Math.Round(result.Signals.Average(r => r.Outcome.MaeTicks), 2),
            byResult,
            byLevel = result.Signals
                .GroupBy(r => r.Signal.LevelPrice)
                .ToDictionary(g => g.Key.ToString(CultureInfo.InvariantCulture), g => g.Count())
        };
        File.WriteAllText(path, JsonSerializer.Serialize(summary,
            new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Num(decimal d) => d.ToString(CultureInfo.InvariantCulture);
    private static string Num(double d) => d.ToString(CultureInfo.InvariantCulture);
    private static string NumN(decimal? d) => d?.ToString(CultureInfo.InvariantCulture) ?? "";
}
