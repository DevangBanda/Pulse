using SignalBot.Core.Config;
using SignalBot.Core.Models;

namespace SignalBot.Signals;

/// <summary>
/// Pure predicate: is a level "active" for the current price and event time?
/// distance &lt;= max_distance_ticks[symbol] AND strength &gt;= min_level_strength
/// AND not expired (valid_from/valid_until and optional max_level_age_minutes).
/// Cheap early-out so events far from every level do no further work.
/// </summary>
public sealed class LevelProximityTrigger
{
    public bool IsActive(OptionsLevel lvl, Px price, DateTime now,
        LevelsFilterConfig f, InstrumentConfig inst)
    {
        if (lvl.Strength < f.MinLevelStrength)
            return false;

        if (now < lvl.ValidFromUtc)
            return false;

        if (lvl.ValidUntilUtc is { } until && now >= until)
            return false;

        if (f.MaxLevelAgeMinutes > 0 &&
            now - lvl.ValidFromUtc > TimeSpan.FromMinutes(f.MaxLevelAgeMinutes))
            return false;

        int maxDist = f.MaxDistanceTicks.TryGetValue(inst.Symbol, out var d)
            ? d
            : inst.MaxDistanceTicks;

        int levelTicks = Px.FromPrice(lvl.LevelPrice, inst.TickSize).Ticks;
        int distance = Math.Abs(price.Ticks - levelTicks);
        return distance <= maxDist;
    }
}
