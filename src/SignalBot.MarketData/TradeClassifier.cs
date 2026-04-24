using SignalBot.Core.Enums;
using SignalBot.MarketData.Dtc;

namespace SignalBot.MarketData;

/// <summary>Top-of-book snapshot used for trade classification and pairing.</summary>
public readonly record struct Bbo(decimal BestBid, decimal BestAsk, bool HasBid, bool HasAsk)
{
    public static Bbo None => new(0m, 0m, false, false);
    public bool HasBoth => HasBid && HasAsk;
}

/// <summary>
/// Classifies a trade's aggressor side (01 §4):
/// 1) feed at-bid/at-ask flag wins; 2) else BBO comparison at the trade's
/// feed time; 3) else (no BBO) Unknown. Never guesses for in-between prints.
/// </summary>
public static class TradeClassifier
{
    public static AggressorSide Classify(AtBidOrAsk feedSide, decimal price, in Bbo bbo)
    {
        // 1) Feed-provided side flag is most accurate.
        switch (feedSide)
        {
            case AtBidOrAsk.AtAsk: return AggressorSide.Buy;   // buyer lifted the offer
            case AtBidOrAsk.AtBid: return AggressorSide.Sell;  // seller hit the bid
        }

        // 2) BBO comparison fallback (only when both sides known).
        if (bbo.HasBoth)
        {
            if (price >= bbo.BestAsk) return AggressorSide.Buy;
            if (price <= bbo.BestBid) return AggressorSide.Sell;
            return AggressorSide.Unknown; // strictly between
        }

        // 3) No BBO yet.
        return AggressorSide.Unknown;
    }
}
