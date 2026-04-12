using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SignalBot.App.Web;
using Xunit;

namespace SignalBot.UnitTests;

public class WebSocketHubTests
{
    private static WebSocketHub Hub() => new(NullLogger<WebSocketHub>.Instance);

    [Fact]
    public void Serialize_HelloFrame_HasTypeAndSeq()
    {
        var json = Hub().Serialize(new HelloWsMessage(0, "2026-06-28T15:00:00Z", new[] { "ES", "NQ" }));

        json.Should().Contain("\"type\":\"hello\"");
        json.Should().Contain("\"seq\":0");
        json.Should().Contain("\"symbols\":[\"ES\",\"NQ\"]");
    }

    [Fact]
    public void Serialize_SignalFrame_HasTypeAndCamelCaseDto()
    {
        var dto = new SignalDto { Symbol = "ES", Direction = "Short", FinalScore = 8.2 };
        var json = Hub().Serialize(new SignalWsMessage(3, dto));

        json.Should().Contain("\"type\":\"signal\"");
        json.Should().Contain("\"seq\":3");
        json.Should().Contain("\"symbol\":\"ES\"");
        json.Should().Contain("\"finalScore\":8.2");
    }

    [Fact]
    public void Serialize_QuoteFrame_HasNumericPrices()
    {
        var json = Hub().Serialize(new QuoteWsMessage(2, "ES", 6424.75m, 6425.00m, 6425.00m, "2026-06-28T15:00:00Z"));

        json.Should().Contain("\"type\":\"quote\"");
        json.Should().Contain("\"bid\":6424.75");
        json.Should().Contain("\"ask\":6425.00");
    }
}
