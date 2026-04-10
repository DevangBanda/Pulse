using System;
using System.Collections.Generic;
using System.Threading.Channels;
using FluentAssertions;
using SignalBot.Core.Channels;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Levels;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests;

public class SignalEngineStubTests
{
    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow { get; set; } = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
    }

    // Minimal concrete WsMessage for the test (mirrors Task 10's SignalWsMessage shape).
    private sealed record TestSignalWs(long Seq, TradingSignal Signal) : WsMessage(Seq);

    private static SignalEngine Build(
        out Channel<JournalMsg> journal, out Channel<AlertMessage> alerts, out Channel<WsMessage> ws,
        out FixedClock clock)
    {
        clock = new FixedClock();
        var cache = new LevelCache(clock);
        cache.Replace(new List<OptionsLevel>
        {
            new()
            {
                Id = Guid.NewGuid(), Source = "manual", SourceSymbol = "SPX", TradeSymbol = "ES",
                LevelPrice = 6425.00m, LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 9,
                Notes = "", ValidFromUtc = DateTime.MinValue, ValidUntilUtc = null,
            }
        });
        journal = Channel.CreateUnbounded<JournalMsg>();
        alerts = Channel.CreateUnbounded<AlertMessage>();
        ws = Channel.CreateUnbounded<WsMessage>();

        var absorption = new AbsorptionEngineStub(cache, clock, 0.25m, 12, 400);
        long seq = 0;
        return new SignalEngine(
            absorption, new SignalScorerStub(), clock,
            journal.Writer, alerts.Writer, ws.Writer,
            s => new TestSignalWs(System.Threading.Interlocked.Increment(ref seq), s),
            tickSize: 0.25m, minFinalScore: 7.5, invalidationBufferTicks: 8);
    }

    [Fact]
    public void OnEvent_LargeBuyNearResistance_EmitsSignalToAllChannels()
    {
        var engine = Build(out var journal, out var alerts, out var ws, out var clock);
        var trade = new TradeEvent("ES", clock.UtcNow, clock.UtcNow, 5, 6425.00m, 500, AggressorSide.Buy, 6424.75m, 6425.00m);

        engine.OnEvent(trade);

        journal.Reader.TryRead(out var jm).Should().BeTrue();
        jm.Should().BeOfType<SignalJournalMsg>().Which.Signal.Direction.Should().Be(SignalDirection.Short);
        alerts.Reader.TryRead(out var am).Should().BeTrue();
        am!.Signal.FinalScore.Should().BeGreaterThanOrEqualTo(7.5);
        ws.Reader.TryRead(out var wm).Should().BeTrue();
        wm.Should().BeOfType<TestSignalWs>();
    }

    [Fact]
    public void OnEvent_SetsLogicDerivedFields_ForShortAtResistance()
    {
        var engine = Build(out var journal, out _, out _, out var clock);
        var trade = new TradeEvent("ES", clock.UtcNow, clock.UtcNow, 5, 6425.00m, 500, AggressorSide.Buy, 6424.75m, 6425.00m);

        engine.OnEvent(trade);

        journal.Reader.TryRead(out var jm);
        var s = ((SignalJournalMsg)jm!).Signal;
        s.Symbol.Should().Be("ES");
        s.SetupType.Should().Be(SetupType.BuyersNotRewarded);
        s.LevelPrice.Should().Be(6425.00m);
        s.LevelStrength.Should().Be(9);
        s.EntryReference.Should().Be(6425.00m);          // reference = level price (display only)
        s.Invalidation.Should().Be(6427.00m);            // short: level + 8 ticks * 0.25
        s.TimestampUtc.Should().Be(clock.UtcNow);        // event-time clock
        s.MarketContextScore.Should().Be(5.0);
    }

    [Fact]
    public void OnEvent_QuoteEvent_DoesNothing()
    {
        var engine = Build(out var journal, out var alerts, out var ws, out var clock);
        var quote = new QuoteEvent("ES", clock.UtcNow, clock.UtcNow, 1, 6424.75m, 10, 6425.00m, 20);

        engine.OnEvent(quote);

        journal.Reader.TryRead(out _).Should().BeFalse();
        alerts.Reader.TryRead(out _).Should().BeFalse();
        ws.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public void OnEvent_SmallTrade_DoesNotEmit()
    {
        var engine = Build(out var journal, out _, out _, out var clock);
        var trade = new TradeEvent("ES", clock.UtcNow, clock.UtcNow, 6, 6425.00m, 100, AggressorSide.Buy, 6424.75m, 6425.00m);

        engine.OnEvent(trade);

        journal.Reader.TryRead(out _).Should().BeFalse();
    }
}
