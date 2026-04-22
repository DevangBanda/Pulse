namespace SignalBot.MarketData.Dtc;

/// <summary>
/// DTC binary message-type IDs, pinned against the installed Sierra Chart v2807
/// DTCProtocol.h during Milestone 0.4 (see docs/01 Appendix A). Only the
/// message types this read-only market-data adapter uses are listed.
/// NO order/trading message types appear here (ADR-0006).
/// </summary>
/// <remarks>
/// IMPORTANT: Two IDs differ from the earlier draft spec (docs/01 §10):
///   MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT           = 145  (not 122)
///   MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MS     = 140  (not 124)
/// All values verified against C:/SierraChart/DTC/DTCProtocol.h on 2026-06-28.
/// </remarks>
public static class DtcMessageType
{
    // --- Authentication &amp; connection monitoring ---
    public const ushort EncodingRequest  = 6;
    public const ushort EncodingResponse = 7;
    public const ushort LogonRequest     = 1;
    public const ushort LogonResponse    = 2;
    public const ushort Heartbeat        = 3;
    public const ushort Logoff           = 5;

    // --- Market data (client -> server) ---
    public const ushort MarketDataRequest  = 101;
    public const ushort MarketDepthRequest = 102;

    // --- Market data (server -> client) we parse ---
    public const ushort MarketDataReject                             = 103;
    public const ushort MarketDataSnapshot                           = 104;
    public const ushort MarketDataUpdateTrade                        = 107;
    public const ushort MarketDataUpdateBidAsk                       = 108;
    public const ushort MarketDepthReject                            = 121;
    public const ushort MarketDepthSnapshotLevelFloat                = 145; // verified: DTCProtocol.h MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT = 145
    public const ushort MarketDepthUpdateLevelFloatWithMilliseconds  = 140; // verified: DTCProtocol.h MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS = 140

    // --- Extended trade message (server -> client) when logon flag 0x80000 set ---
    public const ushort MarketDataUpdateTradeWithUnbundledIndicator2 = 146; // verified: DTCProtocol.h = 146
}
