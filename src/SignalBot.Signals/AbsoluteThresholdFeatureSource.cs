using SignalBot.Core.Enums;
using SignalBot.Core.Features;

namespace SignalBot.Signals;

/// <summary>
/// V0 feature source: copies the AbsorptionEvent's raw measurements into an
/// immutable, DECISION-ONLY feature set. Adds reward_failure_ratio (a V1 feature
/// computable now). It NEVER emits outcome labels (MFE/MAE/realized R/
/// time-to-target) — those are produced later by the outcome tracker and live in
/// signal_outcomes (04 §3). The FeatureKey enum deliberately contains no outcome
/// members, so this is enforced by construction.
/// </summary>
public sealed class AbsoluteThresholdFeatureSource : IFeatureSource
{
    public IFeatureSet Build(AbsorptionContext ctx)
    {
        var a = ctx.Absorption;

        // Tested aggressors' volume for the setup: buyers faded at resistance vs
        // sellers faded at support. reward_failure = aggVol / max(1, favorableMove).
        long testedAggVol = a.SetupType == SetupType.BuyersNotRewarded
            ? a.AggBuyVolume5s
            : a.AggSellVolume5s;
        double rewardFailureRatio = testedAggVol / (double)Math.Max(1, a.MaxFavorableMoveTicks);

        var values = new Dictionary<FeatureKey, double>
        {
            [FeatureKey.DistanceToLevelTicks] = a.DistanceToLevelTicks,
            [FeatureKey.LevelStrength] = ctx.Level.Strength,
            [FeatureKey.AggBuyVolume5s] = a.AggBuyVolume5s,
            [FeatureKey.AggSellVolume5s] = a.AggSellVolume5s,
            [FeatureKey.AggBuyVolume30s] = a.AggBuyVolume30s,
            [FeatureKey.AggSellVolume30s] = a.AggSellVolume30s,
            [FeatureKey.LargeBuyCount] = a.LargeBuyCount,
            [FeatureKey.LargeSellCount] = a.LargeSellCount,
            [FeatureKey.MaxFavorableMoveTicks] = a.MaxFavorableMoveTicks,
            [FeatureKey.MaxAdverseMoveTicks] = a.MaxAdverseMoveTicks,
            [FeatureKey.BidDepthNear] = a.BidDepthNear,
            [FeatureKey.AskDepthNear] = a.AskDepthNear,
            [FeatureKey.BookImbalance] = (double)a.BookImbalance,
            [FeatureKey.ReloadApproximation] = a.ReloadApproximationScore,
            [FeatureKey.PullApproximation] = a.PullApproximationScore,
            [FeatureKey.DepthPersistence] = a.DepthPersistenceScore,
            [FeatureKey.RewardFailureRatio] = rewardFailureRatio
        };

        return new ImmutableFeatureSet(values);
    }
}
