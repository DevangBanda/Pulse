using System;
using System.Buffers.Binary;
using System.Text;

namespace SignalBot.MarketData.Dtc;

public readonly record struct LogonResponseMsg(LogonStatus Result, int HeartbeatIntervalSeconds, string ResultText);
public readonly record struct EncodingResponseMsg(MessageEncoding Encoding, int ProtocolVersion);
public readonly record struct TradeMsg(uint SymbolId, AtBidOrAsk Side, double Price, double Volume, double UnixSeconds);
public readonly record struct BidAskMsg(uint SymbolId, double BidPrice, double BidQty, double AskPrice, double AskQty, double UnixSeconds);
public readonly record struct DepthSnapshotMsg(uint SymbolId, DtcDepthSide Side, double Price, double Quantity, bool IsFirstInBatch, bool IsLastInBatch);
public readonly record struct DepthUpdateMsg(uint SymbolId, DepthUpdateType UpdateType, DtcDepthSide Side, double Price, double Quantity, double UnixSeconds);

/// <summary>
/// Parsers for the server->client DTC binary messages this adapter consumes.
/// All numeric fields are little-endian. Field offsets are pinned in
/// DtcLayout against the installed DTCProtocol.h.
/// </summary>
public static class DtcParse
{
    private static readonly DateTime UnixEpoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static DateTime UnixToUtc(double unixSeconds) =>
        UnixEpoch.AddSeconds(unixSeconds);

    // --- safe span readers (return default when field beyond body) ---
    private static ushort ReadU16At(ReadOnlySpan<byte> b, int off) =>
        off + 2 <= b.Length ? BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(off, 2)) : (ushort)0;
    private static uint ReadU32At(ReadOnlySpan<byte> b, int off) =>
        off + 4 <= b.Length ? BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(off, 4)) : 0u;
    private static int ReadI32At(ReadOnlySpan<byte> b, int off) =>
        off + 4 <= b.Length ? BinaryPrimitives.ReadInt32LittleEndian(b.Slice(off, 4)) : 0;
    private static double ReadF64At(ReadOnlySpan<byte> b, int off) =>
        off + 8 <= b.Length ? BinaryPrimitives.ReadDoubleLittleEndian(b.Slice(off, 8)) : 0d;
    private static float ReadF32At(ReadOnlySpan<byte> b, int off) =>
        off + 4 <= b.Length ? BinaryPrimitives.ReadSingleLittleEndian(b.Slice(off, 4)) : 0f;
    private static byte ReadU8At(ReadOnlySpan<byte> b, int off) =>
        off < b.Length ? b[off] : (byte)0;
    private static string ReadFixedString(ReadOnlySpan<byte> b, int off, int len)
    {
        if (off >= b.Length) return string.Empty;
        var avail = Math.Min(len, b.Length - off);
        var slice = b.Slice(off, avail);
        var nul = slice.IndexOf((byte)0);
        if (nul >= 0) slice = slice.Slice(0, nul);
        return Encoding.ASCII.GetString(slice);
    }

    // LOGON_RESPONSE: ProtocolVersion(i32) | Result(i32) | ResultText(char[96]) | ...
    // NOTE: ServerHeartbeatInterval field does NOT exist in DTC v8 (offset -1 sentinel).
    // Task 8 reads the client-requested interval directly from config.
    public static LogonResponseMsg ParseLogonResponse(ReadOnlySpan<byte> body)
    {
        var result = (LogonStatus)ReadI32At(body, DtcLayout.LogonResponseResult - 4);  // body offset = absolute - 4
        var resultText = ReadFixedString(body, DtcLayout.LogonResponseResultText - 4, 96);
        // LogonResponseHeartbeatOffset = -1 sentinel; field does not exist in this version.
        // Return 0; Task 8 uses the configured value instead.
        return new LogonResponseMsg(result, 0, resultText);
    }

    // ENCODING_RESPONSE: ProtocolVersion(i32) | Encoding(i32) | ProtocolType(char[4])
    public static EncodingResponseMsg ParseEncodingResponse(ReadOnlySpan<byte> body)
    {
        var version = ReadI32At(body, 0);
        var encoding = (MessageEncoding)ReadI32At(body, 4);
        return new EncodingResponseMsg(encoding, version);
    }

    // MARKET_DATA_UPDATE_TRADE: SymbolID(u32) | AtBidOrAsk(u16) | pad(u16) | Price(f64) | Volume(f64) | DateTime(f64 secs)
    public static TradeMsg ParseTrade(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var side = (AtBidOrAsk)ReadU16At(body, 4);
        var price = ReadF64At(body, 8);
        var vol = ReadF64At(body, 16);
        var secs = ReadF64At(body, 24);
        return new TradeMsg(sym, side, price, vol, secs);
    }

    // MARKET_DATA_UPDATE_BID_ASK: SymbolID(u32) | pad(u32) | BidPrice(f64) | BidQty(f32) | AskPrice(f64) | AskQty(f32) | DateTime(f64 secs)
    // Body offsets from DtcLayout (subtracting 4 for header): SymbolId=4, BidPrice=8, BidQty=16, AskPrice=24, AskQty=32, DateTime=40
    public static BidAskMsg ParseBidAsk(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var bidPrice = ReadF64At(body, 8);
        var bidQty = ReadF32At(body, 16);
        var askPrice = ReadF64At(body, 24);
        var askQty = ReadF32At(body, 32);
        var secs = ReadF64At(body, 40);
        return new BidAskMsg(sym, bidPrice, bidQty, askPrice, askQty, secs);
    }

    // MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT:
    // SymbolID(u32) | Price(f32) | Quantity(f32) | NumOrders(u32) | Level(u16) | Side(u8) | FinalUpdateInBatch(u8)
    // Body offsets: SymbolId=0, Price=8, Quantity=12, NumOrders=16, Level=20, Side=22, FinalUpdateInBatch=23
    // FinalUpdateInBatch encoding: BeginBatch(3)=first, True(1)=last, False(2)=middle
    public static DepthSnapshotMsg ParseDepthSnapshot(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var side = (DtcDepthSide)ReadU8At(body, 22);
        var price = ReadF32At(body, 8);
        var qty = ReadF32At(body, 12);
        var finalUpdateInBatch = (FinalUpdateInBatch)ReadU8At(body, 23);

        var isFirst = finalUpdateInBatch == FinalUpdateInBatch.BeginBatch;
        var isLast = finalUpdateInBatch == FinalUpdateInBatch.True;

        return new DepthSnapshotMsg(sym, side, price, qty, isFirst, isLast);
    }

    // MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS:
    // SymbolID(u32) | DateTime(i64 ms) | Price(f32) | Quantity(f32) | Side(u8) | UpdateType(u8) | NumOrders(u16) | FinalUpdateInBatch(u8) | Level(u16)
    // Body offsets: SymbolId=0, DateTime=4, Price=16, Quantity=20, Side=24, UpdateType=25, NumOrders=26, FinalUpdateInBatch=28, Level=29
    // DateTime is in milliseconds since UNIX epoch; convert to seconds for consistency
    public static DepthUpdateMsg ParseDepthUpdate(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var dateTimeMs = BinaryPrimitives.ReadInt64LittleEndian(
            body.Length >= 12 ? body.Slice(4, 8) : new byte[8]);
        var secs = dateTimeMs / 1000.0;
        var price = ReadF32At(body, 16);
        var qty = ReadF32At(body, 20);
        var side = (DtcDepthSide)ReadU8At(body, 24);
        var updateType = (DepthUpdateType)ReadU8At(body, 25);

        return new DepthUpdateMsg(sym, updateType, side, price, qty, secs);
    }
}
