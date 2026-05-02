using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.GoldenTests;

internal static class SignalProjection
{
    private static readonly FeatureKey[] OrderedKeys =
    {
        FeatureKey.DistanceToLevelTicks, FeatureKey.LevelStrength,
        FeatureKey.AggBuyVolume5s, FeatureKey.AggSellVolume5s,
        FeatureKey.AggBuyVolume30s, FeatureKey.AggSellVolume30s,
        FeatureKey.LargeBuyCount, FeatureKey.LargeSellCount,
        FeatureKey.MaxFavorableMoveTicks, FeatureKey.MaxAdverseMoveTicks,
        FeatureKey.BidDepthNear, FeatureKey.AskDepthNear, FeatureKey.BookImbalance,
        FeatureKey.ReloadApproximation, FeatureKey.PullApproximation,
        FeatureKey.DepthPersistence, FeatureKey.RewardFailureRatio
    };

    // Project ONLY logic-derived fields (excludes Id and any wall-clock), so the
    // result is byte-stable across runs (02 §4 / 07 §6).
    public static string Project(IReadOnlyList<TradingSignal> signals)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        foreach (var s in signals)
        {
            sb.Append(s.Symbol).Append('|')
              .Append(s.Direction).Append('|')
              .Append(s.SetupType).Append('|')
              .Append(s.LevelPrice.ToString(c)).Append('|')
              .Append(s.LevelType).Append('|')
              .Append(s.LevelStrength.ToString(c)).Append('|')
              .Append(s.EntryReference.ToString(c)).Append('|')
              .Append(s.Invalidation.ToString(c)).Append('|')
              .Append((s.Target1?.ToString(c)) ?? "-").Append('|')
              .Append((s.Target2?.ToString(c)) ?? "-").Append('|')
              .Append(s.AbsorptionScore.ToString("F6", c)).Append('|')
              .Append(s.LiquidityScore.ToString("F6", c)).Append('|')
              .Append(s.MarketContextScore.ToString("F6", c)).Append('|')
              .Append(s.FinalScore.ToString("F6", c)).Append('|')
              .Append(s.TimestampUtc.ToString("O", c)).Append('|');
            foreach (var k in OrderedKeys)
                sb.Append(k).Append('=').Append(s.Features.Get(k).ToString("F6", c)).Append(';');
            sb.Append('\n');
        }
        return sb.ToString();
    }
}

public class GoldenReplayTests
{
    private static string GoldenFile(string session) =>
        Path.Combine(AppContext.BaseDirectory, "fixtures", "golden", session + ".golden.txt");

    [Theory]
    [InlineData("buyers-not-rewarded")]
    [InlineData("sellers-not-rewarded")]
    [InlineData("rewarded-no-signal")]
    [InlineData("chop-no-level")]
    [InlineData("degraded-feed")]
    public void Replay_matches_golden(string session)
    {
        var emitted = ReplayHarness.Run(session);            // drives real SignalEngine over the fixture
        string actual = SignalProjection.Project(emitted);
        string expected = File.ReadAllText(GoldenFile(session));
        actual.Should().Be(expected);
    }
}
