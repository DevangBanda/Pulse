namespace SignalBot.Core.Time;

/// <summary>
/// Monotonic clock driven by event FeedTimeUtc. Clamps non-decreasing — an earlier
/// feed timestamp is ignored. Reads are thread-safe via Interlocked (02 §3).
/// </summary>
public sealed class EventDrivenClock : IClock
{
    private long _ticks; // 0 == DateTime.MinValue

    public DateTime UtcNow => new(System.Threading.Interlocked.Read(ref _ticks), DateTimeKind.Utc);

    public void Advance(DateTime feedTimeUtc)
    {
        var incoming = feedTimeUtc.Ticks;
        long current = System.Threading.Interlocked.Read(ref _ticks);
        while (incoming > current)
        {
            long prior = System.Threading.Interlocked.CompareExchange(ref _ticks, incoming, current);
            if (prior == current) break;
            current = prior;
        }
    }
}
