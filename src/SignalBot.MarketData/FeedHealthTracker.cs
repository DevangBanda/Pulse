using System;
using SignalBot.Core.Enums;

namespace SignalBot.MarketData;

/// <summary>Health thresholds (from appsettings; see Foundation §Config).</summary>
public readonly record struct HealthThresholds(int StalenessMs, int MaxSpreadTicks, decimal TickSize);

/// <summary>
/// Tracks FeedHealthState transitions (01 §7 + 06 suppression matrix). Owned by
/// the adapter thread. The ONLY real wall-clock read in the system is
/// CheckStaleness via the injected TimeProvider (ADR-0003 Live-mode exception).
/// Returns the new state when it changes, else null, so the adapter can emit a
/// FeedStatusEvent only on transitions.
/// </summary>
public sealed class FeedHealthTracker
{
    private readonly HealthThresholds _t;
    private readonly TimeProvider _time;
    private FeedHealthState _state = FeedHealthState.Disconnected;
    private DateTimeOffset _lastDataUtc;
    private bool _connected;

    public FeedHealthTracker(HealthThresholds thresholds, TimeProvider timeProvider)
    {
        _t = thresholds;
        _time = timeProvider;
        _lastDataUtc = timeProvider.GetUtcNow();
    }

    public FeedHealthState State => _state;

    public FeedHealthState? OnConnected()
    {
        _connected = true;
        _lastDataUtc = _time.GetUtcNow();
        return Transition(FeedHealthState.Connected);
    }

    public FeedHealthState? OnDisconnected()
    {
        _connected = false;
        return Transition(FeedHealthState.Disconnected);
    }

    public FeedHealthState? OnSequenceGap(string symbol) => Transition(FeedHealthState.Degraded);

    public FeedHealthState? OnData(string symbol, in Bbo bbo)
    {
        _lastDataUtc = _time.GetUtcNow();
        if (!_connected) return null;

        if (IsBookUnhealthy(bbo))
            return Transition(FeedHealthState.Degraded);

        // Good data while connected clears Degraded/Stale back to Connected.
        return Transition(FeedHealthState.Connected);
    }

    public FeedHealthState? CheckStaleness()
    {
        if (!_connected) return null;
        var idleMs = (_time.GetUtcNow() - _lastDataUtc).TotalMilliseconds;
        return idleMs >= _t.StalenessMs ? Transition(FeedHealthState.Stale) : null;
    }

    private bool IsBookUnhealthy(in Bbo bbo)
    {
        if (!bbo.HasBoth) return false;                 // no opinion until both sides known
        if (bbo.BestAsk <= bbo.BestBid) return true;    // crossed or zero spread
        var spreadTicks = (int)Math.Round((bbo.BestAsk - bbo.BestBid) / _t.TickSize);
        return spreadTicks > _t.MaxSpreadTicks;
    }

    private FeedHealthState? Transition(FeedHealthState next)
    {
        if (next == _state) return null;
        _state = next;
        return next;
    }
}
