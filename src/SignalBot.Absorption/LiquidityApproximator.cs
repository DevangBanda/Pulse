using SignalBot.Core.Config;

namespace SignalBot.Absorption;

/// <summary>
/// Pre-measured aggregates (from OrderBook + windows) for one detection instant,
/// for the RESTING side near the level (asks for short/resistance, bids for
/// long/support). All sizes are aggregated contract counts; imbalance favors the
/// resting side when positive.
/// </summary>
public readonly record struct LiquidityInputs(
    int baselineRestingSize,
    int currentRestingSize,
    long aggressiveVolumeIntoSide,
    long refilledSize,
    long removedSize,
    decimal favoringImbalance);

/// <summary>Sub-scores + composite, each in [0,10] (03 §5–6).</summary>
public readonly record struct LiquidityScores(double Reload, double Pull, double DepthPersistence, double Composite);

/// <summary>
/// Liquidity behavior approximations without MBO (03 §5–6). Pure and deterministic.
/// These are APPROXIMATIONS, not true order-level signals — documented as such so
/// research conclusions are not over-trusted (03 §5).
/// </summary>
public sealed class LiquidityApproximator
{
    private readonly LiquidityConfig _cfg;

    public LiquidityApproximator(LiquidityConfig cfg) => _cfg = cfg;

    public LiquidityScores Compute(LiquidityInputs i)
    {
        // Depth persistence: current/baseline resting size, 1.0 == held, >1 grew. Scale to [0,10].
        double persistRatio = i.baselineRestingSize <= 0
            ? (i.currentRestingSize > 0 ? 1.0 : 0.0)
            : (double)i.currentRestingSize / i.baselineRestingSize;
        double depthPersistence = Clamp10(persistRatio >= 1.0 ? 10.0 : persistRatio * 10.0);

        // Reload: fraction of aggressive volume that was refilled (counterparty refilling = absorption).
        double reload = i.aggressiveVolumeIntoSide <= 0
            ? 0.0
            : Clamp10((double)i.refilledSize / i.aggressiveVolumeIntoSide * 10.0);

        // Pull: size that disappeared WITHOUT matching trade volume to explain it (caution flag).
        long unexplained = i.removedSize - i.aggressiveVolumeIntoSide;
        double pull = (i.baselineRestingSize <= 0 || unexplained <= 0)
            ? 0.0
            : Clamp10((double)unexplained / i.baselineRestingSize * 10.0);

        // Composite (03 §6): weighted persistence + reload + imbalance-favoring-resting, minus pull penalty.
        double imbScore = Clamp10(((double)i.favoringImbalance + 1.0) / 2.0 * 10.0); // map [-1,1] -> [0,10]
        double raw =
            _cfg.DepthPersistenceWeight * depthPersistence +
            _cfg.ReloadWeight * reload +
            _cfg.ImbalanceWeight * imbScore -
            _cfg.PullPenaltyWeight * pull;
        double composite = Clamp10(raw);

        return new LiquidityScores(reload, pull, depthPersistence, composite);
    }

    private static double Clamp10(double v) => v < 0.0 ? 0.0 : (v > 10.0 ? 10.0 : v);
}
