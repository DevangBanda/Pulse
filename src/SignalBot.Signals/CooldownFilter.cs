using SignalBot.Core.Enums;

namespace SignalBot.Signals;

/// <summary>
/// Per (symbol, level, direction) cooldown using EVENT time (the `now` passed in,
/// = clock.UtcNow) so replay matches live (04 §5). Single-threaded — owned by the
/// processing thread. Allow() records the time of an allowed signal; a subsequent
/// call within cooldownSeconds is blocked.
/// </summary>
public sealed class CooldownFilter
{
    private readonly Dictionary<(string Symbol, Guid LevelId, SignalDirection Dir), DateTime> _last = new();

    public bool Allow(string symbol, Guid levelId, SignalDirection dir, DateTime now, int cooldownSeconds)
    {
        var key = (symbol, levelId, dir);
        if (_last.TryGetValue(key, out var last) &&
            now - last < TimeSpan.FromSeconds(cooldownSeconds))
        {
            return false;
        }

        _last[key] = now;
        return true;
    }
}
