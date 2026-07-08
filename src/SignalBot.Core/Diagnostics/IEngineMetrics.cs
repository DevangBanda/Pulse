namespace SignalBot.Core.Diagnostics;

/// <summary>
/// Hot-path diagnostics sink for the signal engine (06 §3). The engine reports
/// emitted signals and per-reason suppressions through this interface so the App's
/// MetricsRegistry can surface them on /metrics without the Signals project taking
/// a dependency on the web layer. Defaults to a no-op (<see cref="NullEngineMetrics"/>)
/// so unit/golden tests construct the engine with no extra wiring.
/// Implementations must be non-blocking and thread-safe.
/// </summary>
public interface IEngineMetrics
{
    /// <summary>One signal passed every gate and was emitted.</summary>
    void OnSignalEmitted(string symbol, string direction);

    /// <summary>One absorption was suppressed; <paramref name="reason"/> is a stable label.</summary>
    void OnSignalSuppressed(string reason);
}

/// <summary>No-op sink used when no metrics registry is wired (tests, replay harness).</summary>
public sealed class NullEngineMetrics : IEngineMetrics
{
    public static readonly NullEngineMetrics Instance = new();
    private NullEngineMetrics() { }
    public void OnSignalEmitted(string symbol, string direction) { }
    public void OnSignalSuppressed(string reason) { }
}
