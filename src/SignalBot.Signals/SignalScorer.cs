using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;

namespace SignalBot.Signals;

/// <summary>
/// Pure scorer (no I/O, no clock). FinalScore is the weighted sum of:
///   LevelStrengthScore (= level.Strength, 1..10)
///   AbsorptionScore    = clamp(10 * reward_failure_ratio / target_ratio[symbol], 0, 10)
///   LiquidityScore     (composite from the absorption engine, 0..10)
///   MarketContextScore (V0: neutral 5.0)
/// Bands (interpretation only): &lt;5 ignore · 5–6.5 watch · 6.5–7.5 weak ·
/// 7.5–8.5 valid · 8.5–10 A+. The emit gate is thresholds.MinFinalScore.
/// </summary>
public sealed class SignalScorer
{
    public const double NeutralMarketContextScore = 5.0;

    public (double absorption, double liquidity, double context, double final) Score(
        IFeatureSet features, OptionsLevel level, double liquidityScore,
        SignalThresholds thresholds, string symbol)
    {
        double strengthScore = level.Strength;

        double targetRatio = thresholds.TargetRatio.TryGetValue(symbol, out var tr) && tr > 0
            ? tr
            : 1.0;
        double rewardFailureRatio = features.Get(FeatureKey.RewardFailureRatio);
        double absorption = Math.Clamp(10.0 * rewardFailureRatio / targetRatio, 0.0, 10.0);

        double liquidity = Math.Clamp(liquidityScore, 0.0, 10.0);
        double context = NeutralMarketContextScore;

        var w = thresholds.Weights;
        double final =
            w.Strength * strengthScore +
            w.Absorption * absorption +
            w.Liquidity * liquidity +
            w.Context * context;

        return (absorption, liquidity, context, final);
    }
}
