using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class CooldownFilterTests
{
    private static readonly DateTime T = new(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Lvl = Guid.NewGuid();

    [Fact]
    public void First_signal_is_allowed()
    {
        var sut = new CooldownFilter();
        sut.Allow("ES", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
    }

    [Fact]
    public void Within_cooldown_is_blocked()
    {
        var sut = new CooldownFilter();
        sut.Allow("ES", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
        sut.Allow("ES", Lvl, SignalDirection.Short, T.AddSeconds(119), 120).Should().BeFalse();
    }

    [Fact]
    public void At_exactly_cooldown_boundary_is_allowed()
    {
        var sut = new CooldownFilter();
        sut.Allow("ES", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
        // 120s later: cooldown elapsed (>= boundary), allowed again.
        sut.Allow("ES", Lvl, SignalDirection.Short, T.AddSeconds(120), 120).Should().BeTrue();
    }

    [Fact]
    public void Different_direction_is_independent()
    {
        var sut = new CooldownFilter();
        sut.Allow("ES", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
        sut.Allow("ES", Lvl, SignalDirection.Long, T, 120).Should().BeTrue();
    }

    [Fact]
    public void Different_level_is_independent()
    {
        var sut = new CooldownFilter();
        var other = Guid.NewGuid();
        sut.Allow("ES", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
        sut.Allow("ES", other, SignalDirection.Short, T, 120).Should().BeTrue();
    }

    [Fact]
    public void Different_symbol_is_independent()
    {
        var sut = new CooldownFilter();
        sut.Allow("ES", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
        sut.Allow("NQ", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
    }

    [Fact]
    public void Allowing_again_after_cooldown_resets_the_window()
    {
        var sut = new CooldownFilter();
        sut.Allow("ES", Lvl, SignalDirection.Short, T, 120).Should().BeTrue();
        sut.Allow("ES", Lvl, SignalDirection.Short, T.AddSeconds(120), 120).Should().BeTrue();
        // new window started at T+120; T+200 (80s later) is blocked
        sut.Allow("ES", Lvl, SignalDirection.Short, T.AddSeconds(200), 120).Should().BeFalse();
    }
}
