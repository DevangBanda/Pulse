using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class ImmutableFeatureSetTests
{
    [Fact]
    public void Get_returns_stored_value_and_Keys_lists_them()
    {
        var fs = new ImmutableFeatureSet(new Dictionary<FeatureKey, double>
        {
            [FeatureKey.LevelStrength] = 9.0,
            [FeatureKey.AggBuyVolume5s] = 1850.0
        });

        fs.Get(FeatureKey.LevelStrength).Should().Be(9.0);
        fs.Get(FeatureKey.AggBuyVolume5s).Should().Be(1850.0);
        fs.Keys.Should().BeEquivalentTo(new[] { FeatureKey.LevelStrength, FeatureKey.AggBuyVolume5s });
    }

    [Fact]
    public void Get_throws_for_absent_key()
    {
        var fs = new ImmutableFeatureSet(new Dictionary<FeatureKey, double>());
        var act = () => fs.Get(FeatureKey.RewardFailureRatio);
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Type_exposes_no_public_mutators()
    {
        // Guards the causal/immutability boundary: no setter, no add/remove method.
        var methods = typeof(ImmutableFeatureSet).GetMethods(
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        methods.Should().NotContain(m =>
            m.Name.StartsWith("set_") || m.Name == "Add" || m.Name == "Remove" || m.Name == "Clear");
    }
}
