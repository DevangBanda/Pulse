using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Replay;
using Xunit;

namespace SignalBot.UnitTests.Replay;

public class OutcomeEvaluatorTests
{
    private static TradingSignal ShortSignal() => new()
    {
        Id = Guid.NewGuid(), Symbol = "NQ", Direction = SignalDirection.Short,
        EntryReference = 21000.00m, Invalidation = 21002.00m,   // 8 ticks above
        Target1 = 20998.00m, Target2 = 20996.00m,               // 8 / 16 ticks below
        TimestampUtc = new DateTime(2026, 6, 22, 14, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void Short_HitsTarget1_BeforeInvalidation()
    {
        var trades = new List<(DateTime, decimal)>
        {
            (new DateTime(2026,6,22,14,0,1,DateTimeKind.Utc), 20999.00m), // 4 ticks MFE
            (new DateTime(2026,6,22,14,0,2,DateTimeKind.Utc), 20998.00m), // target1
        };
        var o = new OutcomeEvaluator().Evaluate(ShortSignal(), trades, 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("TARGET1");
        o.MfeTicks.Should().Be(8);   // (21000 - 20998)/0.25
        o.SecondsToResult.Should().Be(2);
    }

    [Fact]
    public void Short_HitsInvalidation_First()
    {
        var trades = new List<(DateTime, decimal)>
        {
            (new DateTime(2026,6,22,14,0,1,DateTimeKind.Utc), 21002.00m), // invalidation
            (new DateTime(2026,6,22,14,0,2,DateTimeKind.Utc), 20998.00m), // would be target, but later
        };
        var o = new OutcomeEvaluator().Evaluate(ShortSignal(), trades, 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("INVALIDATION");
        o.MaeTicks.Should().Be(8);   // (21002 - 21000)/0.25
        o.MfeTicks.Should().Be(0);
    }

    [Fact]
    public void Timeout_WhenNeitherHit()
    {
        var trades = new List<(DateTime, decimal)>
        {
            (new DateTime(2026,6,22,14,0,1,DateTimeKind.Utc), 20999.50m),
        };
        var o = new OutcomeEvaluator().Evaluate(ShortSignal(), trades, 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("TIMEOUT");
    }

    [Fact]
    public void Long_HitsTarget1_BeforeInvalidation()
    {
        var signal = new TradingSignal
        {
            Id = Guid.NewGuid(), Symbol = "NQ", Direction = SignalDirection.Long,
            EntryReference = 21000.00m, Invalidation = 20998.00m,   // 8 ticks below
            Target1 = 21002.00m, Target2 = 21004.00m,               // 8 / 16 ticks above
            TimestampUtc = new DateTime(2026, 6, 22, 14, 0, 0, DateTimeKind.Utc),
        };
        var trades = new List<(DateTime, decimal)>
        {
            (new DateTime(2026,6,22,14,0,1,DateTimeKind.Utc), 21001.00m), // 4 ticks MFE
            (new DateTime(2026,6,22,14,0,2,DateTimeKind.Utc), 21002.00m), // target1
        };
        var o = new OutcomeEvaluator().Evaluate(signal, trades, 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("TARGET1");
        o.MfeTicks.Should().Be(8);   // (21002 - 21000)/0.25
        o.SecondsToResult.Should().Be(2);
    }

    [Fact]
    public void Timeout_WhenNoTrades()
    {
        var o = new OutcomeEvaluator().Evaluate(ShortSignal(), new List<(DateTime, decimal)>(), 0.25m, TimeSpan.FromMinutes(5));
        o.Result.Should().Be("TIMEOUT");
        o.MfeTicks.Should().Be(0);
        o.MaeTicks.Should().Be(0);
        o.SecondsToResult.Should().BeNull();
    }
}
