#pragma warning disable RS0030 // Task.Delay is sanctioned in BackoffDelayScheduler — it is the sole I/O seam for reconnect delays (never used in unit tests).
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SignalBot.MarketData.Dtc;

/// <summary>
/// Production IDelayScheduler. This is the ONE sanctioned home for Task.Delay in
/// the adapter: it is injected at the App composition root and is never the
/// subject of a logic unit test (tests use a fake IDelayScheduler instead).
/// </summary>
public sealed class BackoffDelayScheduler : IDelayScheduler
{
    public Task Delay(TimeSpan delay, CancellationToken ct) => Task.Delay(delay, ct);
}
#pragma warning restore RS0030
