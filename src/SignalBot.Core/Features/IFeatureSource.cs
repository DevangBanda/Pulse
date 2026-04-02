namespace SignalBot.Core.Features;

public interface IFeatureSource
{
    IFeatureSet Build(AbsorptionContext ctx);
}
