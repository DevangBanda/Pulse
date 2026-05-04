using System;
using System.Threading;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Journal;
using Xunit;

namespace SignalBot.IntegrationTests;

/// <summary>Fixed-time clock for integration tests — wall-clock independent.</summary>
internal sealed class FixedClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
}

public sealed class LevelRepositoryTests : IDisposable
{
    private readonly TempDb _db = new();
    private readonly FixedClock _clock = new();

    [Fact]
    public async Task Create_then_List_round_trips_the_level()
    {
        var repo = new LevelRepository(_db.Factory, _clock);
        var level = new OptionsLevel
        {
            Id           = Guid.NewGuid(),
            Source       = "manual",
            SourceSymbol = "SPX",
            TradeSymbol  = "ES",
            LevelPrice   = 6425.00m,
            LevelType    = "CALL_WALL",
            Bias         = LevelBias.Resistance,
            Strength     = 9,
            Notes        = "gex wall",
            ValidFromUtc  = new DateTime(2026, 6, 28, 13, 30, 0, DateTimeKind.Utc),
            ValidUntilUtc = null
        };

        var id = await repo.CreateAsync(level, CancellationToken.None);
        id.Should().Be(level.Id);

        var all = await repo.ListAsync("ES", activeOnly: true, CancellationToken.None);
        all.Should().ContainSingle();
        all[0].LevelPrice.Should().Be(6425.00m);
        all[0].Bias.Should().Be(LevelBias.Resistance);
        all[0].Strength.Should().Be(9);
        all[0].TradeSymbol.Should().Be("ES");
    }

    [Fact]
    public async Task Update_changes_persisted_fields()
    {
        var repo = new LevelRepository(_db.Factory, _clock);
        var id   = Guid.NewGuid();
        await repo.CreateAsync(NewLevel(id, 6400m, 5), CancellationToken.None);

        await repo.UpdateAsync(NewLevel(id, 6401.25m, 7), CancellationToken.None);

        var all = await repo.ListAsync("ES", activeOnly: true, CancellationToken.None);
        all.Should().ContainSingle();
        all[0].LevelPrice.Should().Be(6401.25m);
        all[0].Strength.Should().Be(7);
    }

    [Fact]
    public async Task SoftDelete_sets_valid_until_and_drops_from_active_list()
    {
        var repo = new LevelRepository(_db.Factory, _clock);
        var id   = Guid.NewGuid();
        await repo.CreateAsync(NewLevel(id, 6400m, 5), CancellationToken.None);

        var until = new DateTime(2026, 6, 28, 20, 0, 0, DateTimeKind.Utc);
        await repo.SoftDeleteAsync(id, until, CancellationToken.None);

        var active = await repo.ListAsync("ES", activeOnly: true, CancellationToken.None);
        active.Should().BeEmpty();

        var any = await repo.ListAsync("ES", activeOnly: false, CancellationToken.None);
        any.Should().ContainSingle();
        any[0].ValidUntilUtc.Should().Be(until);
    }

    private static OptionsLevel NewLevel(Guid id, decimal price, int strength) => new()
    {
        Id           = id,
        Source       = "manual",
        SourceSymbol = "SPX",
        TradeSymbol  = "ES",
        LevelPrice   = price,
        LevelType    = "GAMMA_SUPPORT",
        Bias         = LevelBias.Support,
        Strength     = strength,
        Notes        = "",
        ValidFromUtc  = new DateTime(2026, 6, 28, 13, 30, 0, DateTimeKind.Utc),
        ValidUntilUtc = null
    };

    public void Dispose() => _db.Dispose();
}
