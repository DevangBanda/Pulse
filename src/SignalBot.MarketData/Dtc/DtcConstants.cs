namespace SignalBot.MarketData.Dtc;

/// <summary>
/// Fixed DTC binary-protocol constants pinned during Milestone 0.4 against
/// Sierra Chart v2807 DTCProtocol.h. The 4-byte header is
/// [uint16 Size][uint16 Type], little-endian. Size includes the header bytes.
/// </summary>
/// <remarks>
/// Source of truth: C:/SierraChart/DTC/DTCProtocol.h, CURRENT_VERSION = 8.
/// All byte offsets verified by manual struct layout calculation (see docs/01 Appendix A).
/// </remarks>
public static class DtcConstants
{
    /// <summary>Bytes in the standard DTC binary message header: Size(2) + Type(2).</summary>
    public const int HeaderSize = 4;

    /// <summary>
    /// DTC protocol version this client advertises in LOGON_REQUEST.ProtocolVersion
    /// and ENCODING_REQUEST.ProtocolVersion. Pinned from DTCProtocol.h CURRENT_VERSION.
    /// </summary>
    public const int ProtocolVersion = 8;

    /// <summary>
    /// Default DTC server port for Sierra Chart DTC Protocol Server.
    /// Configurable in Global Settings >> Sierra Chart Server Settings.
    /// </summary>
    public const int DefaultPort = 11099;

    /// <summary>
    /// Heartbeat interval this client requests in LOGON_REQUEST.HeartbeatIntervalInSeconds.
    /// SC docs recommend 10s; actual server cadence may be 1s regardless.
    /// </summary>
    public const int RequestedHeartbeatSeconds = 10;

    /// <summary>
    /// Stale-data disconnect threshold: if no inbound message received within this
    /// many seconds, treat the connection as dead. Set to 2x requested heartbeat.
    /// </summary>
    public const int HeartbeatTimeoutSeconds = RequestedHeartbeatSeconds * 2;

    /// <summary>Maximum depth levels to track per side. SC delivers up to 10 for CME futures.</summary>
    public const int MaxDepthLevels = 10;

    // -------------------------------------------------------------------------
    // LOGON_REQUEST.Integer_1 bit flags (Sierra Chart DTC server doc, verified
    // in docs at dtc-sc-server source).
    // OR these together to opt into compact float depth/trade messages.
    // -------------------------------------------------------------------------

    /// <summary>Integer_1 flag: request unbundled/aggregated trade messages (bit 0x4).</summary>
    public const int LogonFlagUnbundledTrades              = 0x4;

    /// <summary>
    /// Integer_1 flag: request MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS
    /// (type 140) for incremental depth updates instead of the double-precision variant.
    /// </summary>
    public const int LogonFlagDepthUpdateFloatWithMs       = 0x80;

    /// <summary>
    /// Integer_1 flag: request MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT (type 145)
    /// for the initial depth snapshot batch instead of the double-precision variant.
    /// </summary>
    public const int LogonFlagDepthSnapshotLevelFloat      = 0x800;

    /// <summary>
    /// Integer_1 flag: request MARKET_DATA_UPDATE_TRADE_WITH_UNBUNDLED_INDICATOR_2
    /// (type 146) which carries AtBidOrAsk + microsecond timestamp + unbundled indicator.
    /// Without this flag, the server sends MARKET_DATA_UPDATE_TRADE (type 107).
    /// </summary>
    public const int LogonFlagTradeWithUnbundledIndicator2 = 0x80000;

    /// <summary>
    /// Integer_1 flag: request MARKET_DATA_UPDATE_BID_ASK_FLOAT_WITH_MICROSECONDS
    /// (type 144) for BBO updates with microsecond precision.
    /// </summary>
    public const int LogonFlagBidAskFloatWithMicroseconds  = 0x100000;

    /// <summary>
    /// Combined Integer_1 flag set sent at logon for this adapter.
    /// Enables: float depth snapshot (145), float depth incrementals (140),
    /// unbundled trade with side flag (146).
    /// </summary>
    public const int LogonInteger1 =
        LogonFlagDepthSnapshotLevelFloat |
        LogonFlagDepthUpdateFloatWithMs  |
        LogonFlagTradeWithUnbundledIndicator2;
}

/// <summary>
/// Byte offsets within DTC binary structs, verified against Sierra Chart v2807
/// DTCProtocol.h field layout. Used by Task 4 (parser unit tests against synthetic
/// byte buffers). All offsets are from the start of the struct (byte 0 = first byte
/// of the Size field).
///
/// Pack alignment: most structs use #pragma pack(8); the two compact float structs
/// (MarketDepthUpdateLevelFloatWithMilliseconds and
/// MarketDataUpdateTradeWithUnbundledIndicator2) use #pragma pack(1).
/// </summary>
public static class DtcLayout
{
    // ---- s_LogonResponse (#pragma pack 8) ----
    // Fields: Size(2), Type(2), ProtocolVersion(4), Result(4),
    //         ResultText[96], ReconnectAddress[64], Integer_1(4),
    //         ServerName[60], ...flags...
    // NOTE: s_LogonResponse has no ServerHeartbeatInterval field in this version
    //       of DTC. The server echoes the requested heartbeat via its own cadence.
    public const int LogonResponseSize            = 0;    // uint16
    public const int LogonResponseType            = 2;    // uint16
    public const int LogonResponseProtocolVersion = 4;    // int32
    public const int LogonResponseResult          = 8;    // int32 (LogonStatusEnum)
    public const int LogonResponseResultText      = 12;   // char[96]
    public const int LogonResponseReconnectAddr   = 108;  // char[64]
    public const int LogonResponseInteger1        = 172;  // int32
    public const int LogonResponseServerName      = 176;  // char[60]

    // Alias used by the Task brief ("LogonResponseHeartbeatOffset"):
    // There is NO heartbeat field in s_LogonResponse — the value 172 is Integer_1.
    // Task 8 reads the client-requested interval (LOGON_REQUEST.HeartbeatIntervalInSeconds)
    // and does not need to parse it from the response.
    public const int LogonResponseHeartbeatOffset = -1;  // sentinel: field does not exist in this version

    // ---- s_MarketDataUpdateTrade (#pragma pack 8) ----
    // Fields: Size(2), Type(2), SymbolID(4), AtBidOrAsk(2[pad to 8]), Price(8), Volume(8), DateTime(8)
    public const int TradeSize      = 0;    // uint16
    public const int TradeType      = 2;    // uint16
    public const int TradeSymbolId  = 4;    // uint32
    public const int TradeAtBidAsk  = 8;    // uint16 (AtBidOrAskEnum)
    public const int TradePrice     = 16;   // double (aligned to 8)
    public const int TradeVolume    = 24;   // double
    public const int TradeDateTime  = 32;   // double (t_DateTimeWithMilliseconds)
    public const int TradeTotalSize = 40;

    // ---- s_MarketDataUpdateTradeWithUnbundledIndicator2 (#pragma pack 1) ----
    // Fields: Size(2), Type(2), SymbolID(4), Price(4), Volume(4), DateTime(8),
    //         AtBidOrAsk(1), UnbundledTradeIndicator(1), TradeCondition(1)
    public const int Trade2Size                   = 0;    // uint16
    public const int Trade2Type                   = 2;    // uint16
    public const int Trade2SymbolId               = 4;    // uint32
    public const int Trade2Price                  = 8;    // float
    public const int Trade2Volume                 = 12;   // uint32
    public const int Trade2DateTime               = 16;   // int64 (microseconds since UNIX epoch)
    public const int Trade2AtBidAsk               = 24;   // uint8 (AtBidOrAskEnum8)
    public const int Trade2UnbundledTradeIndicator = 25;  // uint8
    public const int Trade2TradeCondition         = 26;   // uint8
    public const int Trade2TotalSize              = 27;

    // ---- s_MarketDataUpdateBidAsk (#pragma pack 8) ----
    // Fields: Size(2), Type(2), SymbolID(4), BidPrice(8), BidQuantity(4), AskPrice(8), AskQuantity(4), DateTime(4)
    public const int BidAskSize       = 0;    // uint16
    public const int BidAskType       = 2;    // uint16
    public const int BidAskSymbolId   = 4;    // uint32
    public const int BidAskBidPrice   = 8;    // double
    public const int BidAskBidQty     = 16;   // float
    public const int BidAskAskPrice   = 24;   // double (aligned to 8)
    public const int BidAskAskQty     = 32;   // float
    public const int BidAskDateTime   = 36;   // uint32 (t_DateTime4Byte, UNIX seconds)
    public const int BidAskTotalSize  = 40;

    // ---- s_MarketDepthSnapshotLevelFloat (#pragma pack 8) ----
    // Fields: Size(2), Type(2), SymbolID(4), Price(4), Quantity(4), NumOrders(4),
    //         Level(2), Side(1), FinalUpdateInBatch(1)
    // NOTE: uses FinalUpdateInBatch (not IsFirstMessageInBatch/IsLastMessageInBatch —
    //       those are on the older non-float MARKET_DEPTH_SNAPSHOT_LEVEL struct).
    public const int SnapSize               = 0;    // uint16
    public const int SnapType               = 2;    // uint16
    public const int SnapSymbolId           = 4;    // uint32
    public const int SnapPrice              = 8;    // float
    public const int SnapQuantity           = 12;   // float
    public const int SnapNumOrders          = 16;   // uint32
    public const int SnapLevel              = 20;   // uint16
    public const int SnapSide               = 22;   // uint8 (AtBidOrAskEnum8: Bid=1 Ask=2)
    public const int SnapFinalUpdateInBatch = 23;   // uint8 (FinalUpdateInBatchEnum)
    public const int SnapTotalSize          = 24;

    // ---- s_MarketDepthUpdateLevelFloatWithMilliseconds (#pragma pack 1) ----
    // Fields: Size(2), Type(2), SymbolID(4), DateTime(8), Price(4), Quantity(4),
    //         Side(1), UpdateType(1), NumOrders(2), FinalUpdateInBatch(1), Level(2)
    public const int DepthUpdSize               = 0;    // uint16
    public const int DepthUpdType               = 2;    // uint16
    public const int DepthUpdSymbolId           = 4;    // uint32
    public const int DepthUpdDateTime           = 8;    // int64 (ms since UNIX epoch)
    public const int DepthUpdPrice              = 16;   // float
    public const int DepthUpdQuantity           = 20;   // float
    public const int DepthUpdSide               = 24;   // uint8 (AtBidOrAskEnum8)
    public const int DepthUpdUpdateType         = 25;   // uint8 (MarketDepthUpdateTypeEnum)
    public const int DepthUpdNumOrders          = 26;   // uint16
    public const int DepthUpdFinalUpdateInBatch = 28;   // uint8
    public const int DepthUpdLevel              = 29;   // uint16
    public const int DepthUpdTotalSize          = 31;
}
