using System.Globalization;
using System.Text;

namespace SignalBot.Journal;

/// <summary>
/// Builds the json_payload for a market_snapshots row from book/spread display
/// data. Deterministic: fixed key order and invariant-culture formatting so the
/// same input always yields byte-identical JSON (golden/determinism tests).
/// Contains DISPLAY data only — never outcome/diagnostic labels.
/// </summary>
public static class MarketSnapshotJson
{
    public static string Build(
        decimal bestBid, int bestBidSize, decimal bestAsk, int bestAskSize,
        int bidDepthNear, int askDepthNear, decimal bookImbalance, int spreadTicks)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(160);
        sb.Append('{');
        sb.Append("\"bestBid\":").Append(bestBid.ToString(c)).Append(',');
        sb.Append("\"bestBidSize\":").Append(bestBidSize.ToString(c)).Append(',');
        sb.Append("\"bestAsk\":").Append(bestAsk.ToString(c)).Append(',');
        sb.Append("\"bestAskSize\":").Append(bestAskSize.ToString(c)).Append(',');
        sb.Append("\"bidDepthNear\":").Append(bidDepthNear.ToString(c)).Append(',');
        sb.Append("\"askDepthNear\":").Append(askDepthNear.ToString(c)).Append(',');
        sb.Append("\"bookImbalance\":").Append(bookImbalance.ToString(c)).Append(',');
        sb.Append("\"spreadTicks\":").Append(spreadTicks.ToString(c));
        sb.Append('}');
        return sb.ToString();
    }
}
