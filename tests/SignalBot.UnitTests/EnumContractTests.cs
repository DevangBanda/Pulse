using FluentAssertions;
using SignalBot.Core.Enums;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class EnumContractTests
{
    [Fact]
    public void LevelBias_HasExpectedMembers()
    {
        Enum.GetNames<LevelBias>().Should().Equal("Support", "Resistance", "Magnet");
    }

    [Fact]
    public void SignalDirection_HasExpectedMembers()
    {
        Enum.GetNames<SignalDirection>().Should().Equal("Long", "Short");
    }

    [Fact]
    public void SetupType_HasExpectedMembers()
    {
        Enum.GetNames<SetupType>().Should().Equal("BuyersNotRewarded", "SellersNotRewarded");
    }

    [Fact]
    public void DepthSide_HasExpectedMembers()
    {
        Enum.GetNames<DepthSide>().Should().Equal("Bid", "Ask");
    }

    [Fact]
    public void DepthAction_HasExpectedMembers()
    {
        Enum.GetNames<DepthAction>().Should().Equal("Snapshot", "Add", "Update", "Delete");
    }

    [Fact]
    public void AggressorSide_HasExpectedMembers()
    {
        Enum.GetNames<AggressorSide>().Should().Equal("Buy", "Sell", "Unknown");
    }

    [Fact]
    public void FeedHealthState_HasExpectedMembers()
    {
        Enum.GetNames<FeedHealthState>().Should().Equal("Connected", "Degraded", "Stale", "Disconnected");
    }

    [Fact]
    public void SnapshotType_HasExpectedMembers()
    {
        Enum.GetNames<SnapshotType>().Should().Equal("PreSignal", "AtSignal", "PostSignal30S", "PostSignal5M");
    }

    [Fact]
    public void FeatureKey_HasExpectedMembers()
    {
        Enum.GetNames<FeatureKey>().Should().Equal(
            "DistanceToLevelTicks", "LevelStrength",
            "AggBuyVolume5s", "AggSellVolume5s", "AggBuyVolume30s", "AggSellVolume30s",
            "LargeBuyCount", "LargeSellCount",
            "MaxFavorableMoveTicks", "MaxAdverseMoveTicks",
            "BidDepthNear", "AskDepthNear", "BookImbalance",
            "ReloadApproximation", "PullApproximation", "DepthPersistence",
            "RewardFailureRatio");
    }
}
