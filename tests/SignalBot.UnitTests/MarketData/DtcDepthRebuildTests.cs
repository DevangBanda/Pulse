using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.Core.Enums;        // DepthSide, DepthAction
using SignalBot.Core.Models;       // SnapshotEvent, Level2Event, DepthLevel, Px
using SignalBot.MarketData;        // OrderBook (0.3)
using SignalBot.MarketData.Dtc;    // DtcDepthAssembler, DepthSnapshotMsg, DepthUpdateMsg, DtcDepthSide, DepthUpdateType
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class DtcDepthRebuildTests
{
    private static readonly DateTime Ft = new(2026, 6, 28, 13, 30, 0, DateTimeKind.Utc);

    private static DepthSnapshotMsg Snap(DtcDepthSide side, double price, double qty, bool first, bool last) =>
        new(SymbolId: 1, Side: side, Price: price, Quantity: qty, IsFirstInBatch: first, IsLastInBatch: last);

    private static DepthUpdateMsg Upd(DepthUpdateType t, DtcDepthSide side, double price, double qty) =>
        new(SymbolId: 1, UpdateType: t, Side: side, Price: price, Quantity: qty, UnixSeconds: 0d);

    [Fact]
    public void Snapshot_Batch_Builds_Book_Then_Incrementals_Mutate_It()
    {
        var asm = new DtcDepthAssembler(symbol: "ES", depthLevels: 10);
        var book = new OrderBook(tickSize: 0.25m, depthLevels: 10);

        // --- snapshot batch: 2 bids, 2 asks; only the last entry yields a SnapshotEvent ---
        asm.OfferSnapshotLevel(Snap(DtcDepthSide.Bid, 6424.75, 50, first: true, last: false), Ft, Ft, 1).Should().BeNull();
        asm.OfferSnapshotLevel(Snap(DtcDepthSide.Bid, 6424.50, 80, false, false), Ft, Ft, 2).Should().BeNull();
        asm.OfferSnapshotLevel(Snap(DtcDepthSide.Ask, 6425.00, 40, false, false), Ft, Ft, 3).Should().BeNull();
        var snap = asm.OfferSnapshotLevel(Snap(DtcDepthSide.Ask, 6425.25, 30, false, last: true), Ft, Ft, 4);

        snap.Should().NotBeNull();
        book.ApplySnapshot(snap!);

        book.BestBid.price.Should().Be(Px.FromPrice(6424.75m, 0.25m));
        book.BestBid.size.Should().Be(50);
        book.BestAsk.price.Should().Be(Px.FromPrice(6425.00m, 0.25m));
        book.BestAsk.size.Should().Be(40);

        // --- incrementals: update best bid size, then delete best ask ---
        book.Apply(asm.MapIncremental(Upd(DepthUpdateType.InsertUpdateLevel, DtcDepthSide.Bid, 6424.75, 70), Ft, Ft, 5));
        book.Apply(asm.MapIncremental(Upd(DepthUpdateType.DeleteLevel, DtcDepthSide.Ask, 6425.00, 0), Ft, Ft, 6));

        book.BestBid.size.Should().Be(70);
        book.BestAsk.price.Should().Be(Px.FromPrice(6425.25m, 0.25m)); // 6425.00 removed
        book.BestAsk.size.Should().Be(30);
    }

    [Fact]
    public void Incremental_ZeroQuantity_MapsTo_Delete()
    {
        var asm = new DtcDepthAssembler("ES", 10);
        var ev = asm.MapIncremental(Upd(DepthUpdateType.InsertUpdateLevel, DtcDepthSide.Bid, 6424.75, 0), Ft, Ft, 1);
        ev.Action.Should().Be(DepthAction.Delete);
        ev.Side.Should().Be(DepthSide.Bid);
    }
}
