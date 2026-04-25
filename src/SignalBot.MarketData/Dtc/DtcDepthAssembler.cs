using System;
using System.Collections.Generic;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.MarketData.Dtc;

/// <summary>
/// Turns the DTC depth wire messages into Foundation MarketDataEvents:
/// a MARKET_DEPTH_SNAPSHOT_LEVEL_FLOAT batch (framed by IsFirst/IsLastInBatch)
/// becomes one SnapshotEvent; each MARKET_DEPTH_UPDATE_LEVEL_FLOAT_WITH_MS
/// becomes one Level2Event. Caps retained depth to depthLevels per side (01 §3.2.5).
/// State is per-symbol and lives on the adapter thread.
/// </summary>
public sealed class DtcDepthAssembler
{
    private readonly string _symbol;
    private readonly int _depthLevels;
    private readonly List<DepthLevel> _bids = new();
    private readonly List<DepthLevel> _asks = new();

    public DtcDepthAssembler(string symbol, int depthLevels)
    {
        _symbol = symbol;
        _depthLevels = depthLevels;
    }

    public SnapshotEvent? OfferSnapshotLevel(in DepthSnapshotMsg m, DateTime feedTime, DateTime recvTime, long sequence)
    {
        if (m.IsFirstInBatch)
        {
            _bids.Clear();
            _asks.Clear();
        }

        // An empty book is signalled by a single first+last message with default fields.
        var isEmptyMarker = m.IsFirstInBatch && m.IsLastInBatch && m.Quantity == 0d && m.Price == 0d;
        if (!isEmptyMarker && m.Quantity > 0d)
        {
            var level = new DepthLevel((decimal)m.Price, (int)m.Quantity);
            var side = ToDepthSide(m.Side);
            if (side == DepthSide.Bid) { if (_bids.Count < _depthLevels) _bids.Add(level); }
            else                       { if (_asks.Count < _depthLevels) _asks.Add(level); }
        }

        if (!m.IsLastInBatch) return null;

        return new SnapshotEvent(_symbol, feedTime, recvTime, sequence,
            Bids: _bids.ToArray(), Asks: _asks.ToArray());
    }

    public Level2Event MapIncremental(in DepthUpdateMsg m, DateTime feedTime, DateTime recvTime, long sequence)
    {
        var side = ToDepthSide(m.Side);
        var action = ToDepthAction(m.UpdateType, (decimal)m.Quantity);
        return new Level2Event(_symbol, feedTime, recvTime, sequence,
            Side: side, Price: (decimal)m.Price, Size: (int)m.Quantity, Action: action);
    }

    public static DepthSide ToDepthSide(DtcDepthSide s) =>
        s == DtcDepthSide.Ask ? DepthSide.Ask : DepthSide.Bid;

    public static DepthAction ToDepthAction(DepthUpdateType u, decimal quantity)
    {
        if (u == DepthUpdateType.DeleteLevel || quantity <= 0m) return DepthAction.Delete;
        return DepthAction.Update; // InsertUpdateLevel with size > 0 maps to upsert
    }
}
