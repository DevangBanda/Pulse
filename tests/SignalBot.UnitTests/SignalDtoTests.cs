using System;
using System.Collections.Generic;
using System.Text.Json;
using FluentAssertions;
using SignalBot.App.Web;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests;

public class SignalDtoTests
{
    private static TradingSignal Sample()
    {
        var features = new ImmutableFeatureSet(new Dictionary<FeatureKey, double>
        {
            [FeatureKey.AggBuyVolume5s] = 1150,
            [FeatureKey.DistanceToLevelTicks] = 0,
        });
        return new TradingSignal
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Symbol = "ES",
            Direction = SignalDirection.Short,
            SetupType = SetupType.BuyersNotRewarded,
            LevelPrice = 6425.00m,
            LevelType = "CALL_WALL",
            LevelStrength = 9,
            LevelId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            EntryReference = 6425.00m,
            Invalidation = 6427.00m,
            Target1 = null,
            Target2 = null,
            Features = features,
            AbsorptionScore = 8.0,
            LiquidityScore = 5.0,
            MarketContextScore = 5.0,
            FinalScore = 8.2,
            TimestampUtc = new DateTime(2026, 6, 28, 15, 0, 1, DateTimeKind.Utc),
        };
    }

    [Fact]
    public void From_MapsScalarFields()
    {
        var dto = SignalDto.From(Sample());

        dto.Symbol.Should().Be("ES");
        dto.Direction.Should().Be("Short");
        dto.SetupType.Should().Be("BuyersNotRewarded");
        dto.LevelPrice.Should().Be(6425.00m);
        dto.FinalScore.Should().Be(8.2);
        dto.Invalidation.Should().Be(6427.00m);
    }

    [Fact]
    public void From_FlattensFeaturesIntoObject()
    {
        var dto = SignalDto.From(Sample());

        dto.Features.Should().ContainKey("AggBuyVolume5s").WhoseValue.Should().Be(1150);
        dto.Features.Should().ContainKey("DistanceToLevelTicks").WhoseValue.Should().Be(0);
    }

    [Fact]
    public void Serialize_UsesCamelCase_AndEnumStrings()
    {
        var dto = SignalDto.From(Sample());
        var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var json = JsonSerializer.Serialize(dto, opts);

        json.Should().Contain("\"symbol\":\"ES\"");
        json.Should().Contain("\"direction\":\"Short\"");
        json.Should().Contain("\"finalScore\":8.2");
        json.Should().Contain("\"features\":");
    }
}
