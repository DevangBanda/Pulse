using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SignalBot.Core.Enums;
using SignalBot.Core.Time;
using SignalBot.Levels;
using Xunit;

namespace SignalBot.UnitTests;

public class ManualJsonLevelProviderTests
{
    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow { get; set; } = new DateTime(2026, 6, 28, 15, 0, 0, DateTimeKind.Utc);
    }

    private static string WriteTemp(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"levels-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, content);
        return path;
    }

    private static ManualJsonLevelProvider Provider(string path, IClock clock)
        => new(path, new LevelCache(clock), new LevelValidator(), clock,
               NullLogger<ManualJsonLevelProvider>.Instance);

    [Fact]
    public async Task LoadAsync_ValidFile_PopulatesCache()
    {
        var clock = new FixedClock();
        var path = WriteTemp("""
        {
          "date": "2026-06-28",
          "levels": [
            { "source_symbol": "SPX", "trade_symbol": "ES", "level": 6425.00,
              "type": "CALL_WALL", "bias": "RESISTANCE", "strength": 9, "notes": "gex" }
          ]
        }
        """);
        var p = Provider(path, clock);

        await p.LoadAsync(CancellationToken.None);

        var levels = await p.GetActiveLevelsAsync(CancellationToken.None);
        levels.Should().ContainSingle();
        levels[0].TradeSymbol.Should().Be("ES");
        levels[0].Bias.Should().Be(LevelBias.Resistance);
        levels[0].LevelPrice.Should().Be(6425.00m);
        File.Delete(path);
    }

    [Fact]
    public async Task LoadAsync_MissingFile_DoesNotThrow_AndCacheEmpty()
    {
        var clock = new FixedClock();
        var p = Provider(Path.Combine(Path.GetTempPath(), $"nope-{Guid.NewGuid():N}.json"), clock);

        var act = async () => await p.LoadAsync(CancellationToken.None);

        await act.Should().NotThrowAsync();
        (await p.GetActiveLevelsAsync(CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task LoadAsync_MalformedJson_DoesNotThrow_AndCacheEmpty()
    {
        var clock = new FixedClock();
        var path = WriteTemp("{ this is not json ");
        var p = Provider(path, clock);

        var act = async () => await p.LoadAsync(CancellationToken.None);

        await act.Should().NotThrowAsync();
        (await p.GetActiveLevelsAsync(CancellationToken.None)).Should().BeEmpty();
        File.Delete(path);
    }

    [Fact]
    public async Task LoadAsync_InvalidLevelRow_IsSkipped_ValidKept()
    {
        var clock = new FixedClock();
        var path = WriteTemp("""
        {
          "date": "2026-06-28",
          "levels": [
            { "source_symbol": "SPX", "trade_symbol": "ES", "level": 6425.00,
              "type": "CALL_WALL", "bias": "RESISTANCE", "strength": 9, "notes": "" },
            { "source_symbol": "SPX", "trade_symbol": "ES", "level": 6400.00,
              "type": "PUT_WALL", "bias": "SUPPORT", "strength": 99, "notes": "bad strength" }
          ]
        }
        """);
        var p = Provider(path, clock);

        await p.LoadAsync(CancellationToken.None);

        (await p.GetActiveLevelsAsync(CancellationToken.None)).Should().ContainSingle()
            .Which.LevelPrice.Should().Be(6425.00m);
        File.Delete(path);
    }
}
