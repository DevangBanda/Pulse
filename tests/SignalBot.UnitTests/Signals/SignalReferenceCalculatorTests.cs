using FluentAssertions;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class SignalReferenceCalculatorTests
{
    private const decimal Tick = 0.25m;
    private static InstrumentConfig Inst() => new()
    {
        Symbol = "ES", TickSize = Tick, MaxDistanceTicks = 12, TargetRatio = 50.0
    };

    [Fact]
    public void Short_invalidation_is_above_level_by_n_ticks()
    {
        var sut = new SignalReferenceCalculator();
        var refPx = Px.FromPrice(6000.50m, Tick);
        var (entry, invalidation, t1, t2) = sut.Compute(
            SignalDirection.Short, levelPrice: 6000.00m, referencePrice: refPx, inst: Inst(),
            invalidationTicks: 10, target1Ticks: 8, target2Ticks: 16);

        entry.Should().Be(6000.50m);
        // acceptance ABOVE the level by 10 ticks = 6000.00 + 2.50
        invalidation.Should().Be(6002.50m);
        // targets DOWN from entry (short profits as price falls)
        t1.Should().Be(6000.50m - 2.00m); // 8 ticks
        t2.Should().Be(6000.50m - 4.00m); // 16 ticks
    }

    [Fact]
    public void Long_invalidation_is_below_level_by_n_ticks()
    {
        var sut = new SignalReferenceCalculator();
        var refPx = Px.FromPrice(5999.50m, Tick);
        var (entry, invalidation, t1, t2) = sut.Compute(
            SignalDirection.Long, levelPrice: 6000.00m, referencePrice: refPx, inst: Inst(),
            invalidationTicks: 10, target1Ticks: 8, target2Ticks: 0);

        entry.Should().Be(5999.50m);
        // acceptance BELOW the level by 10 ticks = 6000.00 - 2.50
        invalidation.Should().Be(5997.50m);
        // target UP from entry (long profits as price rises)
        t1.Should().Be(5999.50m + 2.00m);
        t2.Should().BeNull("target2Ticks 0 means no second target");
    }

    [Fact]
    public void Zero_target_ticks_yields_null()
    {
        var sut = new SignalReferenceCalculator();
        var refPx = Px.FromPrice(6000.00m, Tick);
        var (_, _, t1, t2) = sut.Compute(
            SignalDirection.Short, 6000.00m, refPx, Inst(),
            invalidationTicks: 10, target1Ticks: 0, target2Ticks: 0);
        t1.Should().BeNull();
        t2.Should().BeNull();
    }
}
