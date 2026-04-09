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

    public static FakeMarketDataAdapter ScriptedBuyersNotRewarded(string symbol, decimal levelPrice)
    {
        var t0 = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
        var bid = levelPrice - 0.25m;
        var events = new List<MarketDataEvent>
        {
            new QuoteEvent(symbol, t0, t0, 1, bid, 120, levelPrice, 800),
            new TradeEvent(symbol, t0.AddMilliseconds(500), t0.AddMilliseconds(500), 2, levelPrice, 300, AggressorSide.Buy, bid, levelPrice),
            new TradeEvent(symbol, t0.AddMilliseconds(1000), t0.AddMilliseconds(1000), 3, levelPrice, 350, AggressorSide.Buy, bid, levelPrice),
            new TradeEvent(symbol, t0.AddMilliseconds(1500), t0.AddMilliseconds(1500), 4, levelPrice, 500, AggressorSide.Buy, bid, levelPrice),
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
