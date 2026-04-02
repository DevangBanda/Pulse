using FluentAssertions;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class PxTests
{
    [Fact]
    public void FromPrice_ConvertsToTicks_UsingTickSize()
    {
        Px.FromPrice(6425.00m, 0.25m).Ticks.Should().Be(25700);
    }

    [Fact]
    public void FromPrice_RoundsToNearestTick()
    {
        Px.FromPrice(6425.12m, 0.25m).Ticks.Should().Be(25700);
        Px.FromPrice(6425.13m, 0.25m).Ticks.Should().Be(25701);
    }

    [Fact]
    public void ToPrice_IsInverseOfFromPrice()
    {
        var px = Px.FromPrice(6424.75m, 0.25m);
        px.ToPrice(0.25m).Should().Be(6424.75m);
    }

    [Fact]
    public void Px_ValueEquality_HoldsForEqualTicks()
    {
        new Px(42).Should().Be(new Px(42));
        new Px(42).Should().NotBe(new Px(43));
    }
}
