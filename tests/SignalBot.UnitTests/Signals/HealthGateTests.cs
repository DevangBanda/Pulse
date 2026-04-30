using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class HealthGateTests
{
    [Fact]
    public void Allows_when_connected_and_spread_sane()
    {
        var sut = new HealthGate();
        sut.CanEmit(FeedHealthState.Connected, spreadTicks: 1, maxSpreadTicks: 8).Should().BeTrue();
        sut.CanEmit(FeedHealthState.Connected, spreadTicks: 4, maxSpreadTicks: 8).Should().BeTrue();
    }

    [Theory]
    [InlineData(FeedHealthState.Degraded)]
    [InlineData(FeedHealthState.Stale)]
    [InlineData(FeedHealthState.Disconnected)]
    public void Suppresses_when_not_connected(FeedHealthState state)
    {
        var sut = new HealthGate();
        sut.CanEmit(state, spreadTicks: 1, maxSpreadTicks: 8).Should().BeFalse();
    }

    [Fact]
    public void Suppresses_when_spread_too_wide()
    {
        var sut = new HealthGate();
        sut.CanEmit(FeedHealthState.Connected, spreadTicks: 9, maxSpreadTicks: 8).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]   // locked
    [InlineData(-1)]  // crossed
    public void Suppresses_when_book_crossed_or_locked(int spread)
    {
        var sut = new HealthGate();
        sut.CanEmit(FeedHealthState.Connected, spreadTicks: spread, maxSpreadTicks: 8).Should().BeFalse();
    }
}
