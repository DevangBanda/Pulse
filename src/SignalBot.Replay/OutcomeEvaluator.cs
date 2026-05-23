using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Replay;

public sealed record ReplayOutcome(int MfeTicks, int MaeTicks, string Result, double? SecondsToResult);

/// <summary>
/// Grades a signal from the post-signal trade path: max favorable/adverse excursion
/// in ticks, and which of Target1/Target2/Invalidation is reached first (else TIMEOUT).
/// Favorable = price moving in the signal's direction (down for Short, up for Long).
/// </summary>
public sealed class OutcomeEvaluator
{
    public ReplayOutcome Evaluate(
        TradingSignal s, IReadOnlyList<(DateTime time, decimal price)> tradesAfter,
        decimal tickSize, TimeSpan horizon)
    {
        bool isShort = s.Direction == SignalDirection.Short;
        decimal entry = s.EntryReference;
        DateTime deadline = s.TimestampUtc + horizon;

        int mfe = 0, mae = 0;
        string result = "TIMEOUT";
        double? secs = null;

        foreach (var (time, price) in tradesAfter)
        {
            if (time > deadline) break;

            decimal favorable = isShort ? entry - price : price - entry;
            decimal adverse   = isShort ? price - entry : entry - price;
            int favTicks = Math.Max(0, (int)(favorable / tickSize));
            int advTicks = Math.Max(0, (int)(adverse / tickSize));
            if (favTicks > mfe) mfe = favTicks;
            if (advTicks > mae) mae = advTicks;

            bool invalidated = isShort ? price >= s.Invalidation : price <= s.Invalidation;
            bool hitT1 = s.Target1 is { } t1 && (isShort ? price <= t1 : price >= t1);
            bool hitT2 = s.Target2 is { } t2 && (isShort ? price <= t2 : price >= t2);

            if (hitT2) { result = "TARGET2"; secs = (time - s.TimestampUtc).TotalSeconds; break; }
            if (hitT1) { result = "TARGET1"; secs = (time - s.TimestampUtc).TotalSeconds; break; }
            if (invalidated) { result = "INVALIDATION"; secs = (time - s.TimestampUtc).TotalSeconds; break; }
        }

        return new ReplayOutcome(mfe, mae, result, secs);
    }
}
