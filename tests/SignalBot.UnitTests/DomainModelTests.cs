using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class DomainModelTests
{
    private static readonly DateTime T = new(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void OptionsLevel_HasManualSourceDefault_AndInitMembers()
    {
        var lvl = new OptionsLevel
        {
            Id = Guid.NewGuid(),
            SourceSymbol = "SPX",
            TradeSymbol = "ES",
            LevelPrice = 6425.00m,
            LevelType = "CALL_WALL",
            Bias = LevelBias.Resistance,
            Strength = 8,
            ValidFromUtc = T
        };
        lvl.Source.Should().Be("manual");
        lvl.Notes.Should().Be("");
        lvl.ValidUntilUtc.Should().BeNull();
        lvl.Bias.Should().Be(LevelBias.Resistance);
    }

    [Fact]
    public void AbsorptionEvent_DefaultsAreSafe_AndFieldsRoundTrip()
    {
        var lvl = new OptionsLevel { TradeSymbol = "ES", LevelPrice = 6425m, ValidFromUtc = T };
        var ev = new AbsorptionEvent
        {
            Symbol = "ES",
            Level = lvl,
            SetupType = SetupType.SellersNotRewarded,
            Direction = SignalDirection.Long,
            AggBuyVolume5s = 100,
            DistanceToLevelTicks = 2,
            LiquidityScore = 7.5,
            ReferencePrice = new Px(25700),
            FeedTimeUtc = T
        };
        ev.Direction.Should().Be(SignalDirection.Long);
        ev.ReferencePrice.Ticks.Should().Be(25700);
        ev.FeedTimeUtc.Should().Be(T);
    }

    [Fact]
    public void TradingSignal_CarriesScoresAndEventTime()
    {
        var sig = new TradingSignal
        {
            Id = Guid.NewGuid(),
            Symbol = "ES",
            Direction = SignalDirection.Short,
            SetupType = SetupType.BuyersNotRewarded,
            LevelPrice = 6425.00m,
            LevelType = "CALL_WALL",
            LevelStrength = 8,
            EntryReference = 6425.00m,
            Invalidation = 6427.00m,
            FinalScore = 8.2,
            TimestampUtc = T
        };
        sig.FinalScore.Should().Be(8.2);
        sig.TimestampUtc.Should().Be(T);
        sig.Target1.Should().BeNull();
    }

    [Fact]
    public void SignalOutcome_IsMutableViaWith_AndDefaultsNull()
    {
        var sid = Guid.NewGuid();
        var oc = new SignalOutcome { Id = Guid.NewGuid(), SignalId = sid, CreatedAtUtc = T };
        oc.Result.Should().BeNull();
        var graded = oc with { Result = "WIN", RealizedR = 2.0 };
        graded.Result.Should().Be("WIN");
        graded.SignalId.Should().Be(sid);
    }

    [Fact]
    public void MarketSnapshot_CarriesTypeAndPayload()
    {
        var snap = new MarketSnapshot
        {
            Id = Guid.NewGuid(),
            SignalId = Guid.NewGuid(),
            Symbol = "ES",
            SnapshotType = SnapshotType.AtSignal,
            JsonPayload = "{\"bids\":[]}",
            FeedTimeUtc = T,
            CreatedAtUtc = T
        };
        snap.SnapshotType.Should().Be(SnapshotType.AtSignal);
        snap.JsonPayload.Should().Contain("bids");
    }
}
