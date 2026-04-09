using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using Xunit;

namespace SignalBot.UnitTests;

public class FakeMarketDataAdapterTests
{
    [Fact]
    public async Task FromEvents_EmitsAllInOrder_ThenCompletes()
    {
        var t0 = new System.DateTime(2026, 6, 28, 15, 0, 0, System.DateTimeKind.Utc);
        var events = new List<MarketDataEvent>
        {
            new QuoteEvent("ES", t0, t0, 1, 6424.75m, 10, 6425.00m, 20),
            new TradeEvent("ES", t0.AddSeconds(1), t0.AddSeconds(1), 2, 6425.00m, 400, AggressorSide.Buy, 6424.75m, 6425.00m),
        };
        await using var adapter = FakeMarketDataAdapter.FromEvents(events);

        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);

        var read = new List<MarketDataEvent>();
        await foreach (var ev in adapter.Events.ReadAllAsync())
            read.Add(ev);

        read.Should().HaveCount(2);
        read[0].Sequence.Should().Be(1);
        read[1].Sequence.Should().Be(2);
        adapter.Health.Should().Be(FeedHealthState.Connected);
    }

    [Fact]
    public async Task ScriptedBuyersNotRewarded_ContainsLargeBuyAtLevel()
    {
        await using var adapter = FakeMarketDataAdapter.ScriptedBuyersNotRewarded("ES", 6425.00m);
        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);

        var read = new List<MarketDataEvent>();
        await foreach (var ev in adapter.Events.ReadAllAsync())
            read.Add(ev);

        read.OfType<TradeEvent>().Should().Contain(t =>
            t.Aggressor == AggressorSide.Buy && t.Price == 6425.00m && t.Size >= 400);
    }
}
