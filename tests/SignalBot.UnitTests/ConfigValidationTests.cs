using FluentAssertions;
using SignalBot.Core.Config;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class ConfigValidationTests
{
    private static InstrumentConfig ValidInstrument() => new()
    {
        Symbol = "ES",
        TickSize = 0.25m,
        TickValue = 12.50m,
        MaxDistanceTicks = 20,
        TargetRatio = 2.0,
        SierraSymbol = "ESM26",
        DtcHost = "127.0.0.1",
        DtcPort = 11099,
        DtcSymbolId = 1
    };

    private static AppConfig Valid() => new()
    {
        MarketData = new MarketDataConfig { Source = "fake" },
        Levels = new LevelsConfig { FilePath = "config/manual-levels.json" },
        Engine = new SignalEngineConfig
        {
            Thresholds = new SignalThresholds
            {
                Weights = new ScoringWeights { Strength = 0.35, Absorption = 0.40, Liquidity = 0.15, Context = 0.10 },
                MinFinalScore = 7.5
            }
        },
        Alerts = new AlertsConfig { Desktop = true },
        Instruments = new[] { ValidInstrument() },
        DatabasePath = "data/signals.db",
        TimezoneId = "America/New_York"
    };

    [Fact]
    public void ValidConfig_Passes()
    {
        var act = () => ConfigValidation.Validate(Valid());
        act.Should().NotThrow();
    }

    [Fact]
    public void UnknownSource_Throws()
    {
        var cfg = Valid() with
        {
            MarketData = Valid().MarketData with { Source = "live" }
        };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*Source*");
    }

    [Fact]
    public void WeightsNotSummingToOne_Throws()
    {
        var cfg = Valid() with
        {
            Engine = Valid().Engine with
            {
                Thresholds = Valid().Engine.Thresholds with
                {
                    Weights = new ScoringWeights { Strength = 0.50, Absorption = 0.50, Liquidity = 0.50, Context = 0.50 }
                }
            }
        };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*weight*");
    }

    [Fact]
    public void NonPositiveTickSize_Throws()
    {
        var cfg = Valid() with
        {
            Instruments = new[] { ValidInstrument() with { TickSize = 0m } }
        };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*TickSize*");
    }

    [Fact]
    public void NoInstruments_Throws()
    {
        var cfg = Valid() with { Instruments = Array.Empty<InstrumentConfig>() };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*Instruments*");
    }

    [Fact]
    public void EmptyTimezone_Throws()
    {
        var cfg = Valid() with { TimezoneId = "" };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*TimezoneId*");
    }

    [Fact]
    public void MinFinalScoreTooLow_Throws()
    {
        var cfg = Valid() with
        {
            Engine = Valid().Engine with
            {
                Thresholds = Valid().Engine.Thresholds with { MinFinalScore = -1.0 }
            }
        };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*MinFinalScore*");
    }

    [Fact]
    public void MinFinalScoreTooHigh_Throws()
    {
        var cfg = Valid() with
        {
            Engine = Valid().Engine with
            {
                Thresholds = Valid().Engine.Thresholds with { MinFinalScore = 10.1 }
            }
        };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*MinFinalScore*");
    }

    [Fact]
    public void DtcSourceWithoutHost_Throws()
    {
        var cfg = Valid() with
        {
            MarketData = Valid().MarketData with { Source = "dtc" },
            Instruments = new[] { ValidInstrument() with { DtcHost = "" } }
        };
        var act = () => ConfigValidation.Validate(cfg);
        act.Should().Throw<ConfigValidationException>()
            .WithMessage("*DtcHost*");
    }
}
