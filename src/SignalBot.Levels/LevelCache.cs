using System;
using System.Collections.Generic;
using System.Linq;
using SignalBot.Core.Models;
using SignalBot.Core.Time;

namespace SignalBot.Levels;

/// <summary>
/// In-memory store of active manual levels. The whole set is swapped atomically
/// on reload (Foundation: "atomic swap on reload"); readers always see a
/// consistent snapshot. Expiry is evaluated against event time (clock.UtcNow),
/// never wall-clock, so replay matches live (02 §3,§4).
/// </summary>
public sealed class LevelCache
{
    private readonly IClock _clock;
    private volatile IReadOnlyList<OptionsLevel> _levels = Array.Empty<OptionsLevel>();

    public LevelCache(IClock clock) => _clock = clock;

    public void Replace(IReadOnlyList<OptionsLevel> levels) => _levels = levels;

    public IReadOnlyList<OptionsLevel> All => _levels;

    public IReadOnlyList<OptionsLevel> ActiveLevels(string tradeSymbol)
    {
        var now = _clock.UtcNow;
        return _levels
            .Where(l => l.TradeSymbol == tradeSymbol
                        && l.ValidFromUtc <= now
                        && (l.ValidUntilUtc is null || l.ValidUntilUtc.Value > now))
            .ToList();
    }
}
