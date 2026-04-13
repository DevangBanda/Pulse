using System;
using System.Collections.Generic;
using System.Threading.Channels;
using SignalBot.Core.Channels;
using SignalBot.Core.Enums;
using SignalBot.Core.Features;
using SignalBot.Core.Models;
using SignalBot.Core.Time;

namespace SignalBot.Signals;

/// <summary>
/// Orchestrates the signal pipeline on the processing thread. OnEvent is the
/// single permanent entry point for both live and replay (04 §1, Foundation
/// "Module ownership"). In milestone 0.2 it runs the STUB absorption + scorer to
/// drive the end-to-end path; milestone 0.5 swaps those for the real engine
/// behind this exact method. The score→gate→fan-out wiring and the three output
/// channels are permanent. Never reads wall-clock — all time via IClock.
/// </summary>
public sealed class SignalEngine
{
    private readonly AbsorptionEngineStub _absorption; // STUB — replaced in 0.5
    private readonly SignalScorerStub _scorer;         // STUB — replaced in 0.5
    private readonly IClock _clock;
    private readonly ChannelWriter<JournalMsg> _journal;
    private readonly ChannelWriter<AlertMessage> _alerts;
    private readonly ChannelWriter<WsMessage> _ws;
    private readonly Func<TradingSignal, WsMessage> _wsSignalFactory;
    private readonly decimal _tickSize;
    private readonly double _minFinalScore;
    private readonly int _invalidationBufferTicks;

    public event Action<TradingSignal>? SignalEmitted;

    public SignalEngine(
        AbsorptionEngineStub absorption, SignalScorerStub scorer, IClock clock,
        ChannelWriter<JournalMsg> journal, ChannelWriter<AlertMessage> alerts, ChannelWriter<WsMessage> ws,
        Func<TradingSignal, WsMessage> wsSignalFactory,
        decimal tickSize, double minFinalScore, int invalidationBufferTicks)
    {
        _absorption = absorption;
        _scorer = scorer;
        _clock = clock;
        _journal = journal;
        _alerts = alerts;
        _ws = ws;
        _wsSignalFactory = wsSignalFactory;
        _tickSize = tickSize;
        _minFinalScore = minFinalScore;
        _invalidationBufferTicks = invalidationBufferTicks;
    }

    public void OnEvent(MarketDataEvent ev)
    {
        // 0.2: only trades can trigger the stub. Quotes/snapshots feed the real
        // book/BBO in 0.3+; here they are no-ops.
        if (ev is not TradeEvent trade)
            return;

        var absorption = _absorption.OnTrade(trade);
        if (absorption is null)
            return;

        var features = BuildFeatures(absorption);
        var (absorptionScore, liquidityScore, contextScore, finalScore) =
            _scorer.Score(features, absorption.Level, _minFinalScore);

        // Emit gate (04 §4). The stub scorer never returns below the gate, but the
        // gate is permanent wiring.
        if (finalScore < _minFinalScore)
            return;

        var signal = BuildSignal(absorption, features, absorptionScore, liquidityScore, contextScore, finalScore);

        // Fan-out to all three output channels. TryWrite is used on the hot path
        // (no blocking); unbounded channels in 0.2 mean this never drops.
        _journal.TryWrite(new SignalJournalMsg(signal));
        _alerts.TryWrite(new AlertMessage(signal));
        _ws.TryWrite(_wsSignalFactory(signal));

        SignalEmitted?.Invoke(signal);
    }

    private static StubFeatureSet BuildFeatures(AbsorptionEvent a) =>
        new(new Dictionary<FeatureKey, double>
        {
            [FeatureKey.DistanceToLevelTicks] = a.DistanceToLevelTicks,
            [FeatureKey.LevelStrength] = a.Level.Strength,
            [FeatureKey.AggBuyVolume5s] = a.AggBuyVolume5s,
            [FeatureKey.AggSellVolume5s] = a.AggSellVolume5s,
            [FeatureKey.AggBuyVolume30s] = a.AggBuyVolume30s,
            [FeatureKey.AggSellVolume30s] = a.AggSellVolume30s,
            [FeatureKey.LargeBuyCount] = a.LargeBuyCount,
            [FeatureKey.LargeSellCount] = a.LargeSellCount,
            [FeatureKey.MaxFavorableMoveTicks] = a.MaxFavorableMoveTicks,
            [FeatureKey.MaxAdverseMoveTicks] = a.MaxAdverseMoveTicks,
            [FeatureKey.BidDepthNear] = a.BidDepthNear,
            [FeatureKey.AskDepthNear] = a.AskDepthNear,
            [FeatureKey.BookImbalance] = (double)a.BookImbalance,
        });

    private TradingSignal BuildSignal(
        AbsorptionEvent a, IFeatureSet features,
        double absorptionScore, double liquidityScore, double contextScore, double finalScore)
    {
        // Invalidation = acceptance beyond the level by N ticks, on the far side of
        // the trade direction (04 §6 — display reference, NOT an order).
        var bufferPrice = _invalidationBufferTicks * _tickSize;
        var invalidation = a.Direction == SignalDirection.Short
            ? a.Level.LevelPrice + bufferPrice
            : a.Level.LevelPrice - bufferPrice;

        return new TradingSignal
        {
            Id = Guid.NewGuid(),
            Symbol = a.Symbol,
            Direction = a.Direction,
            SetupType = a.SetupType,
            LevelPrice = a.Level.LevelPrice,
            LevelType = a.Level.LevelType,
            LevelStrength = a.Level.Strength,
            LevelId = a.Level.Id,
            EntryReference = a.Level.LevelPrice,
            Invalidation = invalidation,
            Target1 = null,
            Target2 = null,
            Features = features,
            AbsorptionScore = absorptionScore,
            LiquidityScore = liquidityScore,
            MarketContextScore = contextScore,
            FinalScore = finalScore,
            TimestampUtc = _clock.UtcNow,
            AlertText = $"{a.Symbol} {a.Direction.ToString().ToUpperInvariant()} WATCH — {a.Level.LevelPrice} · score {finalScore:0.0} / 10 · Manual confirmation required.",
        };
    }
}
