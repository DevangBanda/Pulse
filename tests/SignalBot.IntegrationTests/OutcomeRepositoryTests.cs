using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.Journal;
using Xunit;

namespace SignalBot.IntegrationTests;

public sealed class OutcomeRepositoryTests : IDisposable
{
    private readonly TempDb _db = new();

    private async Task<Guid> SeedSignalAsync()
    {
        var signals = new SignalRepository(_db.Factory);
        var id = Guid.NewGuid();
        await signals.InsertAsync(TestSignals.Make(id), CancellationToken.None);
        return id;
    }

    [Fact]
    public async Task Upsert_inserts_then_updates_same_row_1to1()
    {
        var signalId = await SeedSignalAsync();
        var repo = new OutcomeRepository(_db.Factory);

        await repo.UpsertAsync(new SignalBot.Core.Models.SignalOutcome
        {
            Id           = Guid.NewGuid(),
            SignalId     = signalId,
            WasTaken     = true,
            Result       = "WIN",
            UserGrade    = "A",
            UserNotes    = "clean",
            CreatedAtUtc = new DateTime(2026, 6, 28, 21, 0, 0, DateTimeKind.Utc),
            UpdatedAtUtc = null
        }, CancellationToken.None);

        // Second upsert with a DIFFERENT id but the same signalId must update, not duplicate.
        await repo.UpsertAsync(new SignalBot.Core.Models.SignalOutcome
        {
            Id           = Guid.NewGuid(),
            SignalId     = signalId,
            WasTaken     = true,
            Result       = "LOSS",
            UserGrade    = "C",
            UserNotes    = "revised",
            CreatedAtUtc = new DateTime(2026, 6, 28, 21, 0, 0, DateTimeKind.Utc),
            UpdatedAtUtc = new DateTime(2026, 6, 28, 21, 5, 0, DateTimeKind.Utc)
        }, CancellationToken.None);

        var reader = new SnapshotReadRepository(_db.Factory);
        var count = await reader.CountOutcomesForSignalAsync(signalId, CancellationToken.None);
        count.Should().Be(1);

        var outcome = await reader.GetOutcomeAsync(signalId, CancellationToken.None);
        outcome!.Result.Should().Be("LOSS");
        outcome.UserGrade.Should().Be("C");
    }

    public void Dispose() => _db.Dispose();
}
