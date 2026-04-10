using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests;

public class SignalScorerStubTests
{
    private static OptionsLevel Level(int strength) => new()
    {
        Id = Guid.NewGuid(), Source = "manual", SourceSymbol = "SPX", TradeSymbol = "ES",
        LevelPrice = 6425.00m, LevelType = "CALL_WALL", Bias = LevelBias.Resistance,
        Strength = strength, Notes = "",
        ValidFromUtc = new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), ValidUntilUtc = null,
    };

    [Fact]
    public void Score_IsDeterministic_AndAtOrAboveGate()
    {
        var fs = new StubFeatureSet(new Dictionary<FeatureKey, double> { [FeatureKey.LevelStrength] = 9 });
        var scorer = new SignalScorerStub();

        var a = scorer.Score(fs, Level(9), minFinalScore: 7.5);
        var b = scorer.Score(fs, Level(9), minFinalScore: 7.5);

        a.Should().Be(b);                       // deterministic
        a.final.Should().BeGreaterThanOrEqualTo(7.5);
        a.absorption.Should().BeInRange(0, 10);
        a.liquidity.Should().BeInRange(0, 10);
        a.context.Should().Be(5.0);             // V0 neutral market context (04 §4)
    }
}
