using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SignalBot.Core.Channels;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Journal;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.IntegrationTests;

public class JournalWriterTests
{
    private sealed class CapturingSignalRepo : ISignalRepository
    {
        public readonly List<TradingSignal> Inserted = new();
        public Task InsertAsync(TradingSignal s, CancellationToken ct) { Inserted.Add(s); return Task.CompletedTask; }
        public Task<IReadOnlyList<SignalRow>> QueryAsync(SignalFilter f, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<SignalRow>)new List<SignalRow>());
        public Task<SignalRow?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult<SignalRow?>(null);
    }

    private static TradingSignal Signal() => new()
    {
        Id = Guid.NewGuid(), Symbol = "ES", Direction = SignalDirection.Short,
        SetupType = SetupType.BuyersNotRewarded, LevelPrice = 6425.00m, LevelType = "CALL_WALL",
        LevelStrength = 9, LevelId = Guid.NewGuid(), EntryReference = 6425.00m, Invalidation = 6427.00m,
        Features = new ImmutableFeatureSet(new Dictionary<FeatureKey, double>()),
        AbsorptionScore = 8.0, LiquidityScore = 5.0, MarketContextScore = 5.0, FinalScore = 8.2,
        TimestampUtc = new DateTime(2026, 6, 28, 15, 0, 1, DateTimeKind.Utc),
    };

    [Fact]
    public async Task RunAsync_InsertsSignalJournalMsg_IntoRepository()
    {
        var repo = new CapturingSignalRepo();
        var channel = Channel.CreateUnbounded<JournalMsg>();
        channel.Writer.TryWrite(new SignalJournalMsg(Signal()));
        channel.Writer.Complete();

        var writer = new JournalWriter(channel.Reader, repo, NullLogger<JournalWriter>.Instance);
        await writer.RunAsync(CancellationToken.None);

        repo.Inserted.Should().ContainSingle().Which.Symbol.Should().Be("ES");
    }
}
