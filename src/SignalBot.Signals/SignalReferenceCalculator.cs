using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Signals;

/// <summary>
/// Computes EntryReference / Invalidation / Target prices for DISPLAY only
/// (ADR-0006). These are NOT orders — no side, size, account, or routing.
/// invalidation = "acceptance beyond the level by N ticks": above the level for
/// a Short, below for a Long. Targets run toward the signal direction; a ticks
/// value of 0 means "no target" → null.
/// </summary>
public sealed class SignalReferenceCalculator
{
    public (decimal entryReference, decimal invalidation, decimal? target1, decimal? target2) Compute(
        SignalDirection dir, decimal levelPrice, Px referencePrice, InstrumentConfig inst,
        int invalidationTicks, int target1Ticks, int target2Ticks)
    {
        decimal entry = referencePrice.ToPrice(inst.TickSize);
        decimal invalidOffset = invalidationTicks * inst.TickSize;

        decimal invalidation = dir == SignalDirection.Short
            ? levelPrice + invalidOffset   // acceptance above resistance
            : levelPrice - invalidOffset;  // acceptance below support

        decimal? target1 = TargetOrNull(dir, entry, target1Ticks, inst.TickSize);
        decimal? target2 = TargetOrNull(dir, entry, target2Ticks, inst.TickSize);

        return (entry, invalidation, target1, target2);
    }

    private static decimal? TargetOrNull(SignalDirection dir, decimal entry, int ticks, decimal tickSize)
    {
        if (ticks <= 0)
            return null;
        decimal offset = ticks * tickSize;
        return dir == SignalDirection.Short ? entry - offset : entry + offset;
    }
}
