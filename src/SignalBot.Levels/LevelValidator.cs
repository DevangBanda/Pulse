using System.Collections.Generic;
using SignalBot.Core.Models;

namespace SignalBot.Levels;

/// <summary>
/// Server-authoritative validation for a single manual level. Returns a list of
/// human-readable error messages; an empty list means the level is valid. Never
/// throws — bad input is data, not an exception (07 §2, 08 §6).
/// </summary>
public sealed class LevelValidator
{
    public IReadOnlyList<string> Validate(OptionsLevel lvl)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(lvl.SourceSymbol))
            errors.Add("SourceSymbol is required.");
        if (string.IsNullOrWhiteSpace(lvl.TradeSymbol))
            errors.Add("TradeSymbol is required.");
        if (string.IsNullOrWhiteSpace(lvl.LevelType))
            errors.Add("LevelType is required.");
        if (lvl.LevelPrice <= 0m)
            errors.Add("LevelPrice must be greater than 0.");
        if (lvl.Strength < 1 || lvl.Strength > 10)
            errors.Add("Strength must be between 1 and 10.");
        if (lvl.ValidUntilUtc is { } until && until <= lvl.ValidFromUtc)
            errors.Add("ValidUntilUtc must be after ValidFromUtc.");

        return errors;
    }
}
