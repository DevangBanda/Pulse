namespace SignalBot.Core.Config;

public sealed class ConfigValidationException(string message) : Exception(message);

public static class ConfigValidation
{
    private static readonly HashSet<string> AllowedSources =
        new(StringComparer.OrdinalIgnoreCase) { "fake", "dtc" };

    public static void Validate(AppConfig cfg)
    {
        if (!AllowedSources.Contains(cfg.MarketData.Source))
            Fail($"MarketData.Source '{cfg.MarketData.Source}' is not allowed. Valid values: fake, dtc.");

        if (cfg.Instruments.Count == 0)
            Fail("Instruments list must not be empty.");

        if (string.IsNullOrWhiteSpace(cfg.TimezoneId))
            Fail("TimezoneId must not be empty.");

        ValidateWeights(cfg.Engine.Thresholds.Weights);

        var score = cfg.Engine.Thresholds.MinFinalScore;
        if (score < 0.0 || score > 10.0)
            Fail($"MinFinalScore {score} is out of range [0, 10].");

        foreach (var inst in cfg.Instruments)
        {
            if (inst.TickSize <= 0m)
                Fail($"Instrument '{inst.Symbol}': TickSize must be positive.");

            if (cfg.MarketData.Source.Equals("dtc", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(inst.DtcHost))
                Fail($"Instrument '{inst.Symbol}': DtcHost must not be empty when Source is 'dtc'.");
        }
    }

    private static void ValidateWeights(ScoringWeights w)
    {
        var sum = w.Strength + w.Absorption + w.Liquidity + w.Context;
        if (Math.Abs(sum - 1.0) > 0.001)
            Fail($"Scoring weight components sum to {sum:F4} but must equal 1.0 (±0.001).");
    }

    private static void Fail(string message) => throw new ConfigValidationException(message);
}
