using System;
using SignalBot.Core.Features;
using SignalBot.Core.Models;

namespace SignalBot.Signals;

/// <summary>
/// STUB — replaced in milestone 0.5.
/// Returns deterministic component scores and a final score guaranteed to be at
/// or above the emit gate, so the 0.2 end-to-end pipeline produces a signal. The
/// (absorption, liquidity, context, final) tuple shape matches the real
/// SignalScorer (04 §4); only the math is placeholder. Pure: no I/O, no clock.
/// </summary>
public sealed class SignalScorerStub
{
    public (double absorption, double liquidity, double context, double final) Score(
        IFeatureSet features, OptionsLevel level, double minFinalScore)
    {
        const double absorption = 8.0; // STUB fixed
        const double liquidity = 5.0;  // STUB neutral
        const double context = 5.0;    // V0 neutral market context (04 §4)
        // STUB: deterministic, never below the gate.
        var final = Math.Max(minFinalScore, 8.2);
        return (absorption, liquidity, context, final);
    }
}
