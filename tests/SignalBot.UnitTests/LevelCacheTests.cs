using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Levels;
using Xunit;

namespace SignalBot.UnitTests;

public class LevelCacheTests
{
    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow { get; set; }
    }

    private static OptionsLevel Lvl(string sym, DateTime from, DateTime? until) => new()
    {
        Id = Guid.NewGuid(),
        Source = "manual",
        SourceSymbol = "SPX",
        TradeSymbol = sym,
        LevelPrice = 6425.00m,
        LevelType = "CALL_WALL",
        Bias = LevelBias.Resistance,
        Strength = 9,
        Notes = "",
        ValidFromUtc = from,
        ValidUntilUtc = until,
    };

    [Fact]
    public void ActiveLevels_FiltersBySymbolAndNotExpired()
    {
        var clock = new FixedClock { UtcNow = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc) };
        var cache = new LevelCache(clock);
        var es = Lvl("ES", new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc),
                            new DateTime(2026, 6, 28, 20, 0, 0, DateTimeKind.Utc));
        var nq = Lvl("NQ", new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), null);
        var expired = Lvl("ES", new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc),
                                 new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc));

        cache.Replace(new List<OptionsLevel> { es, nq, expired });

        cache.ActiveLevelsFor("ES").Should().ContainSingle().Which.Should().Be(es);
    }

    [Fact]
    public void ActiveLevels_NotYetValid_IsExcluded()
    {
        var clock = new FixedClock { UtcNow = new DateTime(2026, 6, 28, 12, 0, 0, DateTimeKind.Utc) };
        var cache = new LevelCache(clock);
        var notYet = Lvl("ES", new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), null);

        cache.Replace(new List<OptionsLevel> { notYet });

        cache.ActiveLevelsFor("ES").Should().BeEmpty();
    }

    [Fact]
    public void Replace_IsAtomicSwap_AllReflectsLatest()
    {
        var clock = new FixedClock { UtcNow = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc) };
        var cache = new LevelCache(clock);
        cache.Replace(new List<OptionsLevel>
            { Lvl("ES", new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), null) });
        cache.Replace(new List<OptionsLevel>
            { Lvl("NQ", new DateTime(2026, 6, 28, 13, 0, 0, DateTimeKind.Utc), null) });

        cache.All.Should().ContainSingle().Which.TradeSymbol.Should().Be("NQ");
    }
}
