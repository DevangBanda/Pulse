using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SignalBot.App;
using SignalBot.App.Web;
using SignalBot.Core.Channels;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using SignalBot.Levels;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.IntegrationTests;

public class FakeFeedPipelineTests
{
    private sealed class CapturingSignalRepo : ISignalRepository
    {
        public readonly List<TradingSignal> Inserted = new();
        public Task InsertAsync(TradingSignal s, CancellationToken ct) { Inserted.Add(s); return Task.CompletedTask; }
        public Task<IReadOnlyList<SignalRow>> QueryAsync(SignalFilter f, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<SignalRow>)new List<SignalRow>());
        public Task<SignalRow?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult<SignalRow?>(null);
    }

    [Fact]
    public async Task FakeFeed_ScriptedAbsorption_ProducesRepositoryRowAndWsFrame()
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

        var input = Channel.CreateUnbounded<MarketDataEvent>();
        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();
        long wsSeq = 0;

        var engine = new SignalEngine(
            new SignalBot.Signals.AbsorptionEngineStub(cache, clock, 0.25m, 12, 400),
            new SignalScorerStub(), clock,
            journal.Writer, alerts.Writer, ws.Writer,
            s => new SignalWsMessage(Interlocked.Increment(ref wsSeq), SignalDto.From(s)),
            0.25m, 7.5, 8);

        // Pump the scripted scenario into the input channel.
        await using var adapter = SignalBot.MarketData.FakeMarketDataAdapter.ScriptedBuyersNotRewarded("ES", 6425.00m);
        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);
        await foreach (var ev in adapter.Events.ReadAllAsync())
            input.Writer.TryWrite(ev);
        input.Writer.Complete();

        // Run the loop (drains input, completes) then the journal writer.
        await new ProcessingLoop(input.Reader, clock, engine).RunAsync(CancellationToken.None);
        journal.Writer.Complete();
        var repo = new CapturingSignalRepo();
        await new JournalWriter(journal.Reader, repo, NullLogger<JournalWriter>.Instance).RunAsync(CancellationToken.None);

        // Assert: a signal row was persisted and a signal ws frame was produced.
        repo.Inserted.Should().ContainSingle();
        repo.Inserted[0].Symbol.Should().Be("ES");
        repo.Inserted[0].Direction.Should().Be(SignalDirection.Short);
        repo.Inserted[0].FinalScore.Should().BeGreaterThanOrEqualTo(7.5);

        ws.Writer.Complete();
        var wsFrames = new List<WsMessage>();
        await foreach (var m in ws.Reader.ReadAllAsync())
            wsFrames.Add(m);
        wsFrames.Should().ContainSingle().Which.Should().BeOfType<SignalWsMessage>()
            .Which.Signal.Symbol.Should().Be("ES");
    }
}
