using System;
using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Replay;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Replay;

public class ReportWriterTests
{
    private static SignalRow Row()
    {
        var sig = new TradingSignal
        {
            Id = Guid.NewGuid(), Symbol = "NQ", Direction = SignalDirection.Short,
            SetupType = SetupType.BuyersNotRewarded, LevelPrice = 21050m, LevelType = "CALL_WALL",
            LevelStrength = 9, EntryReference = 21050m, Invalidation = 21052m,
            Target1 = 21048m, Target2 = 21046m, FinalScore = 8.9,
            AbsorptionScore = 10, LiquidityScore = 8, MarketContextScore = 5,
            Features = new ImmutableFeatureSet(new Dictionary<FeatureKey, double>()),
            TimestampUtc = DateTime.UtcNow,
        };
        return new SignalRow(sig, new ReplayOutcome(8, 2, "TARGET1", 12.0));
    }

    [Fact]
    public void WritesCsvHeaderAndRow()
    {
        var path = Path.GetTempFileName();
        ReportWriter.WriteCsv(new ReplayResult(new[] { Row() }), path);
        var lines = File.ReadAllLines(path);
        lines[0].Should().Contain("finalScore").And.Contain("result").And.Contain("mfeTicks");
        // Pin feature columns present in the header
        lines[0].Should().Contain("feat_DistanceToLevelTicks").And.Contain("feat_RewardFailureRatio");
        lines.Should().HaveCount(2);
        lines[1].Should().Contain("TARGET1");
        // Pin InvariantCulture formatting for key numeric fields
        lines[1].Should().Contain("8.9").And.Contain("21050").And.Contain("TARGET1");
        // Column count must match header — a locale regression (decimal comma) would add spurious columns
        lines[1].Split(',').Length.Should().Be(lines[0].Split(',').Length);
    }

    [Fact]
    public void WritesSummaryJson()
    {
        var path = Path.GetTempFileName();
        ReportWriter.WriteSummary(new ReplayResult(new[] { Row() }), path);
        var json = File.ReadAllText(path);
        json.Should().Contain("\"totalSignals\": 1").And.Contain("TARGET1");
        // System.Text.Json serializes whole-valued doubles without a decimal point (1.0 → 1, 8.0 → 8)
        json.Should().Contain("\"winRate\": 1")
            .And.Contain("\"avgMfeTicks\": 8")
            .And.Contain("\"avgMaeTicks\": 2");
    }
}
