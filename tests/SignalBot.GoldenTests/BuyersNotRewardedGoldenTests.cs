using System;
using System.Collections.Generic;
using System.IO;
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
using SignalBot.Levels;
using SignalBot.MarketData;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.GoldenTests;

public class BuyersNotRewardedGoldenTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", "sessions", name);

    [Fact]
    public async Task BuyersNotRewardedSession_ProducesExactExpectedSignal()
    {
        // --- Arrange: clock, levels from the session's levels file, engine, channels.
        var clock = new EventDrivenClock();
        var cache = new LevelCache(clock);
        var validator = new LevelValidator();
        // Advance the clock so levels (ValidFromUtc = load time) are active during replay.
        clock.Advance(new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc));
        var provider = new ManualJsonLevelProvider(
            Fixture("buyers-not-rewarded.levels.json"), cache, validator, clock,
            NullLogger<ManualJsonLevelProvider>.Instance);
        await provider.LoadAsync(CancellationToken.None);

        var input = Channel.CreateUnbounded<MarketDataEvent>();
        var journal = Channel.CreateUnbounded<JournalMsg>();
        var alerts = Channel.CreateUnbounded<AlertMessage>();
        var ws = Channel.CreateUnbounded<WsMessage>();
        long wsSeq = 0;
        var engine = new SignalEngine(
            new AbsorptionEngineStub(cache, clock, 0.25m, 12, 400), new SignalScorerStub(), clock,
            journal.Writer, alerts.Writer, ws.Writer,
            s => new SignalWsMessage(Interlocked.Increment(ref wsSeq), SignalDto.From(s)),
            0.25m, 7.5, 8);

        // --- Act: replay the fixture session through the real ProcessingLoop.
        await using var adapter = FakeMarketDataAdapter.FromFixture(Fixture("buyers-not-rewarded.jsonl"));
        await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);
        await foreach (var ev in adapter.Events.ReadAllAsync())
            input.Writer.TryWrite(ev);
        input.Writer.Complete();
        await new ProcessingLoop(input.Reader, clock, engine).RunAsync(CancellationToken.None);

        // --- Assert: drain journal, compare logic-derived fields to the golden expectation.
        journal.Writer.Complete();
        var signals = new List<TradingSignal>();
        await foreach (var m in journal.Reader.ReadAllAsync())
            if (m is SignalJournalMsg sm) signals.Add(sm.Signal);

        // The stub fires once per large aggressive trade near the level (3 large buys
        // in the fixture, all ≥ 300; largeTradeSize gate = 400 → trades of 500 only).
        // Sizes: 300, 350, 500 → exactly one trade (500) clears the gate.
        signals.Should().ContainSingle();
        var s = signals[0];
        s.Symbol.Should().Be("ES");
        s.Direction.Should().Be(SignalDirection.Short);
        s.SetupType.Should().Be(SetupType.BuyersNotRewarded);
        s.LevelPrice.Should().Be(6425.00m);
        s.LevelType.Should().Be("CALL_WALL");
        s.LevelStrength.Should().Be(9);
        s.EntryReference.Should().Be(6425.00m);
        s.Invalidation.Should().Be(6427.00m);            // level + 8 ticks × 0.25
        s.AbsorptionScore.Should().Be(8.0);
        s.LiquidityScore.Should().Be(5.0);
        s.MarketContextScore.Should().Be(5.0);
        s.FinalScore.Should().Be(8.2);
        s.TimestampUtc.Should().Be(new DateTime(2026, 6, 28, 15, 0, 1, 500, DateTimeKind.Utc)); // 4th event time
        // Determinism guard: Id is random, NOT asserted; created_at_utc is wall-clock, not on TradingSignal.
        s.Features.Get(FeatureKey.AggBuyVolume5s).Should().Be(500);
        s.Features.Get(FeatureKey.DistanceToLevelTicks).Should().Be(0);
    }

    [Fact]
    public async Task BuyersNotRewardedSession_RunTwice_IsByteIdenticalOnLogicFields()
    {
        async Task<TradingSignal> RunOnce()
        {
            var clock = new EventDrivenClock();
            var cache = new LevelCache(clock);
            clock.Advance(new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc));
            var provider = new ManualJsonLevelProvider(
                Fixture("buyers-not-rewarded.levels.json"), cache, new LevelValidator(), clock,
                NullLogger<ManualJsonLevelProvider>.Instance);
            await provider.LoadAsync(CancellationToken.None);

            var input = Channel.CreateUnbounded<MarketDataEvent>();
            var journal = Channel.CreateUnbounded<JournalMsg>();
            var alerts = Channel.CreateUnbounded<AlertMessage>();
            var ws = Channel.CreateUnbounded<WsMessage>();
            long wsSeq = 0;
            var engine = new SignalEngine(
                new AbsorptionEngineStub(cache, clock, 0.25m, 12, 400), new SignalScorerStub(), clock,
                journal.Writer, alerts.Writer, ws.Writer,
                s => new SignalWsMessage(Interlocked.Increment(ref wsSeq), SignalDto.From(s)),
                0.25m, 7.5, 8);

            await using var adapter = FakeMarketDataAdapter.FromFixture(Fixture("buyers-not-rewarded.jsonl"));
            await adapter.StartAsync(new[] { "ES" }, CancellationToken.None);
            await foreach (var ev in adapter.Events.ReadAllAsync())
                input.Writer.TryWrite(ev);
            input.Writer.Complete();
            await new ProcessingLoop(input.Reader, clock, engine).RunAsync(CancellationToken.None);
            journal.Writer.Complete();

            await foreach (var m in journal.Reader.ReadAllAsync())
                if (m is SignalJournalMsg sm) return sm.Signal;
            throw new Xunit.Sdk.XunitException("no signal produced");
        }

        var a = await RunOnce();
        var b = await RunOnce();

        // Compare every logic-derived field; Id and LevelId (random per-run Guids) are excluded by design.
        (a with { Id = Guid.Empty, LevelId = null, Features = null! })
            .Should().Be(b with { Id = Guid.Empty, LevelId = null, Features = null! });
        a.Features.Get(FeatureKey.AggBuyVolume5s).Should().Be(b.Features.Get(FeatureKey.AggBuyVolume5s));
    }
}
