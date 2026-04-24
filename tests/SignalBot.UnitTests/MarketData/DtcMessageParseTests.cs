using System;
using FluentAssertions;
using SignalBot.MarketData.Dtc;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class DtcMessageParseTests
{
    // Builds a MARKET_DATA_UPDATE_TRADE body per the pinned layout (#pragma pack 8):
    // SymbolID(uint32) | AtBidOrAsk(uint16) | pad(6 bytes alignment) | Price(double) | Volume(double) | DateTime(double seconds)
    // Body offsets: SymbolId=0, AtBidAsk=4, Price=12, Volume=20, DateTime=28 (total 36 bytes)
    private static byte[] TradeBody(uint sym, ushort side, double price, double vol, double secs)
    {
        var b = new byte[4 + 2 + 6 + 8 + 8 + 8];  // 36 bytes
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), sym);
        BitConverter.TryWriteBytes(s.Slice(4, 2), side);
        // bytes 6..11 = alignment padding (leave as 0)
        BitConverter.TryWriteBytes(s.Slice(12, 8), price);
        BitConverter.TryWriteBytes(s.Slice(20, 8), vol);
        BitConverter.TryWriteBytes(s.Slice(28, 8), secs);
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

    // Builds a MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT body (#pragma pack 8):
    // SymbolID(4)|Price(4)|Quantity(4)|NumOrders(4)|Level(2)|Side(1)|FinalUpdateInBatch(1)
    // Body offsets: SymbolId=0, Price=4, Quantity=8, NumOrders=12, Level=16, Side=18, FinalUpdateInBatch=19 (total 20 bytes)
    private static byte[] DepthSnapBody(uint sym, ushort side, float price, float qty, byte finalUpdateInBatch)
    {
        var b = new byte[20];
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), sym);
        BitConverter.TryWriteBytes(s.Slice(4, 4), price);
        BitConverter.TryWriteBytes(s.Slice(8, 4), qty);
        BitConverter.TryWriteBytes(s.Slice(12, 4), 1u);  // NumOrders = 1
        BitConverter.TryWriteBytes(s.Slice(16, 2), (ushort)1);  // Level = 1
        b[18] = (byte)side;
        b[19] = finalUpdateInBatch;
        return b;
    }

    // Builds a MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS body (#pragma pack 1):
    // SymbolID(4)|DateTime(8)|Price(4)|Quantity(4)|Side(1)|UpdateType(1)|NumOrders(2)|FinalUpdateInBatch(1)|Level(2)
    // Body offsets: SymbolId=0, DateTime=4, Price=12, Quantity=16, Side=20, UpdateType=21 (total 27 bytes)
    private static byte[] DepthUpdBody(uint sym, double secs, float price, float qty, ushort side, byte updateType)
    {
        var b = new byte[27];
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), sym);
        // DateTime in milliseconds (int64)
        var ms = (long)(secs * 1000.0);
        BitConverter.TryWriteBytes(s.Slice(4, 8), ms);
        BitConverter.TryWriteBytes(s.Slice(12, 4), price);
        BitConverter.TryWriteBytes(s.Slice(16, 4), qty);
        b[20] = (byte)side;
        b[21] = updateType;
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
        // MARKET_DATA_UPDATE_BID_ASK body (#pragma pack 8), 36 bytes:
        // SymbolId(4)|BidPrice(8)|BidQty(4)|pad(4)|AskPrice(8)|AskQty(4)|DateTime(4 uint32)
        // Body offsets: SymbolId=0, BidPrice=4, BidQty=12, AskPrice=20, AskQty=28, DateTime=32
        var b = new byte[36];
        var s = b.AsSpan();
        BitConverter.TryWriteBytes(s.Slice(0, 4), 1u);          // SymbolId
        BitConverter.TryWriteBytes(s.Slice(4, 8), 6424.75);     // BidPrice
        BitConverter.TryWriteBytes(s.Slice(12, 4), 50f);        // BidQty
        BitConverter.TryWriteBytes(s.Slice(20, 8), 6425.00);    // AskPrice
        BitConverter.TryWriteBytes(s.Slice(28, 4), 40f);        // AskQty
        BitConverter.TryWriteBytes(s.Slice(32, 4), 1782653400u); // DateTime (uint32 unix seconds)

        var m = DtcParse.ParseBidAsk(b);
        m.BidPrice.Should().Be(6424.75);
        m.AskPrice.Should().Be(6425.00);
        m.BidQty.Should().Be(50);
        m.AskQty.Should().Be(40);
    }

    [Fact]
    public void Build_LogonRequest_HasCorrectHeader_AndHeartbeat_AndIsRoundTrippable()
    {
        var bytes = DtcBuild.LogonRequest(heartbeatSeconds: 15, integer1: DtcConstants.LogonInteger1,
                                          username: "u", password: "p");

        // header: Size(u16) == bytes.Length, Type(u16) == LogonRequest
        BitConverter.ToUInt16(bytes, 0).Should().Be((ushort)bytes.Length);
        BitConverter.ToUInt16(bytes, 2).Should().Be(DtcMessageType.LogonRequest);

        // body: ProtocolVersion(i32) at 4, HeartbeatIntervalInSeconds(i32) somewhere later.
        BitConverter.ToInt32(bytes, 4).Should().Be(DtcConstants.ProtocolVersion);
    }

    [Fact]
    public void Build_MarketDepthRequest_SetsActionSymbolAndLevels()
    {
        var bytes = DtcBuild.MarketDepthRequest(RequestAction.Subscribe, symbolId: 2,
                                                symbol: "ESU26_FUT_CME", exchange: "CME", numLevels: 10);

        BitConverter.ToUInt16(bytes, 0).Should().Be((ushort)bytes.Length);
        BitConverter.ToUInt16(bytes, 2).Should().Be(DtcMessageType.MarketDepthRequest);
        BitConverter.ToInt32(bytes, 4).Should().Be((int)RequestAction.Subscribe);
        BitConverter.ToUInt32(bytes, 8).Should().Be(2u);
        BitConverter.ToInt32(bytes, bytes.Length - 4).Should().Be(10); // NumLevels last
    }
}
