using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests;

public class StubFeatureSetTests
{
    [Fact]
    public void Get_ReturnsStoredValue_OrZeroWhenAbsent()
    {
        var fs = new StubFeatureSet(new Dictionary<FeatureKey, double>
        {
            [FeatureKey.AggBuyVolume5s] = 1150,
            [FeatureKey.DistanceToLevelTicks] = 0,
        });

        fs.Get(FeatureKey.AggBuyVolume5s).Should().Be(1150);
        fs.Get(FeatureKey.DistanceToLevelTicks).Should().Be(0);
        fs.Get(FeatureKey.BookImbalance).Should().Be(0); // absent → 0
    }

    [Fact]
    public void Keys_ReflectsSuppliedKeys()
    {
        var fs = new StubFeatureSet(new Dictionary<FeatureKey, double>
        {
            [FeatureKey.AggBuyVolume5s] = 1,
            [FeatureKey.LevelStrength] = 9,
        });

        fs.Keys.Should().BeEquivalentTo(new[] { FeatureKey.AggBuyVolume5s, FeatureKey.LevelStrength });
    }
}
