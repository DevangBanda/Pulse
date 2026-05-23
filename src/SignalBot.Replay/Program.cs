// SignalBot.Replay — research-only CLI entry point.
// Execution is disabled. No orders are placed or routed.
using System.Globalization;
using SignalBot.Replay;

string? Get(string name)
{
    for (int i = 0; i < args.Length - 1; i++)
        if (args[i] == name) return args[i + 1];
    return null;
}

string fixture  = Get("--fixture") ?? throw new ArgumentException("--fixture required");
string levels   = Get("--levels")  ?? throw new ArgumentException("--levels required");
string symbol   = Get("--symbol")  ?? "NQ";
decimal tick    = decimal.Parse(Get("--tick") ?? "0.25", CultureInfo.InvariantCulture);
int maxDist     = int.Parse(Get("--max-distance-ticks") ?? "20", CultureInfo.InvariantCulture);
int horizonMin  = int.Parse(Get("--horizon-min") ?? "5", CultureInfo.InvariantCulture);
string outDir   = Get("--out") ?? "reports";

Directory.CreateDirectory(outDir);
string stem = Path.GetFileNameWithoutExtension(fixture);

var result = new ReplayRunner().Run(fixture, levels, symbol, tick, maxDist, TimeSpan.FromMinutes(horizonMin));

string csv = Path.Combine(outDir, stem + ".signals.csv");
string sum = Path.Combine(outDir, stem + ".summary.json");
ReportWriter.WriteCsv(result, csv);
ReportWriter.WriteSummary(result, sum);

Console.WriteLine($"Signals: {result.Signals.Count}");
Console.WriteLine($"CSV:     {csv}");
Console.WriteLine($"Summary: {sum}");
return 0;
