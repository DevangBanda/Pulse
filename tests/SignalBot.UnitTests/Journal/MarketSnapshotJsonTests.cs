using FluentAssertions;
using SignalBot.Journal;
using Xunit;

namespace SignalBot.UnitTests.Journal;

public class MarketSnapshotJsonTests
{
    [Fact]
    public void Build_produces_stable_key_ordered_json()
    {
        var json = MarketSnapshotJson.Build(
            bestBid: 6000.00m, bestBidSize: 120,
            bestAsk: 6000.25m, bestAskSize: 90,
            bidDepthNear: 300, askDepthNear: 900,
            bookImbalance: -0.5m, spreadTicks: 1);

        json.Should().Be(
            "{\"bestBid\":6000.00,\"bestBidSize\":120,\"bestAsk\":6000.25,\"bestAskSize\":90," +
            "\"bidDepthNear\":300,\"askDepthNear\":900,\"bookImbalance\":-0.5,\"spreadTicks\":1}");
    }

    [Fact]
    public void Build_is_deterministic_for_same_input()
    {
        var a = MarketSnapshotJson.Build(6000.00m, 1, 6000.25m, 2, 3, 4, 0m, 1);
        var b = MarketSnapshotJson.Build(6000.00m, 1, 6000.25m, 2, 3, 4, 0m, 1);
        a.Should().Be(b);
    }
}
