using System;
using System.Threading;
using FluentAssertions;
using SignalBot.Journal;
using Xunit;

namespace SignalBot.IntegrationTests;

public sealed class SignalReadTests : IDisposable
{
    private readonly TempDb _db = new();

    [Fact]
    public async Task GetAsync_returns_the_inserted_signal()
    {
        var repo = new SignalRepository(_db.Factory);
        var id = Guid.NewGuid();
        await repo.InsertAsync(TestSignals.Make(id, "ES", finalScore: 8.4), CancellationToken.None);

        var row = await repo.GetAsync(id, CancellationToken.None);

        row.Should().NotBeNull();
        row!.Symbol.Should().Be("ES");
        row.Score.Should().Be(8.4);
    }

    [Fact]
    public async Task GetAsync_returns_null_for_unknown_id()
    {
        var repo = new SignalRepository(_db.Factory);
        var row = await repo.GetAsync(Guid.NewGuid(), CancellationToken.None);
        row.Should().BeNull();
    }

    public void Dispose() => _db.Dispose();
}
