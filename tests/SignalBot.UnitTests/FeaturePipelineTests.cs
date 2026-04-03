using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class FeaturePipelineTests
{
    private sealed class DictFeatureSet : IFeatureSet
    {
        private readonly Dictionary<FeatureKey, double> _values;
        public DictFeatureSet(Dictionary<FeatureKey, double> values) => _values = values;
        public double Get(FeatureKey key) => _values[key];
        public IEnumerable<FeatureKey> Keys => _values.Keys;
    }

    private sealed class FixedSource : IFeatureSource
    {
        public IFeatureSet Build(AbsorptionContext ctx) =>
            new DictFeatureSet(new Dictionary<FeatureKey, double>
            {
                [FeatureKey.DistanceToLevelTicks] = ctx.Absorption.DistanceToLevelTicks,
                [FeatureKey.LevelStrength] = ctx.Level.Strength
            });
    }

    [Fact]
    public void FeatureSource_BuildsFeatureSet_FromContext()
    {
        var lvl = new OptionsLevel { TradeSymbol = "ES", Strength = 8, ValidFromUtc = DateTime.UnixEpoch };
        var abs = new AbsorptionEvent { Symbol = "ES", Level = lvl, DistanceToLevelTicks = 2 };
        var ctx = new AbsorptionContext(abs, lvl, new DateTime(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc));

        IFeatureSource source = new FixedSource();
        IFeatureSet set = source.Build(ctx);

        set.Get(FeatureKey.DistanceToLevelTicks).Should().Be(2);
        set.Get(FeatureKey.LevelStrength).Should().Be(8);
        set.Keys.Should().Contain(FeatureKey.LevelStrength);
    }

    [Fact]
    public void AbsorptionContext_ExposesDecisionInstant()
    {
        var t = new DateTime(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc);
        var lvl = new OptionsLevel { TradeSymbol = "ES", ValidFromUtc = t };
        var abs = new AbsorptionEvent { Symbol = "ES", Level = lvl };
        var ctx = new AbsorptionContext(abs, lvl, t);
        ctx.DecisionInstantUtc.Should().Be(t);
    }
}
