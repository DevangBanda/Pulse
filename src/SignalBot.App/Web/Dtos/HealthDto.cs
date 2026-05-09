using System.Collections.Generic;

namespace SignalBot.App.Web.Dtos;

// Per-symbol feed state names + an overall healthy flag (200/503 source).
public sealed record HealthDto(IReadOnlyDictionary<string, string> Symbols, bool Healthy);
