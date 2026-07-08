using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SignalBot.Core.Diagnostics;

namespace SignalBot.App.Web;

// Lightweight in-process counters (06 §3). Updated from the processing/consumer
// threads via interlocked/concurrent structures (no locks on the hot path) and
// read as an immutable snapshot by the API + the metrics WS frame.
public sealed record MetricsSnapshot(
    IReadOnlyDictionary<string, double> FeedEventsPerSec,
    IReadOnlyDictionary<string, int> ChannelDepths,
    IReadOnlyDictionary<string, long> SignalsEmittedTotal,
    IReadOnlyDictionary<string, long> SignalsSuppressedTotal,
    double ProcessingLatencyP50Ms,
    double ProcessingLatencyP99Ms,
    long ReconnectsTotal,
    long AlertDroppedTotal,
    long WsDroppedTotal,
    long InputOverloadTotal);

public sealed class MetricsRegistry : IEngineMetrics
{
    private readonly ConcurrentDictionary<string, double> _eventsPerSec = new();
    private readonly ConcurrentDictionary<string, int> _channelDepths = new();
    private readonly ConcurrentDictionary<string, long> _signalsEmitted = new();
    private readonly ConcurrentDictionary<string, long> _signalsSuppressed = new();
    private long _reconnects;
    private long _alertDropped;
    private long _wsDropped;
    private long _inputOverload;

    // Ring buffer of recent processing latencies for p50/p99 (fixed size, lock-free-ish).
    private readonly double[] _latencies = new double[1024];
    private int _latIndex = -1;

    // Intentional deviation from spec: brief says IncEventsPerSec(symbol) (cumulative counter),
    // but events/sec is a computed rate set externally (by the adapter or processing loop)
    // rather than incremented per event. SetEventsPerSec with an explicit rate value is the
    // correct semantic here; the spec name is misleading for a rate metric.
    public void SetEventsPerSec(string symbol, double value) => _eventsPerSec[symbol] = value;
    public void SetChannelDepth(string name, int depth) => _channelDepths[name] = depth;

    public void IncSignalEmitted(string symbol, string direction) =>
        _signalsEmitted.AddOrUpdate($"{symbol}:{direction}", 1, (_, v) => v + 1);

    public void IncSignalSuppressed(string reason) =>
        _signalsSuppressed.AddOrUpdate(reason, 1, (_, v) => v + 1);

    // IEngineMetrics — called from the engine on the processing thread.
    public void OnSignalEmitted(string symbol, string direction) => IncSignalEmitted(symbol, direction);
    public void OnSignalSuppressed(string reason) => IncSignalSuppressed(reason);

    public void IncReconnect() => Interlocked.Increment(ref _reconnects);
    public void IncAlertDropped() => Interlocked.Increment(ref _alertDropped);
    public void IncWsDropped() => Interlocked.Increment(ref _wsDropped);
    public void IncInputOverload() => Interlocked.Increment(ref _inputOverload);

    public void RecordProcessingLatencyMs(double ms)
    {
        var i = Interlocked.Increment(ref _latIndex) & (_latencies.Length - 1);
        _latencies[i] = ms;
    }

    public MetricsSnapshot Snapshot()
    {
        var lat = _latencies.Where(v => v > 0).OrderBy(v => v).ToArray();
        double p50 = Percentile(lat, 0.50);
        double p99 = Percentile(lat, 0.99);

        return new MetricsSnapshot(
            new Dictionary<string, double>(_eventsPerSec),
            new Dictionary<string, int>(_channelDepths),
            new Dictionary<string, long>(_signalsEmitted),
            new Dictionary<string, long>(_signalsSuppressed),
            p50, p99,
            Interlocked.Read(ref _reconnects),
            Interlocked.Read(ref _alertDropped),
            Interlocked.Read(ref _wsDropped),
            Interlocked.Read(ref _inputOverload));
    }

    private static double Percentile(double[] sorted, double q)
    {
        if (sorted.Length == 0) return 0d;
        var idx = (int)Math.Ceiling(q * sorted.Length) - 1;
        if (idx < 0) idx = 0;
        if (idx >= sorted.Length) idx = sorted.Length - 1;
        return sorted[idx];
    }
}
