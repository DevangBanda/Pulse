using System;
using System.Threading;
using System.Threading.Tasks;

namespace SignalBot.MarketData.Dtc;

/// <summary>
/// Injected delay abstraction so reconnect/backoff timing is testable and
/// deterministic. Logic depends on this, never on Task.Delay/Stopwatch
/// (banned in logic assemblies — see Global Constraints / ADR-0003).
/// </summary>
public interface IDelayScheduler
{
    Task Delay(TimeSpan delay, CancellationToken ct);
}
