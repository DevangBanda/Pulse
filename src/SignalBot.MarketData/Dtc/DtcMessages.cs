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
    private static long ReadI64At(ReadOnlySpan<byte> b, int off) =>
        off + 8 <= b.Length ? BinaryPrimitives.ReadInt64LittleEndian(b.Slice(off, 8)) : 0L;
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

    // MARKET_DATA_UPDATE_TRADE (#pragma pack 8):
    // Size(2)|Type(2)|SymbolID(4)|AtBidOrAsk(2)|pad(6 alignment)|Price(8)|Volume(8)|DateTime(8)
    // Absolute offsets (DtcLayout): SymbolId=4, AtBidAsk=8, Price=16, Volume=24, DateTime=32, Total=40
    // Body offsets (absolute - 4):  SymbolId=0, AtBidAsk=4, Price=12, Volume=20, DateTime=28
    public static TradeMsg ParseTrade(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var side = (AtBidOrAsk)ReadU16At(body, 4);
        var price = ReadF64At(body, 12);
        var vol = ReadF64At(body, 20);
        var secs = ReadF64At(body, 28);
        return new TradeMsg(sym, side, price, vol, secs);
    }

    // MARKET_DATA_UPDATE_BID_ASK (#pragma pack 8):
    // Size(2)|Type(2)|SymbolID(4)|BidPrice(8)|BidQty(4)|pad(4 alignment)|AskPrice(8)|AskQty(4)|DateTime(4 uint32)
    // Absolute offsets (DtcLayout): SymbolId=4, BidPrice=8, BidQty=16, AskPrice=24, AskQty=32, DateTime=36, Total=40
    // Body offsets (absolute - 4):  SymbolId=0, BidPrice=4, BidQty=12, AskPrice=20, AskQty=28, DateTime=32
    // DateTime is t_DateTime4Byte (uint32 UNIX seconds); stored as double in BidAskMsg for API consistency.
    public static BidAskMsg ParseBidAsk(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var bidPrice = ReadF64At(body, 4);
        var bidQty = ReadF32At(body, 12);
        var askPrice = ReadF64At(body, 20);
        var askQty = ReadF32At(body, 28);
        var secs = (double)ReadU32At(body, 32);
        return new BidAskMsg(sym, bidPrice, bidQty, askPrice, askQty, secs);
    }

    // MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT (#pragma pack 8):
    // Size(2)|Type(2)|SymbolID(4)|Price(4)|Quantity(4)|NumOrders(4)|Level(2)|Side(1)|FinalUpdateInBatch(1)
    // Absolute offsets (DtcLayout): SymbolId=4, Price=8, Quantity=12, NumOrders=16, Level=20, Side=22, FinalUpdateInBatch=23, Total=24
    // Body offsets (absolute - 4):  SymbolId=0, Price=4, Quantity=8, NumOrders=12, Level=16, Side=18, FinalUpdateInBatch=19
    // FinalUpdateInBatch encoding: BeginBatch(3)=first, True(1)=last, False(2)=middle
    public static DepthSnapshotMsg ParseDepthSnapshot(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var side = (DtcDepthSide)ReadU8At(body, 18);
        var price = ReadF32At(body, 4);
        var qty = ReadF32At(body, 8);
        var finalUpdateInBatch = (FinalUpdateInBatch)ReadU8At(body, 19);

        var isFirst = finalUpdateInBatch == FinalUpdateInBatch.BeginBatch;
        var isLast = finalUpdateInBatch == FinalUpdateInBatch.True;

        return new DepthSnapshotMsg(sym, side, price, qty, isFirst, isLast);
    }

    // MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS (#pragma pack 1):
    // Size(2)|Type(2)|SymbolID(4)|DateTime(8)|Price(4)|Quantity(4)|Side(1)|UpdateType(1)|NumOrders(2)|FinalUpdateInBatch(1)|Level(2)
    // Absolute offsets (DtcLayout): SymbolId=4, DateTime=8, Price=16, Quantity=20, Side=24, UpdateType=25, Total=31
    // Body offsets (absolute - 4):  SymbolId=0, DateTime=4, Price=12, Quantity=16, Side=20, UpdateType=21
    // DateTime is int64 milliseconds since UNIX epoch; converted to double seconds for consistency
    public static DepthUpdateMsg ParseDepthUpdate(ReadOnlySpan<byte> body)
    {
        var sym = ReadU32At(body, 0);
        var dateTimeMs = ReadI64At(body, 4);
        var secs = dateTimeMs / 1000.0;
        var price = ReadF32At(body, 12);
        var qty = ReadF32At(body, 16);
        var side = (DtcDepthSide)ReadU8At(body, 20);
        var updateType = (DepthUpdateType)ReadU8At(body, 21);

        return new DepthUpdateMsg(sym, updateType, side, price, qty, secs);
    }
}

/// <summary>
/// Encoders for the client->server messages this adapter sends. MARKET DATA ONLY:
/// encoding/logon/heartbeat/logoff + market-data/-depth subscribe. There are NO
/// order, cancel, position, or account messages here (ADR-0006).
/// </summary>
public static class DtcBuild
{
    private static byte[] Header(int totalSize, ushort type)
    {
        var buf = new byte[totalSize];
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0, 2), (ushort)totalSize);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(2, 2), type);
        return buf;
    }

    private static void WriteFixedString(Span<byte> dst, string value)
    {
        dst.Clear();
        var n = Math.Min(value.Length, dst.Length - 1); // leave room for NUL
        Encoding.ASCII.GetBytes(value.AsSpan(0, n), dst.Slice(0, n));
    }

    // ENCODING_REQUEST: ProtocolVersion(i32) | Encoding(i32) | ProtocolType(char[4])
    public static byte[] EncodingRequest(MessageEncoding encoding)
    {
        var buf = Header(4 + 4 + 4 + 4, DtcMessageType.EncodingRequest);
        var s = buf.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(4, 4), DtcConstants.ProtocolVersion);
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(8, 4), (int)encoding);
        WriteFixedString(s.Slice(12, 4), "DTC");
        return buf;
    }

    // LOGON_REQUEST: ProtocolVersion(i32) | Username(char[32]) | Password(char[32]) |
    //   GeneralTextData(char[64]) | Integer_1(i32) | Integer_2(i32) |
    //   HeartbeatIntervalInSeconds(i32) | ... (trailing fields left zero)
    public static byte[] LogonRequest(int heartbeatSeconds, int integer1, string username, string password)
    {
        const int size = 4 + 4 + 32 + 32 + 64 + 4 + 4 + 4; // 148, trailing optional fields omitted (server uses defaults)
        var buf = Header(size, DtcMessageType.LogonRequest);
        var s = buf.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(4, 4), DtcConstants.ProtocolVersion);
        WriteFixedString(s.Slice(8, 32), username);
        WriteFixedString(s.Slice(40, 32), password);
        WriteFixedString(s.Slice(72, 64), string.Empty);            // GeneralTextData
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(136, 4), integer1);
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(140, 4), 0); // Integer_2
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(144, 4), heartbeatSeconds);
        return buf;
    }

    public static byte[] Heartbeat()
    {
        // NumDroppedMessages(u32) | CurrentDateTime(i64) — both left zero is valid.
        return Header(4 + 4 + 8, DtcMessageType.Heartbeat);
    }

    public static byte[] Logoff(string reason)
    {
        // Reason(char[96]) | DoNotReconnect(u8)
        var buf = Header(4 + 96 + 1, DtcMessageType.Logoff);
        WriteFixedString(buf.AsSpan(4, 96), reason);
        return buf;
    }

    // MARKET_DATA_REQUEST: RequestAction(i32) | SymbolID(u32) | Symbol(char[64]) | Exchange(char[16])
    public static byte[] MarketDataRequest(RequestAction action, uint symbolId, string symbol, string exchange)
    {
        var buf = Header(4 + 4 + 4 + 64 + 16, DtcMessageType.MarketDataRequest);
        var s = buf.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(4, 4), (int)action);
        BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(8, 4), symbolId);
        WriteFixedString(s.Slice(12, 64), symbol);
        WriteFixedString(s.Slice(76, 16), exchange);
        return buf;
    }

    // MARKET_DEPTH_REQUEST: RequestAction(i32) | SymbolID(u32) | Symbol(char[64]) | Exchange(char[16]) | NumLevels(i32)
    public static byte[] MarketDepthRequest(RequestAction action, uint symbolId, string symbol, string exchange, int numLevels)
    {
        var buf = Header(4 + 4 + 4 + 64 + 16 + 4, DtcMessageType.MarketDepthRequest);
        var s = buf.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(4, 4), (int)action);
        BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(8, 4), symbolId);
        WriteFixedString(s.Slice(12, 64), symbol);
        WriteFixedString(s.Slice(76, 16), exchange);
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(92, 4), numLevels);
        return buf;
    }
}
