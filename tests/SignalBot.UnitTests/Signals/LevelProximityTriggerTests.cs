using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Config;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class LevelProximityTriggerTests
{
    private const decimal Tick = 0.25m;
    private static readonly DateTime T = new(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);

    private static OptionsLevel Level(decimal price, int strength,
        DateTime? from = null, DateTime? until = null) => new()
    {
        Id = Guid.NewGuid(),
        TradeSymbol = "ES",
        LevelPrice = price,
        LevelType = "CALL_WALL",
        Bias = LevelBias.Resistance,
        Strength = strength,
        ValidFromUtc = from ?? T.AddHours(-1),
        ValidUntilUtc = until
    };

    private static LevelsFilterConfig Filter(int maxDist = 12, int minStrength = 5, int maxAgeMin = 0) => new()
    {
        MaxDistanceTicks = new Dictionary<string, int> { ["ES"] = maxDist },
        MinLevelStrength = minStrength,
        MaxLevelAgeMinutes = maxAgeMin
    };

    private static InstrumentConfig Inst() => new()
    {
        Symbol = "ES", TickSize = Tick, MaxDistanceTicks = 12, TargetRatio = 50.0
    };

    [Theory]
    [InlineData(6000.00, true)]   // distance 0
    [InlineData(6003.00, true)]   // 12 ticks away (== max, inclusive)
    [InlineData(6003.25, false)]  // 13 ticks away (> max)
    [InlineData(5997.00, true)]   // 12 ticks below
    public void Respects_distance_inclusive(decimal price, bool expected)
    {
        var sut = new LevelProximityTrigger();
        var lvl = Level(6000.00m, strength: 9);
        var px = Px.FromPrice(price, Tick);
        sut.IsActive(lvl, px, T, Filter(maxDist: 12), Inst()).Should().Be(expected);
    }

    [Fact]
    public void Rejects_below_min_strength()
    {
        var sut = new LevelProximityTrigger();
        var lvl = Level(6000.00m, strength: 4);  // min is 5
        var px = Px.FromPrice(6000.00m, Tick);
        sut.IsActive(lvl, px, T, Filter(minStrength: 5), Inst()).Should().BeFalse();
    }

    [Fact]
    public void Rejects_when_valid_until_passed()
    {
        var sut = new LevelProximityTrigger();
        var lvl = Level(6000.00m, strength: 9, until: T.AddSeconds(-1));
        var px = Px.FromPrice(6000.00m, Tick);
        sut.IsActive(lvl, px, T, Filter(), Inst()).Should().BeFalse();
    }

    [Fact]
    public void Rejects_before_valid_from()
    {
        var sut = new LevelProximityTrigger();
        var lvl = Level(6000.00m, strength: 9, from: T.AddSeconds(1));
        var px = Px.FromPrice(6000.00m, Tick);
        sut.IsActive(lvl, px, T, Filter(), Inst()).Should().BeFalse();
    }

    [Fact]
    public void Rejects_when_older_than_max_age()
    {
        var sut = new LevelProximityTrigger();
        var lvl = Level(6000.00m, strength: 9, from: T.AddMinutes(-31));
        var px = Px.FromPrice(6000.00m, Tick);
        sut.IsActive(lvl, px, T, Filter(maxAgeMin: 30), Inst()).Should().BeFalse();
    }

    [Fact]
    public void Allows_within_max_age()
    {
        var sut = new LevelProximityTrigger();
        var lvl = Level(6000.00m, strength: 9, from: T.AddMinutes(-29));
        var px = Px.FromPrice(6000.00m, Tick);
        sut.IsActive(lvl, px, T, Filter(maxAgeMin: 30), Inst()).Should().BeTrue();
    }
}
