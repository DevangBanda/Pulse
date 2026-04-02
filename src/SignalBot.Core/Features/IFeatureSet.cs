using SignalBot.Core.Enums;

namespace SignalBot.Core.Features;

public interface IFeatureSet
{
    double Get(FeatureKey key);
    IEnumerable<FeatureKey> Keys { get; }
}
