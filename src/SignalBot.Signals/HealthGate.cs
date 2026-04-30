using SignalBot.Core.Enums;

namespace SignalBot.Signals;

/// <summary>
/// Final emission gate: suppress signals when the feed is not healthy or the
/// spread is not sane (04 §1 HealthGate). A crossed/locked book (spread &lt; 1)
/// or an abnormally wide spread (&gt; maxSpreadTicks) means the book is unreliable,
/// so no signal is emitted.
/// </summary>
public sealed class HealthGate
{
    public bool CanEmit(FeedHealthState health, int spreadTicks, int maxSpreadTicks)
    {
        if (health != FeedHealthState.Connected)
            return false;
        if (spreadTicks < 1)
            return false; // crossed or locked book
        if (spreadTicks > maxSpreadTicks)
            return false; // abnormally wide
        return true;
    }
}
