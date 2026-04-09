using System;
using System.Linq;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using SignalBot.Levels;

namespace SignalBot.Signals;

/// <summary>
/// STUB — replaced in milestone 0.5.
/// A deliberately trivial stand-in for the real 0.3 absorption analytics
/// (OrderBook + RollingTradeWindow + reward-failure detectors). It treats a
/// single LARGE aggressive trade landing within proximityTicks of an active level
/// as an "absorption" marker, purely so the end-to-end pipeline (engine →
/// journal → ws → dashboard) can be wired and golden-tested in 0.2.
/// Buy-aggressor near a Resistance level → BuyersNotRewarded/Short;
/// Sell-aggressor near a Support level → SellersNotRewarded/Long.
/// All distance math is integer-tick; time comes from IClock (never DateTime.UtcNow).
/// </summary>
public sealed class AbsorptionEngineStub
{
    private readonly LevelCache _levels;
    private readonly IClock _clock;
    private readonly decimal _tickSize;
    private readonly int _proximityTicks;
    private readonly int _largeTradeSize;

    public AbsorptionEngineStub(LevelCache levels, IClock clock, decimal tickSize, int proximityTicks, int largeTradeSize)
    {
        _levels = levels;
        _clock = clock;
        _tickSize = tickSize;
        _proximityTicks = proximityTicks;
        _largeTradeSize = largeTradeSize;
    }

    public AbsorptionEvent? OnTrade(TradeEvent trade)
    {
        if (trade.Size < _largeTradeSize || trade.Aggressor == AggressorSide.Unknown)
            return null;

        var priceTicks = Px.FromPrice(trade.Price, _tickSize);

        foreach (var level in _levels.ActiveLevels(trade.Symbol))
        {
            var levelTicks = Px.FromPrice(level.LevelPrice, _tickSize);
            var distance = Math.Abs(priceTicks.Ticks - levelTicks.Ticks);
            if (distance > _proximityTicks)
                continue;

            // Map aggressor + bias to the V0 setup/direction.
            var (setup, direction) = (trade.Aggressor, level.Bias) switch
            {
                (AggressorSide.Buy, LevelBias.Resistance) => (SetupType.BuyersNotRewarded, SignalDirection.Short),
                (AggressorSide.Buy, LevelBias.Magnet)     => (SetupType.BuyersNotRewarded, SignalDirection.Short),
                (AggressorSide.Sell, LevelBias.Support)   => (SetupType.SellersNotRewarded, SignalDirection.Long),
                (AggressorSide.Sell, LevelBias.Magnet)    => (SetupType.SellersNotRewarded, SignalDirection.Long),
                _ => ((SetupType?)null, (SignalDirection?)null),
            };
            if (setup is null || direction is null)
                continue;

            var isBuy = trade.Aggressor == AggressorSide.Buy;
            return new AbsorptionEvent
            {
                Symbol = trade.Symbol,
                Level = level,
                SetupType = setup.Value,
                Direction = direction.Value,
                AggBuyVolume5s = isBuy ? trade.Size : 0,
                AggSellVolume5s = isBuy ? 0 : trade.Size,
                AggBuyVolume30s = isBuy ? trade.Size : 0,
                AggSellVolume30s = isBuy ? 0 : trade.Size,
                LargeBuyCount = isBuy ? 1 : 0,
                LargeSellCount = isBuy ? 0 : 1,
                MaxFavorableMoveTicks = 0,   // STUB: not rewarded
                MaxAdverseMoveTicks = 0,
                BidDepthNear = 0,
                AskDepthNear = 0,
                BookImbalance = 0m,
                DistanceToLevelTicks = distance,
                ReloadApproximationScore = 0d,
                PullApproximationScore = 0d,
                DepthPersistenceScore = 0d,
                LiquidityScore = 5d,         // STUB: neutral
                ReferencePrice = priceTicks,
                FeedTimeUtc = _clock.UtcNow,
            };
        }

        return null;
    }
}
