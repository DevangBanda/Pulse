using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using SignalBot.Absorption;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.PropertyTests;

public sealed class RollingTradeWindowProperties
{
    private static readonly DateTime Base = new(2026, 6, 28, 14, 30, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

    // (deltaSeconds since previous event >= 0, size >= 0, aggressor 0=Buy 1=Sell 2=Unknown)
    public sealed record Tick(int DeltaMs, int Size, int AggrCode);

    public static Arbitrary<Tick[]> Ticks()
    {
        var t =
            from d in Gen.Choose(0, 4000)
            from s in Gen.Choose(0, 300)
            from a in Gen.Choose(0, 2)
            select new Tick(d, s, a);
        return Gen.ListOf(t).Select(l => l.ToArray()).ToArbitrary();
    }

    private static AggressorSide Side(int code) => code switch
    {
        0 => AggressorSide.Buy,
        1 => AggressorSide.Sell,
        _ => AggressorSide.Unknown
    };

    [Property(Arbitrary = new[] { typeof(RollingTradeWindowProperties) })]
    public Property Incremental_totals_equal_brute_force_recompute()
    {
        return Prop.ForAll(Ticks(), ticks =>
        {
            var w = new RollingTradeWindow(Window);
            var retained = new LinkedList<TradeEvent>();
            DateTime now = Base;
            long seq = 0;

            foreach (var tk in ticks)
            {
                now = now.AddMilliseconds(tk.DeltaMs);
                var ev = new TradeEvent("ES", now, now, seq++, 6400m, tk.Size, Side(tk.AggrCode), 0m, 0m);

                w.Add(ev, now);

                // Brute-force model: append, then drop anything strictly older than the window.
                retained.AddLast(ev);
                while (retained.First is not null && now - retained.First.Value.FeedTimeUtc > Window)
                    retained.RemoveFirst();

                long expBuy = retained.Where(e => e.Aggressor == AggressorSide.Buy).Sum(e => (long)e.Size);
                long expSell = retained.Where(e => e.Aggressor == AggressorSide.Sell).Sum(e => (long)e.Size);

                w.AggBuyVolume.Should().Be(expBuy);
                w.AggSellVolume.Should().Be(expSell);
                w.Count.Should().Be(retained.Count);
                w.LargeBuyCount(50).Should().Be(retained.Count(e => e.Aggressor == AggressorSide.Buy && e.Size >= 50));
            }
        });
    }

    [Property(Arbitrary = new[] { typeof(RollingTradeWindowProperties) })]
    public Property Expiry_is_driven_by_now_not_wall_clock()
    {
        return Prop.ForAll(Ticks(), ticks =>
        {
            // Add all trades at the same event time, then advance `now` far past the window
            // with a single zero-size Unknown "tick" — everything must expire.
            var w = new RollingTradeWindow(Window);
            long seq = 0;
            foreach (var tk in ticks)
                w.Add(new TradeEvent("ES", Base, Base, seq++, 6400m, tk.Size, Side(tk.AggrCode), 0m, 0m), Base);

            var future = Base.Add(Window).AddSeconds(1);
            w.Add(new TradeEvent("ES", future, future, seq++, 6400m, 0, AggressorSide.Unknown, 0m, 0m), future);

            // Only the final (future) trade can remain; it is size 0 / Unknown.
            w.AggBuyVolume.Should().Be(0);
            w.AggSellVolume.Should().Be(0);
            w.Count.Should().Be(1);
        });
    }
}
