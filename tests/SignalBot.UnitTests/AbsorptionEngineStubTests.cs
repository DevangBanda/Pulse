using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Levels;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests;

public class AbsorptionEngineStubTests
{
    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow { get; set; } = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
    }

    private static (AbsorptionEngineStub engine, FixedClock clock) Build(LevelBias bias, decimal levelPrice)
    {
        var clock = new FixedClock();
        var cache = new LevelCache(clock);
        cache.Replace(new List<OptionsLevel>
        {
            new()
            {
                Id = Guid.NewGuid(), Source = "manual", SourceSymbol = "SPX", TradeSymbol = "ES",
                LevelPrice = levelPrice, LevelType = "CALL_WALL", Bias = bias, Strength = 9, Notes = "",
                ValidFromUtc = new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), ValidUntilUtc = null,
            },
        });
        return (new AbsorptionEngineStub(cache, clock, tickSize: 0.25m, proximityTicks: 12, largeTradeSize: 400), clock);
    }

    [Fact]
    public void OnTrade_LargeBuyAtResistance_ReturnsBuyersNotRewardedShort()
    {
        var (engine, clock) = Build(LevelBias.Resistance, 6425.00m);
        var trade = new TradeEvent("ES", clock.UtcNow, clock.UtcNow, 5, 6425.00m, 500, AggressorSide.Buy, 6424.75m, 6425.00m);

        var abs = engine.OnTrade(trade);

        abs.Should().NotBeNull();
        abs!.SetupType.Should().Be(SetupType.BuyersNotRewarded);
        abs.Direction.Should().Be(SignalDirection.Short);
        abs.DistanceToLevelTicks.Should().Be(0);
        abs.AggBuyVolume5s.Should().Be(500);
        abs.FeedTimeUtc.Should().Be(clock.UtcNow);
    }

    [Fact]
    public void OnTrade_LargeSellAtSupport_ReturnsSellersNotRewardedLong()
    {
        var (engine, clock) = Build(LevelBias.Support, 6400.00m);
        var trade = new TradeEvent("ES", clock.UtcNow, clock.UtcNow, 6, 6400.00m, 450, AggressorSide.Sell, 6400.00m, 6400.25m);

        var abs = engine.OnTrade(trade);

        abs!.SetupType.Should().Be(SetupType.SellersNotRewarded);
        abs.Direction.Should().Be(SignalDirection.Long);
    }

    [Fact]
    public void OnTrade_SmallTrade_ReturnsNull()
    {
        var (engine, clock) = Build(LevelBias.Resistance, 6425.00m);
        var trade = new TradeEvent("ES", clock.UtcNow, clock.UtcNow, 7, 6425.00m, 100, AggressorSide.Buy, 6424.75m, 6425.00m);

        engine.OnTrade(trade).Should().BeNull();
    }

    [Fact]
    public void OnTrade_FarFromLevel_ReturnsNull()
    {
        var (engine, clock) = Build(LevelBias.Resistance, 6425.00m);
        // 6418.00 is 28 ticks away (> proximity 12)
        var trade = new TradeEvent("ES", clock.UtcNow, clock.UtcNow, 8, 6418.00m, 500, AggressorSide.Buy, 6417.75m, 6418.00m);

        engine.OnTrade(trade).Should().BeNull();
    }
}
