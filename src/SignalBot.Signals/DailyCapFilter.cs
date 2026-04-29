namespace SignalBot.Signals;

/// <summary>
/// Per-symbol hard cap on signals per EXCHANGE-SESSION day. The "day" is the
/// calendar date of the event time converted to the configured timezone
/// (default America/New_York), derived from event time — never wall clock
/// (04 §5). Single-threaded (processing thread).
/// </summary>
public sealed class DailyCapFilter
{
    private readonly Dictionary<(string Symbol, DateOnly SessionDay), int> _counts = new();

    public bool Allow(string symbol, DateTime now, int maxPerDay, string timezoneId)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(timezoneId);
        // `now` is event time in UTC (clock.UtcNow is DateTimeKind.Utc).
        var utc = DateTime.SpecifyKind(now, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        var sessionDay = DateOnly.FromDateTime(local);

        var key = (symbol, sessionDay);
        int current = _counts.TryGetValue(key, out var c) ? c : 0;
        if (current >= maxPerDay)
            return false;

        _counts[key] = current + 1;
        return true;
    }
}
