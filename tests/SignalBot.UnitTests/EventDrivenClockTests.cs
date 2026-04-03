using FluentAssertions;
using SignalBot.Core.Time;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class EventDrivenClockTests
{
    private static DateTime Utc(int second) => new(2026, 6, 28, 14, 30, second, DateTimeKind.Utc);

    [Fact]
    public void UtcNow_BeforeAnyAdvance_IsMinValueUtc()
    {
        var clock = new EventDrivenClock();
        clock.UtcNow.Should().Be(DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc));
        clock.UtcNow.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Advance_MovesClockForward()
    {
        var clock = new EventDrivenClock();
        clock.Advance(Utc(10));
        clock.UtcNow.Should().Be(Utc(10));
        clock.UtcNow.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Advance_WithEarlierTime_DoesNotGoBackwards()
    {
        var clock = new EventDrivenClock();
        clock.Advance(Utc(20));
        clock.Advance(Utc(5));
        clock.UtcNow.Should().Be(Utc(20));
    }

    [Fact]
    public void Advance_WithEqualTime_StaysPut()
    {
        var clock = new EventDrivenClock();
        clock.Advance(Utc(20));
        clock.Advance(Utc(20));
        clock.UtcNow.Should().Be(Utc(20));
    }

    [Fact]
    public void Advance_NonUtcInput_IsTreatedAsUtcTicks()
    {
        var clock = new EventDrivenClock();
        var unspecified = new DateTime(2026, 6, 28, 14, 30, 30, DateTimeKind.Unspecified);
        clock.Advance(unspecified);
        clock.UtcNow.Should().Be(new DateTime(2026, 6, 28, 14, 30, 30, DateTimeKind.Utc));
    }
}
