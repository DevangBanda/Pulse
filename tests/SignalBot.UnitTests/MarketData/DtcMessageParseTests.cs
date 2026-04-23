using System;
using FluentAssertions;
using SignalBot.MarketData.Dtc;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class DtcMessageParseTests
{
    // Builds a MARKET_DATA_UPDATE_TRADE body per the pinned layout:
    // SymbolID(uint32) | AtBidOrAsk(uint16) | pad(uint16) | Price(double) | Volume(double) | DateTime(double seconds)
    private static byte[] TradeBody(uint sym, ushort side, double price, double vol, double secs)
    {
        var b = new byte[4 + 2 + 2 + 8 + 8 + 8];
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), sym);
        BitConverter.TryWriteBytes(s.Slice(4, 2), side);
        // bytes 6..8 padding (struct alignment)
        BitConverter.TryWriteBytes(s.Slice(8, 8), price);
        BitConverter.TryWriteBytes(s.Slice(16, 8), vol);
        BitConverter.TryWriteBytes(s.Slice(24, 8), secs);
        return b;
    }

    [Fact]
    public void ParseTrade_ReadsAllFields_AtAsk_IsBuyerAggressor()
    {
        // 2026-06-28T13:30:00Z = 1782653400 unix seconds
        var body = TradeBody(sym: 1, side: (ushort)AtBidOrAsk.AtAsk, price: 6425.25, vol: 7, secs: 1782653400d);

        var t = DtcParse.ParseTrade(body);

        t.SymbolId.Should().Be(1u);
        t.Side.Should().Be(AtBidOrAsk.AtAsk);
        t.Price.Should().Be(6425.25);
        t.Volume.Should().Be(7);
        DtcParse.UnixToUtc(t.UnixSeconds).Should().Be(new DateTime(2026, 6, 28, 13, 30, 0, DateTimeKind.Utc));
    }

    private static byte[] DepthSnapBody(uint sym, ushort side, float price, float qty, byte finalUpdateInBatch)
    {
        var b = new byte[24];
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), sym);
        BitConverter.TryWriteBytes(s.Slice(8, 4), price);
        BitConverter.TryWriteBytes(s.Slice(12, 4), qty);
        BitConverter.TryWriteBytes(s.Slice(16, 4), 1u);  // NumOrders = 1
        BitConverter.TryWriteBytes(s.Slice(20, 2), (ushort)1);  // Level = 1
        b[22] = (byte)side;
        b[23] = finalUpdateInBatch;
        return b;
    }

    private static byte[] DepthUpdBody(uint sym, double secs, float price, float qty, ushort side, byte updateType)
    {
        var b = new byte[31];
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), sym);
        // DateTime in milliseconds
        var ms = (long)(secs * 1000.0);
        BitConverter.TryWriteBytes(s.Slice(4, 8), ms);
        BitConverter.TryWriteBytes(s.Slice(16, 4), price);
        BitConverter.TryWriteBytes(s.Slice(20, 4), qty);
        b[24] = (byte)side;
        b[25] = updateType;
        return b;
    }

    [Fact]
    public void ParseDepthSnapshot_ReadsSideQtyAndBatchFlags()
    {
        // FinalUpdateInBatch.BeginBatch = 3 for "first", True = 1 for "last"
        var body = DepthSnapBody(1, (ushort)DtcDepthSide.Bid, 6424.75f, 120f, (byte)FinalUpdateInBatch.BeginBatch);
        var m = DtcParse.ParseDepthSnapshot(body);

        m.SymbolId.Should().Be(1u);
        m.Side.Should().Be(DtcDepthSide.Bid);
        ((double)m.Price).Should().BeApproximately(6424.75, 0.001);
        ((double)m.Quantity).Should().BeApproximately(120, 0.001);
        m.IsFirstInBatch.Should().BeTrue();
        m.IsLastInBatch.Should().BeFalse();
    }

    [Fact]
    public void ParseDepthUpdate_ReadsUpdateTypeDelete()
    {
        var body = DepthUpdBody(1, 1782653400d, 6424.75f, 0f, (ushort)DtcDepthSide.Bid, (byte)DepthUpdateType.DeleteLevel);
        var m = DtcParse.ParseDepthUpdate(body);

        m.UpdateType.Should().Be(DepthUpdateType.DeleteLevel);
        m.Side.Should().Be(DtcDepthSide.Bid);
        ((double)m.Price).Should().BeApproximately(6424.75, 0.001);
    }

    [Fact]
    public void ParseBidAsk_ReadsBboPricesAndSizes()
    {
        var b = new byte[48];
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), 1u);
        BitConverter.TryWriteBytes(s.Slice(8, 8), 6424.75);
        BitConverter.TryWriteBytes(s.Slice(16, 4), 50f);
        BitConverter.TryWriteBytes(s.Slice(24, 8), 6425.00);
        BitConverter.TryWriteBytes(s.Slice(32, 4), 40f);
        BitConverter.TryWriteBytes(s.Slice(40, 8), 1782653400d);

        var m = DtcParse.ParseBidAsk(b);
        m.BidPrice.Should().Be(6424.75);
        m.AskPrice.Should().Be(6425.00);
        m.BidQty.Should().Be(50);
        m.AskQty.Should().Be(40);
    }
}
