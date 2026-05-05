using System;
using System.Threading;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Journal;
using SignalBot.Levels;
using Xunit;

namespace SignalBot.IntegrationTests;

public sealed class LevelManagerTests : IDisposable
{
    private readonly TempDb _db = new();

    // FixedClock is declared in LevelRepositoryTests.cs (same namespace, internal).
    // We reuse it here; the clock value is after ValidFromUtc so active-filter works.
    private static readonly FixedClock Clock = new();

    private LevelManager NewManager(out LevelCache cache)
    {
        cache = new LevelCache(Clock);
        return new LevelManager(new LevelRepository(_db.Factory, Clock), cache, new LevelValidator());
    }

    [Fact]
    public async Task CreateAsync_persists_and_refreshes_cache()
    {
        var mgr = NewManager(out var cache);
        var errors = await mgr.CreateAsync(Valid(Guid.NewGuid()), CancellationToken.None);

        errors.Should().BeEmpty();
        // cache.All reflects what Replace() stored (all active rows from DB)
        cache.All.Should().ContainSingle();
        cache.All[0].TradeSymbol.Should().Be("ES");
    }

    [Fact]
    public async Task CreateAsync_invalid_returns_errors_and_does_not_touch_cache()
    {
        var mgr = NewManager(out var cache);
        var bad = Valid(Guid.NewGuid()) with { Strength = 99 }; // out of 1..10

        var errors = await mgr.CreateAsync(bad, CancellationToken.None);

        errors.Should().NotBeEmpty();
        cache.All.Should().BeEmpty();
        var persisted = await new LevelRepository(_db.Factory, Clock).ListAsync(null, false, CancellationToken.None);
        persisted.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAsync_removes_from_cache()
    {
        var mgr = NewManager(out var cache);
        var id = Guid.NewGuid();
        await mgr.CreateAsync(Valid(id), CancellationToken.None);
        cache.All.Should().ContainSingle();

        var found = await mgr.DeleteAsync(id, new DateTime(2026, 6, 28, 20, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        found.Should().BeTrue();
        cache.All.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_returns_not_found_error_for_unknown_id()
    {
        var mgr = NewManager(out _);
        var errors = await mgr.UpdateAsync(Valid(Guid.NewGuid()), CancellationToken.None);

        errors.Should().ContainSingle().Which.Should().Be("Not found");
    }

    [Fact]
    public async Task DeleteAsync_returns_false_for_unknown_id()
    {
        var mgr = NewManager(out _);
        var found = await mgr.DeleteAsync(Guid.NewGuid(), new DateTime(2026, 6, 28, 20, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        found.Should().BeFalse();
    }

    private static OptionsLevel Valid(Guid id) => new()
    {
        Id            = id,
        Source        = "manual",
        SourceSymbol  = "SPX",
        TradeSymbol   = "ES",
        LevelPrice    = 6425.00m,
        LevelType     = "CALL_WALL",
        Bias          = LevelBias.Resistance,
        Strength      = 9,
        Notes         = "",
        ValidFromUtc  = new DateTime(2026, 6, 28, 13, 30, 0, DateTimeKind.Utc),
        ValidUntilUtc = null
    };

    public void Dispose() => _db.Dispose();
}
