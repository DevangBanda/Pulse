using System.Collections.Generic;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;

namespace SignalBot.Signals;

/// <summary>
/// Immutable IFeatureSet backed by a fixed dictionary. The interface and shape
/// are permanent; only the placeholder values supplied by the 0.2 stub engine are
/// temporary (replaced by AbsoluteThresholdFeatureSource in 0.5). All values are
/// decision-only — never derived from post-signal events (04 §3 causality).
/// </summary>
public sealed class StubFeatureSet : IFeatureSet
{
    private readonly IReadOnlyDictionary<FeatureKey, double> _values;

    public StubFeatureSet(IReadOnlyDictionary<FeatureKey, double> values) => _values = values;

    public double Get(FeatureKey key) => _values.TryGetValue(key, out var v) ? v : 0d;

    public IEnumerable<FeatureKey> Keys => _values.Keys;
}
