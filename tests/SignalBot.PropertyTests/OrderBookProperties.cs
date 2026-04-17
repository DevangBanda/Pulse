using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;

namespace SignalBot.PropertyTests;

public sealed class OrderBookProperties
{
    private const decimal Tick = 0.25m;
    private const int Depth = 10;
    private const decimal Anchor = 6400.00m;

    public sealed record Op(bool IsBid, int TickOffset, int Size, bool Delete);

    /// <summary>Arbitrary Op[] — registered via [Property(Arbitrary = ...)].</summary>
    public static Arbitrary<Op[]> OpArb()
    {
        var op =
            from isBid in ArbMap.Default.GeneratorFor<bool>()
            from off in Gen.Choose(-40, 40)
            from size in Gen.Choose(0, 500)
            from del in Gen.Frequency(
                (1, Gen.Constant(true)),
                (6, Gen.Constant(false)))
            select new Op(isBid, off, size, del);
        return op.ListOf().Select(l => l.ToArray()).ToArbitrary();
    }

    private static OrderBook Build(Op[] ops)
    {
        var book = new OrderBook(Tick, Depth);
        foreach (var o in ops)
        {
            // Keep bids strictly below Anchor and asks strictly above to avoid a crossed feed.
            decimal price = o.IsBid
                ? Anchor - Tick * (1 + Math.Abs(o.TickOffset))
                : Anchor + Tick * (1 + Math.Abs(o.TickOffset));
            var side = o.IsBid ? DepthSide.Bid : DepthSide.Ask;
            var action = o.Delete ? DepthAction.Delete : DepthAction.Update;
            book.Apply(new Level2Event("ES", default, default, 0, side, price, o.Size, action));
        }
        return book;
    }

    [Property(Arbitrary = new[] { typeof(OrderBookProperties) })]
    public void Invariants_hold_for_any_op_sequence(Op[] ops)
    {
        var book = Build(ops);

        // Never crossed when both sides present.
        if (!book.BidsEmpty && !book.AsksEmpty)
            book.BestBid.price.Ticks.Should().BeLessThan(book.BestAsk.price.Ticks);

        // Depth cap honored.
        book.BidLevelCount.Should().BeLessThanOrEqualTo(Depth);
        book.AskLevelCount.Should().BeLessThanOrEqualTo(Depth);

        // Imbalance always in range for any center/window.
        var center = Px.FromPrice(Anchor, Tick);
        var imb = book.BookImbalance(center, 8);
        imb.Should().BeGreaterThanOrEqualTo(-1m);
        imb.Should().BeLessThanOrEqualTo(1m);
    }

    [Property(Arbitrary = new[] { typeof(OrderBookProperties) })]
    public void Snapshot_built_book_equals_incremental_built_book(Op[] ops)
    {
        // Build incrementally.
        var inc = Build(ops);

        // Snapshot the incremental book's final state, then rebuild from that snapshot.
        // Scan a range covering all possible generated prices:
        //   anchor tick = 6400/0.25 = 25600; TickOffset ranges ±40 → ±41 ticks from anchor.
        //   Add 20-tick margin on each side.
        int anchorTick = (int)(Anchor / Tick);
        var bids = new List<DepthLevel>();
        var asks = new List<DepthLevel>();
        for (int t = anchorTick - 62; t <= anchorTick + 62; t++)
        {
            int bd = inc.BidDepthNear(new Px(t), 0);   // size exactly at tick t on bid side
            if (bd > 0) bids.Add(new DepthLevel(new Px(t).ToPrice(Tick), bd));
            int ad = inc.AskDepthNear(new Px(t), 0);   // size exactly at tick t on ask side
            if (ad > 0) asks.Add(new DepthLevel(new Px(t).ToPrice(Tick), ad));
        }
        var snap = new SnapshotEvent("ES", default, default, 0, bids, asks);

        var rebuilt = new OrderBook(Tick, Depth);
        rebuilt.ApplySnapshot(snap);

        rebuilt.BestBid.Should().Be(inc.BestBid);
        rebuilt.BestAsk.Should().Be(inc.BestAsk);
        rebuilt.BidLevelCount.Should().Be(inc.BidLevelCount);
        rebuilt.AskLevelCount.Should().Be(inc.AskLevelCount);
    }
}
