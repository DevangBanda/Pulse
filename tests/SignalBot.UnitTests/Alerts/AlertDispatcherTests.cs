using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.Alerts;
using SignalBot.Core.Channels;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests.Alerts;

public sealed class AlertDispatcherTests
{
    private sealed class RecordingSink : IAlertSink
    {
        public readonly List<string> Texts = new();
        public Task DispatchAsync(string formattedText, TradingSignal s, CancellationToken ct)
        {
            Texts.Add(formattedText);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingSink : IAlertSink
    {
        public int Calls;
        public Task DispatchAsync(string formattedText, TradingSignal s, CancellationToken ct)
        {
            Calls++;
            throw new InvalidOperationException("sink boom");
        }
    }

    private sealed class EmptyFeatures : IFeatureSet
    {
        public double Get(FeatureKey key) => 0d;
        public IEnumerable<FeatureKey> Keys => Array.Empty<FeatureKey>();
    }

    private static TradingSignal Sig() => new()
    {
        Id = Guid.NewGuid(),
        Symbol = "ES",
        Direction = SignalDirection.Short,
        SetupType = SetupType.SellersNotRewarded,
        LevelPrice = 6425.00m,
        LevelType = "CALL_WALL",
        LevelStrength = 9,
        EntryReference = 6425.00m,
        Invalidation = 6427.50m,
        Features = new EmptyFeatures(),
        AbsorptionScore = 8,
        LiquidityScore = 7,
        MarketContextScore = 5,
        FinalScore = 8.2,
        TimestampUtc = new DateTime(2026, 6, 28, 20, 30, 0, DateTimeKind.Utc)
    };

    [Fact]
    public async Task Dispatch_fans_formatted_text_to_every_sink()
    {
        var a = new RecordingSink();
        var b = new RecordingSink();
        var dispatcher = new AlertDispatcher(new AlertFormatter(), new IAlertSink[] { a, b },
            Serilog.Core.Logger.None);

        var ch = Channel.CreateBounded<AlertMessage>(8);
        await ch.Writer.WriteAsync(new AlertMessage(Sig()));
        ch.Writer.Complete();

        await dispatcher.RunAsync(ch.Reader, CancellationToken.None);

        a.Texts.Should().ContainSingle().Which.Should().EndWith("Manual confirmation required.");
        b.Texts.Should().ContainSingle();
    }

    [Fact]
    public async Task One_failing_sink_does_not_block_the_others()
    {
        var bad = new ThrowingSink();
        var good = new RecordingSink();
        var dispatcher = new AlertDispatcher(new AlertFormatter(), new IAlertSink[] { bad, good },
            Serilog.Core.Logger.None);

        var ch = Channel.CreateBounded<AlertMessage>(8);
        await ch.Writer.WriteAsync(new AlertMessage(Sig()));
        ch.Writer.Complete();

        await dispatcher.RunAsync(ch.Reader, CancellationToken.None);

        bad.Calls.Should().Be(1);
        good.Texts.Should().ContainSingle("a failing sink must not starve the others");
    }
}
