using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.App;
using SignalBot.Core.Channels;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Levels;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.IntegrationTests;

public class ProcessingLoopTests
{
    private sealed record TestSignalWs(long Seq, TradingSignal Signal) : WsMessage(Seq);

    [Fact]
    public async Task RunAsync_AdvancesClockBeforeEngine_AndEmitsOnTrade()
    {
        var clock = new EventDrivenClock();
        var cache = new LevelCache(clock);
        cache.Replace(new List<OptionsLevel>
        {
            new()
            {
                Id = Guid.NewGuid(), Source = "manual", SourceSymbol = "SPX", TradeSymbol = "ES",
                LevelPrice = 6425.00m, LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 9,
                Notes = "", ValidFromUtc = new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), ValidUntilUtc = null,
            },
        });

        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();
        long seq = 0;
        var engine = new SignalEngine(
            new AbsorptionEngineStub(cache, clock, 0.25m, 12, 400), new SignalScorerStub(), clock,
            journal.Writer, alerts.Writer, ws.Writer,
            s => new TestSignalWs(Interlocked.Increment(ref seq), s),
            0.25m, 7.5, 8);

        var input = Channel.CreateUnbounded<MarketDataEvent>();
        var t0 = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
        input.Writer.TryWrite(new QuoteEvent("ES", t0, t0, 1, 6424.75m, 10, 6425.00m, 20));
        input.Writer.TryWrite(new TradeEvent("ES", t0.AddSeconds(1), t0.AddSeconds(1), 2, 6425.00m, 500, AggressorSide.Buy, 6424.75m, 6425.00m));
        input.Writer.Complete();

        var loop = new ProcessingLoop(input.Reader, clock, engine);
        await loop.RunAsync(CancellationToken.None);

        clock.UtcNow.Should().Be(t0.AddSeconds(1));   // advanced from the last event
        journal.Reader.TryRead(out var jm).Should().BeTrue();
        ((SignalJournalMsg)jm!).Signal.TimestampUtc.Should().Be(t0.AddSeconds(1));
    }
}
