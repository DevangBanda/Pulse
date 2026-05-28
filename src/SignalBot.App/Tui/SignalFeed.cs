using System;
using System.Collections.Generic;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.App.Tui;

/// <summary>One fired-signal row for the Signals panel.</summary>
public sealed record SignalRow(DateTime TimeUtc, string Symbol, SignalDirection Direction, string Text);

/// <summary>
/// Thread-safe fixed ring of recent signals. Written by the alert-dispatcher thread
/// (via TuiAlertSink), read by the render thread. Newest-last. A simple lock is ample —
/// signals are infrequent relative to market data.
/// </summary>
public sealed class SignalFeed
{
    private readonly int _capacity;
    private readonly LinkedList<SignalRow> _rows = new();
    private readonly object _gate = new();

    public SignalFeed(int capacity) => _capacity = capacity < 1 ? 1 : capacity;

    public void Add(TradingSignal signal, string text)
    {
        var row = new SignalRow(signal.TimestampUtc, signal.Symbol, signal.Direction, text);
        lock (_gate)
        {
            _rows.AddLast(row);
            while (_rows.Count > _capacity) _rows.RemoveFirst();
        }
    }

    public IReadOnlyList<SignalRow> Snapshot()
    {
        lock (_gate) return new List<SignalRow>(_rows);
    }
}
