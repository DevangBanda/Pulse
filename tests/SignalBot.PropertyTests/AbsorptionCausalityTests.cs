using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using SignalBot.Absorption;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.MarketData;

namespace SignalBot.PropertyTests;

public sealed class AbsorptionCausalityTests
{
    private sealed class SeqClock : IClock { public DateTime UtcNow { get; set; } }

    private static readonly DateTime Base = new(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc);
    private const decimal Tick = 0.25m;
    private const decimal LevelPrice = 6400.00m;

    private static AbsorptionConfig Absorb() => new()
    {
        WindowMs = 5000, ContextWindowMs = 30000, MaxRewardTicks = 4,
        MinAggressiveVolume = new Dictionary<string, int> { ["ES"] = 500 },
        LargeTradeThreshold = new Dictionary<string, int> { ["ES"] = 50 }
    };
    private static LiquidityConfig Liq() => new() { MinLiquidityScore = 6.0 };
    private static InstrumentConfig Inst() => new() { Symbol = "ES", TickSize = Tick, MaxDistanceTicks = 8 };

    private static OptionsLevel Resistance() => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = LevelPrice,
        LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 8
    };

    // Build a deterministic absorption-prone stream of N buy trades into a persistent ask wall.
    private static List<MarketDataEvent> Stream(int n)
    {
        var evs = new List<MarketDataEvent>
        {
            new SnapshotEvent("ES", Base, Base, 0,
                new[] { new DepthLevel(6399.75m, 300) },
                new[] { new DepthLevel(6400.00m, 400), new DepthLevel(6400.25m, 400) })
        };
        long seq = 1;
        for (int k = 0; k < n; k++)
        {
            var t = Base.AddMilliseconds(100 * (k + 1));
            evs.Add(new Level2Event("ES", t, t, seq++, DepthSide.Ask, 6400.00m, 400, DepthAction.Update));
            evs.Add(new TradeEvent("ES", t, t, seq++, 6400.00m, 150, AggressorSide.Buy, 6399.75m, 6400.00m));
        }
        return evs;
    }

    private static (List<AbsorptionEvent> events, List<int> triggerIndex) RunCapture(List<MarketDataEvent> evs)
    {
        var book = new OrderBook(Tick, 10);
        var clock = new SeqClock();
        var engine = new AbsorptionEngine(book, clock, Absorb(), Liq(), Inst());
        engine.SetActiveLevel(Resistance());

        var emitted = new List<AbsorptionEvent>();
        var idx = new List<int>();
        for (int i = 0; i < evs.Count; i++)
        {
            clock.UtcNow = evs[i].FeedTimeUtc;            // clock-first
            var outp = engine.OnEvent(evs[i]);
            foreach (var e in outp) { emitted.Add(e); idx.Add(i); }
        }
        return (emitted, idx);
    }

    [Property]
    public void Decision_is_unchanged_by_future_events()
    {
        var nArb = Gen.Choose(6, 20).ToArbitrary();
        Prop.ForAll(nArb, n =>
        {
            var full = Stream(n);
            var (fullEvents, triggerIdx) = RunCapture(full);

            // For each emitted event, re-run on the prefix up to its trigger index; the
            // measurements computed at that instant must be identical (no future leakage).
            for (int j = 0; j < fullEvents.Count; j++)
            {
                var prefix = full.Take(triggerIdx[j] + 1).ToList();
                var (prefixEvents, _) = RunCapture(prefix);

                prefixEvents.Should().NotBeEmpty();
                var lastOnPrefix = prefixEvents[^1];
                var atFull = fullEvents[j];

                // Same decision instant.
                lastOnPrefix.FeedTimeUtc.Should().Be(atFull.FeedTimeUtc);
                // Same raw measurements -> the decision used only data <= decision instant.
                lastOnPrefix.AggBuyVolume5s.Should().Be(atFull.AggBuyVolume5s);
                lastOnPrefix.MaxFavorableMoveTicks.Should().Be(atFull.MaxFavorableMoveTicks);
                lastOnPrefix.MaxAdverseMoveTicks.Should().Be(atFull.MaxAdverseMoveTicks);
                lastOnPrefix.LiquidityScore.Should().Be(atFull.LiquidityScore);
                lastOnPrefix.BookImbalance.Should().Be(atFull.BookImbalance);
                lastOnPrefix.SetupType.Should().Be(atFull.SetupType);
            }
        }).QuickCheckThrowOnFailure();
    }
}
