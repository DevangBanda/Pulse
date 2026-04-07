using System;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Levels;
using Xunit;

namespace SignalBot.UnitTests;

public class LevelValidatorTests
{
    private static OptionsLevel Valid() => new()
    {
        Id = Guid.NewGuid(),
        Source = "manual",
        SourceSymbol = "SPX",
        TradeSymbol = "ES",
        LevelPrice = 6425.00m,
        LevelType = "CALL_WALL",
        Bias = LevelBias.Resistance,
        Strength = 9,
        Notes = "",
        ValidFromUtc = new DateTime(2026, 6, 28, 13, 30, 0, DateTimeKind.Utc),
        ValidUntilUtc = new DateTime(2026, 6, 28, 20, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void Validate_GoodLevel_ReturnsNoErrors()
    {
        new LevelValidator().Validate(Valid()).Should().BeEmpty();
    }

    [Fact]
    public void Validate_StrengthOutOfRange_ReturnsError()
    {
        var lvl = Valid() with { Strength = 11 };
        new LevelValidator().Validate(lvl).Should().Contain(e => e.Contains("Strength"));
    }

    [Fact]
    public void Validate_NonPositivePrice_ReturnsError()
    {
        var lvl = Valid() with { LevelPrice = 0m };
        new LevelValidator().Validate(lvl).Should().Contain(e => e.Contains("LevelPrice"));
    }

    [Fact]
    public void Validate_MissingTradeSymbol_ReturnsError()
    {
        var lvl = Valid() with { TradeSymbol = "" };
        new LevelValidator().Validate(lvl).Should().Contain(e => e.Contains("TradeSymbol"));
    }

    [Fact]
    public void Validate_ValidFromNotBeforeValidUntil_ReturnsError()
    {
        var lvl = Valid() with
        {
            ValidFromUtc = new DateTime(2026, 6, 28, 20, 0, 0, DateTimeKind.Utc),
            ValidUntilUtc = new DateTime(2026, 6, 28, 13, 30, 0, DateTimeKind.Utc),
        };
        new LevelValidator().Validate(lvl).Should().Contain(e => e.Contains("ValidUntilUtc"));
    }

    [Fact]
    public void Validate_NullValidUntil_IsAllowed()
    {
        var lvl = Valid() with { ValidUntilUtc = null };
        new LevelValidator().Validate(lvl).Should().BeEmpty();
    }
}
