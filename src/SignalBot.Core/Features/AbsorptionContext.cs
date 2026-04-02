using SignalBot.Core.Models;

namespace SignalBot.Core.Features;

public sealed record AbsorptionContext(AbsorptionEvent Absorption, OptionsLevel Level, DateTime DecisionInstantUtc);
