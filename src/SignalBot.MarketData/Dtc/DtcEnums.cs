namespace SignalBot.MarketData.Dtc;

/// <summary>
/// Pinned from DTCProtocol.h AtBidOrAskEnum (uint16_t) and AtBidOrAskEnum8 (uint8_t).
/// Used on MARKET_DATA_UPDATE_TRADE (uint16), MARKET_DEPTH_* (uint8 variant in float messages).
/// docs/01 Appendix A — verified against Sierra Chart v2807 DTCProtocol.h 2026-06-28.
/// </summary>
public enum AtBidOrAsk
{
    Unset = 0,   // BID_ASK_UNSET — no side flag provided; Task 6 falls back to BBO comparison
    AtBid = 1,   // AT_BID — aggressor was the SELLER
    AtAsk = 2    // AT_ASK — aggressor was the BUYER
}

/// <summary>
/// Pinned from DTCProtocol.h MarketDepthUpdateTypeEnum (uint8_t).
/// Used in MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS.UpdateType.
/// docs/01 Appendix A.
/// </summary>
public enum DepthUpdateType
{
    Unset             = 0,   // MARKET_DEPTH_UNSET
    InsertUpdateLevel = 1,   // MARKET_DEPTH_INSERT_UPDATE_LEVEL — add or update a price level
    DeleteLevel       = 2    // MARKET_DEPTH_DELETE_LEVEL — remove a price level
}

/// <summary>
/// Pinned from DTCProtocol.h AtBidOrAskEnum8 (uint8_t) used as the Side field
/// on depth messages (MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT and
/// MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS).
/// docs/01 Appendix A.
/// </summary>
public enum DtcDepthSide
{
    Unset = 0,   // BID_ASK_UNSET_8
    Bid   = 1,   // AT_BID_8
    Ask   = 2    // AT_ASK_8
}

/// <summary>
/// Pinned from DTCProtocol.h EncodingEnum (int32_t).
/// Used in ENCODING_REQUEST / ENCODING_RESPONSE.
/// docs/01 Appendix A.
/// </summary>
public enum MessageEncoding
{
    BinaryEncoding                  = 0,   // BINARY_ENCODING — this adapter uses only this
    BinaryWithVariableLengthStrings = 1,
    JsonEncoding                    = 2,   // JSON_ENCODING
    JsonCompactEncoding             = 3
}

/// <summary>
/// Pinned from DTCProtocol.h LogonStatusEnum (int32_t).
/// Used in LOGON_RESPONSE.Result.
/// docs/01 Appendix A.
/// </summary>
public enum LogonStatus
{
    Success             = 1,   // LOGON_SUCCESS
    Error               = 2,   // LOGON_ERROR
    ErrorNoReconnect    = 3,   // LOGON_ERROR_NO_RECONNECT
    ReconnectNewAddress = 4    // LOGON_RECONNECT_NEW_ADDRESS
}

/// <summary>
/// Pinned from DTCProtocol.h RequestActionEnum (int32_t).
/// Used in MARKET_DATA_REQUEST and MARKET_DEPTH_REQUEST.RequestAction.
/// docs/01 Appendix A.
/// </summary>
public enum RequestAction
{
    Subscribe   = 1,   // SUBSCRIBE
    Unsubscribe = 2,   // UNSUBSCRIBE
    Snapshot    = 3
}

/// <summary>
/// Pinned from DTCProtocol.h FinalUpdateInBatchEnum (uint8_t).
/// Used in MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT.FinalUpdateInBatch and
/// MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MILLISECONDS.FinalUpdateInBatch.
/// Replaces the IsFirstMessageInBatch/IsLastMessageInBatch pair from the older
/// non-float snapshot message.
/// docs/01 Appendix A.
/// </summary>
public enum FinalUpdateInBatch
{
    Unset       = 0,   // FINAL_UPDATE_UNSET
    True        = 1,   // FINAL_UPDATE_TRUE — this is the last message in the batch
    False       = 2,   // FINAL_UPDATE_FALSE — more messages follow
    BeginBatch  = 3    // FINAL_UPDATE_BEGIN_BATCH — first message in the batch
}
