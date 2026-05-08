using System;
using System.Globalization;
using System.Text;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Alerts;

// Canonical alert text (04 §7). The engine emits structured TradingSignals;
// this is the ONLY place that renders them to human text. Every alert ends with
// "Manual confirmation required." — never an actionable order instruction.
public sealed class AlertFormatter
{
    public string Format(TradingSignal s)
    {
        var ci = CultureInfo.InvariantCulture;
        var band = Band(s.FinalScore).ToUpperInvariant();
        var sb = new StringBuilder();

        // Line 1: ES SHORT WATCH — 6425.00
        sb.Append(s.Symbol).Append(' ')
          .Append(s.Direction == SignalDirection.Short ? "SHORT" : "LONG").Append(' ')
          .Append(band).Append(" — ")
          .AppendLine(s.LevelPrice.ToString("0.00", ci));

        // Line 2: Level: <type> / <bias inferred from direction> · strength 9/10
        var biasWord = s.Direction == SignalDirection.Short ? "Resistance" : "Support";
        sb.Append("Level: ").Append(Pretty(s.LevelType)).Append(" / ").Append(biasWord)
          .Append(" · strength ").Append(s.LevelStrength.ToString(ci)).AppendLine("/10");

        // Line 3: evidence checks from decision features
        var dist = (int)Math.Round(s.Features.Get(FeatureKey.DistanceToLevelTicks));
        var buyVol = (long)Math.Round(s.Features.Get(FeatureKey.AggBuyVolume5s));
        var sellVol = (long)Math.Round(s.Features.Get(FeatureKey.AggSellVolume5s));
        var reward = (int)Math.Round(s.Features.Get(FeatureKey.MaxFavorableMoveTicks));
        var aggVol = s.Direction == SignalDirection.Short ? buyVol : sellVol;
        var aggWord = s.Direction == SignalDirection.Short ? "buy" : "sell";
        sb.Append("✓ within ").Append(dist.ToString(ci)).Append(" ticks · ")
          .Append("✓ 5s ").Append(aggWord).Append(" vol ").Append(aggVol.ToString("#,0", ci)).Append(" · ")
          .Append("✓ max reward ").Append(reward.ToString(ci)).AppendLine(" ticks");

        // Line 4: Signal score: 8.2 / 10
        sb.Append("Signal score: ").Append(s.FinalScore.ToString("0.0", ci)).AppendLine(" / 10");

        // Line 5: Invalidation: acceptance <above|below> <price>
        var accept = s.Direction == SignalDirection.Short ? "above" : "below";
        sb.Append("Invalidation: acceptance ").Append(accept).Append(' ')
          .AppendLine(s.Invalidation.ToString("0.00", ci));

        // Mandatory trailer.
        sb.Append("Manual confirmation required.");
        return sb.ToString();
    }

    // Interpretation bands (04 §4) — these are labels, not gates.
    private static string Band(double final) => final switch
    {
        < 5.0 => "ignore",
        < 6.5 => "watch",
        < 7.5 => "weak",
        < 8.5 => "valid",
        _ => "A+"
    };

    private static string Pretty(string levelType) =>
        levelType.Replace('_', ' ').ToLowerInvariant() switch
        {
            "call wall" => "Call Wall",
            "put wall" => "Put Wall",
            "gamma support" => "Gamma Support",
            "gamma resistance" => "Gamma Resistance",
            var other => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(other)
        };
}
