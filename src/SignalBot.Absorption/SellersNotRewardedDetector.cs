using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Absorption;

/// <summary>
/// Sellers-not-rewarded (long context, near SUPPORT), 03 §4.2. Pure: no clock,
/// no I/O. Fires when, near a support level, aggressive sell volume is high but
/// price failed to move down (favorable ≤ MaxRewardTicks) while bid liquidity holds.
/// </summary>
public sealed class SellersNotRewardedDetector
{
    private readonly AbsorptionConfig _absorption;
    private readonly LiquidityConfig _liquidity;

    public SellersNotRewardedDetector(AbsorptionConfig absorption, LiquidityConfig liquidity)
    {
        _absorption = absorption;
        _liquidity = liquidity;
    }

    public bool Fires(OptionsLevel level, DetectorInputs inputs, int maxDistanceTicks)
    {
        if (level.Bias != LevelBias.Support) return false;
        if (inputs.DistanceToLevelTicks > maxDistanceTicks) return false;

        int minVol = _absorption.MinAggressiveVolume.TryGetValue(inputs.Symbol, out var v) ? v : int.MaxValue;
        if (inputs.AggSellVolume5s < minVol) return false;

        if (inputs.MaxFavorableMoveTicks > _absorption.MaxRewardTicks) return false;   // sellers WERE rewarded
        if (inputs.LiquidityScore < _liquidity.MinLiquidityScore) return false;

        return true;
    }
}
