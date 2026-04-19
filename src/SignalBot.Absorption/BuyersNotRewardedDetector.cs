using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Absorption;

/// <summary>
/// Pre-measured detector inputs for one detection instant (03 §4). Distances and
/// moves are integer ticks; volumes are aggressive contract counts over the 5s
/// absorption window; LiquidityScore is the resting-side composite from
/// <see cref="LiquidityApproximator"/>.
/// </summary>
public readonly record struct DetectorInputs(
    string Symbol,
    int DistanceToLevelTicks,
    long AggBuyVolume5s,
    long AggSellVolume5s,
    int MaxFavorableMoveTicks,
    double LiquidityScore);

/// <summary>
/// Buyers-not-rewarded (short context, near RESISTANCE), 03 §4.1. Pure: no clock,
/// no I/O. Fires when, near a resistance level, aggressive buy volume is high but
/// price failed to move up (favorable ≤ MaxRewardTicks) while ask liquidity holds.
/// </summary>
public sealed class BuyersNotRewardedDetector
{
    private readonly AbsorptionConfig _absorption;
    private readonly LiquidityConfig _liquidity;

    public BuyersNotRewardedDetector(AbsorptionConfig absorption, LiquidityConfig liquidity)
    {
        _absorption = absorption;
        _liquidity = liquidity;
    }

    public bool Fires(OptionsLevel level, DetectorInputs inputs, int maxDistanceTicks)
    {
        if (level.Bias != LevelBias.Resistance) return false;
        if (inputs.DistanceToLevelTicks > maxDistanceTicks) return false;

        int minVol = _absorption.MinAggressiveVolume.TryGetValue(inputs.Symbol, out var v) ? v : int.MaxValue;
        if (inputs.AggBuyVolume5s < minVol) return false;

        if (inputs.MaxFavorableMoveTicks > _absorption.MaxRewardTicks) return false; // buyers WERE rewarded
        if (inputs.LiquidityScore < _liquidity.MinLiquidityScore) return false;

        return true;
    }
}
