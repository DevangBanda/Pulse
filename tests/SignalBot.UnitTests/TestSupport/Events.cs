using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using Xunit;
using System.Linq;

namespace SignalBot.UnitTests.TestSupport;

/// <summary>Test-only deterministic clock. Not used in production (lives under tests/).</summary>
public sealed class FixedClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc);
}

/// <summary>Terse, deterministic builders for market-data events used across 0.3 tests.</summary>
public static class Ev
{
    private static readonly DateTime Base = new(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc);

    public static DateTime T(double seconds) => Base.AddSeconds(seconds);

    public static Level2Event L2(DepthSide side, decimal price, int size, DepthAction action,
        double atSec = 0, long seq = 0, string sym = "ES")
        => new(sym, T(atSec), T(atSec), seq, side, price, size, action);

    public static TradeEvent Trade(decimal price, int size, AggressorSide aggr,
        double atSec = 0, long seq = 0, string sym = "ES", decimal bid = 0, decimal ask = 0)
        => new(sym, T(atSec), T(atSec), seq, price, size, aggr, bid, ask);

    public static SnapshotEvent Snap((decimal price, int size)[] bids, (decimal price, int size)[] asks,
        double atSec = 0, long seq = 0, string sym = "ES")
        => new(sym, T(atSec), T(atSec), seq,
            bids.Select(b => new DepthLevel(b.price, b.size)).ToList(),
            asks.Select(a => new DepthLevel(a.price, a.size)).ToList());
}

public sealed class EventBuildersSelfTest
{
    [Fact]
    public void T_offsets_from_base_in_seconds()
    {
        Ev.T(5).Should().Be(new DateTime(2026, 6, 28, 14, 30, 5, DateTimeKind.Utc));
    }

    [Fact]
    public void Builders_populate_core_fields()
    {
        Ev.L2(DepthSide.Bid, 6400.00m, 30, DepthAction.Add, atSec: 1, seq: 7).Size.Should().Be(30);
        Ev.Trade(6400.25m, 12, AggressorSide.Buy, atSec: 2, seq: 8).Aggressor.Should().Be(AggressorSide.Buy);
        Ev.Snap(new[] { (6400.00m, 10) }, new[] { (6400.25m, 11) }, atSec: 3).Asks[0].Size.Should().Be(11);
    }
}
