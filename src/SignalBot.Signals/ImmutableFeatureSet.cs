using SignalBot.Core.Enums;
using SignalBot.Core.Features;

namespace SignalBot.Signals;

/// <summary>
/// Immutable feature set. Built once by the feature source at the decision
/// instant and never mutated — the outcome tracker has no way to write it,
/// which is part of the causal boundary (04 §3).
/// </summary>
public sealed class ImmutableFeatureSet : IFeatureSet
{
    private readonly IReadOnlyDictionary<FeatureKey, double> _values;

    public ImmutableFeatureSet(IReadOnlyDictionary<FeatureKey, double> values)
    {
        // Defensive copy so the caller cannot mutate the backing store afterwards.
        _values = new Dictionary<FeatureKey, double>(values);
    }

    public double Get(FeatureKey key) =>
        _values.TryGetValue(key, out var v)
            ? v
            : throw new KeyNotFoundException($"Feature '{key}' is not present.");

    public IEnumerable<FeatureKey> Keys => _values.Keys;
}
