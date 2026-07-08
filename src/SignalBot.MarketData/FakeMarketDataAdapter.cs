using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.MarketData;

/// <summary>
/// Deterministic IMarketDataAdapter for dev + tests (01 §8). Supports BOTH a
/// programmatic scripted scenario (FromEvents / ScriptedBuyersNotRewarded) and
/// replay from a JSONL fixture (FromFixture). It emits the exact same
/// MarketDataEvent stream shape as the live adapter, so the engine cannot tell it
/// apart. Replay is finite: after the last event the channel is completed.
/// No wall-clock, no Random — every timestamp comes from the supplied events.
/// </summary>
public sealed class FakeMarketDataAdapter : IMarketDataAdapter
{
    private readonly IReadOnlyList<MarketDataEvent> _events;
    private readonly Channel<MarketDataEvent> _channel =
        Channel.CreateUnbounded<MarketDataEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });

    private FakeMarketDataAdapter(IReadOnlyList<MarketDataEvent> events) => _events = events;

    public static FakeMarketDataAdapter FromEvents(IReadOnlyList<MarketDataEvent> events)
        => new(events);

    public static FakeMarketDataAdapter FromFixture(string path)
        => new(SessionFixtureReader.ReadFile(path));

    public static FakeMarketDataAdapter ScriptedBuyersNotRewarded(string symbol, decimal levelPrice,
        DateTime? baseTimeUtc = null)
    {
        // Default: hardcoded date used by the regression test (ScriptedScenarioFiresTests).
        // Pass baseTimeUtc: DateTime.UtcNow when running live so the EventDrivenClock
        // (already advanced to wall-clock time in Program.cs) can advance forward and
        // the absorption engine's 5-second window sees the trades as "now".
        var t0 = baseTimeUtc ?? new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
        var bid = levelPrice - 0.25m;

        // The real SignalEngine only populates its OrderBook from Snapshot/Level2
        // events (Quote/Trade do not touch the book). The AbsorptionEngine needs a
        // populated book to establish its window-start reference and to measure the
        // resting ask size that gets absorbed. So the scenario MUST open with a depth
        // snapshot: bid below the level, a large resting ask wall AT the resistance.
        var events = new List<MarketDataEvent>
        {
            new FeedStatusEvent(symbol, t0, t0, 0, FeedHealthState.Connected, ""),
            new SnapshotEvent(symbol, t0, t0, 1,
                new[] { new DepthLevel(bid, 120) },
                new[] { new DepthLevel(levelPrice, 800) }),
            new QuoteEvent(symbol, t0, t0, 2, bid, 120, levelPrice, 800),
            // Aggressive buyers hit the resistance ask but price never advances and the
            // wall holds → buyers-not-rewarded. Cumulative 5s buy volume 1150 ≥ ES gate (500).
            new TradeEvent(symbol, t0.AddMilliseconds(500), t0.AddMilliseconds(500), 3, levelPrice, 300, AggressorSide.Buy, bid, levelPrice),
            new TradeEvent(symbol, t0.AddMilliseconds(1000), t0.AddMilliseconds(1000), 4, levelPrice, 350, AggressorSide.Buy, bid, levelPrice),
            new TradeEvent(symbol, t0.AddMilliseconds(1500), t0.AddMilliseconds(1500), 5, levelPrice, 500, AggressorSide.Buy, bid, levelPrice),
        };
        return new FakeMarketDataAdapter(events);
    }

    public ChannelReader<MarketDataEvent> Events => _channel.Reader;

    public FeedHealthState Health { get; private set; } = FeedHealthState.Disconnected;

    public Task StartAsync(IReadOnlyList<string> symbols, CancellationToken ct)
    {
        Health = FeedHealthState.Connected;
        foreach (var ev in _events)
        {
            ct.ThrowIfCancellationRequested();
            // Unbounded + single writer: TryWrite always succeeds here.
            _channel.Writer.TryWrite(ev);
        }
        _channel.Writer.Complete();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct)
    {
        Health = FeedHealthState.Disconnected;
        _channel.Writer.TryComplete();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}
