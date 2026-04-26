using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData.Dtc;

namespace SignalBot.MarketData;

/// <summary>Injectable TCP seam so the read loop is testable without a real server.</summary>
public interface IDtcConnection : IAsyncDisposable
{
    Task<Stream> ConnectAsync(string host, int port, CancellationToken ct);
}

/// <summary>
/// Live Sierra Chart DTC market-data adapter (IMarketDataAdapter, 01). Runs the
/// socket read/parse loop on its own thread, classifies trades, pairs BBO,
/// tracks health, and writes one ordered MarketDataEvent stream to the bounded
/// input channel. NO order/trading messages are ever sent (ADR-0006).
/// Reconnect/backoff is added in Task 11.
/// </summary>
public sealed class DtcMarketDataAdapter : IMarketDataAdapter
{
    private readonly MarketDataConfig _config;
    private readonly IReadOnlyList<InstrumentConfig> _instruments;
    private readonly IDtcConnection _connection;
    private readonly IDelayScheduler _delay;
    private readonly TimeProvider _time;

    private readonly Channel<MarketDataEvent> _channel =
        Channel.CreateBounded<MarketDataEvent>(new BoundedChannelOptions(65_536)
        {
            SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait
        });

    private readonly BboCache _bbo = new();
    private readonly FeedHealthTracker _health;

    // Keyed by DtcSymbolId cast to uint for matching the uint SymbolId from wire messages.
    private readonly Dictionary<uint, InstrumentConfig> _bySymbolId;
    private readonly Dictionary<uint, DtcDepthAssembler> _depthBySymbolId = new();
    private long _sequence;

    public DtcMarketDataAdapter(
        MarketDataConfig config,
        IReadOnlyList<InstrumentConfig> instruments,
        IDtcConnection connection,
        IDelayScheduler delayScheduler,
        TimeProvider timeProvider)
    {
        _config = config;
        _instruments = instruments;
        _connection = connection;
        _delay = delayScheduler;
        _time = timeProvider;
        _health = new FeedHealthTracker(
            new HealthThresholds(config.StalenessMs, config.MaxSpreadTicks, TickSizeOf(instruments)),
            timeProvider);
        _bySymbolId = instruments.ToDictionary(i => (uint)i.DtcSymbolId, i => i);
        foreach (var inst in instruments)
            _depthBySymbolId[(uint)inst.DtcSymbolId] = new DtcDepthAssembler(inst.Symbol, config.DepthLevels);
    }

    public ChannelReader<MarketDataEvent> Events => _channel.Reader;
    public FeedHealthState Health => _health.State;

    private static decimal TickSizeOf(IReadOnlyList<InstrumentConfig> instruments) =>
        instruments.Count > 0 ? instruments[0].TickSize : 0.25m;

    public Task StartAsync(IReadOnlyList<string> symbols, CancellationToken ct) =>
        Task.CompletedTask; // full lifecycle wired in Task 11

    public Task StopAsync(CancellationToken ct)
    {
        _channel.Writer.TryComplete();
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        await _connection.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Steady-state read loop: parse each frame, emit the matching MarketDataEvent
    /// to the input channel. Runs on the adapter thread. Returns when the stream
    /// ends or ct is cancelled.
    /// </summary>
    public async Task RunReadLoopAsync(Stream stream, CancellationToken ct)
    {
        var reader = new DtcMessageReader(stream);
        while (!ct.IsCancellationRequested)
        {
            var frame = await reader.ReadFrameAsync(ct).ConfigureAwait(false);
            if (frame is null) break; // clean EOS
            await DispatchFrameAsync(frame.Value, ct).ConfigureAwait(false);
        }
        _channel.Writer.TryComplete();
    }

    private async Task DispatchFrameAsync(DtcFrame frame, CancellationToken ct)
    {
        switch (frame.Type)
        {
            case DtcMessageType.Heartbeat:
                // Inbound heartbeat resets staleness; nothing to emit.
                break;

            case DtcMessageType.MarketDataUpdateBidAsk:
            {
                var m = DtcParse.ParseBidAsk(frame.Body.Span);
                if (!_bySymbolId.TryGetValue(m.SymbolId, out var inst)) break;
                _bbo.UpdateBidAsk(inst.Symbol, (decimal)m.BidPrice, (decimal)m.BidQty,
                                  (decimal)m.AskPrice, (decimal)m.AskQty);
                var ft = DtcParse.UnixToUtc(m.UnixSeconds);
                var now = _time.GetUtcNow().UtcDateTime;
                MaybeEmitHealth(inst.Symbol, ft, now);
                await Emit(new QuoteEvent(inst.Symbol, ft, now, NextSeq(),
                    (decimal)m.BidPrice, (int)m.BidQty, (decimal)m.AskPrice, (int)m.AskQty), ct);
                break;
            }

            case DtcMessageType.MarketDataUpdateTrade:
            {
                var m = DtcParse.ParseTrade(frame.Body.Span);
                if (!_bySymbolId.TryGetValue(m.SymbolId, out var inst)) break;
                var bbo = _bbo.Get(inst.Symbol);
                var side = TradeClassifier.Classify(m.Side, (decimal)m.Price, bbo);
                var ft = DtcParse.UnixToUtc(m.UnixSeconds);
                var now = _time.GetUtcNow().UtcDateTime;
                await Emit(new TradeEvent(inst.Symbol, ft, now, NextSeq(),
                    (decimal)m.Price, (int)m.Volume, side, bbo.BestBid, bbo.BestAsk), ct);
                break;
            }

            case DtcMessageType.MarketDepthSnapshotLevelFloat:
            {
                var m = DtcParse.ParseDepthSnapshot(frame.Body.Span);
                if (!_depthBySymbolId.TryGetValue(m.SymbolId, out var asm)) break;
                var ft = _time.GetUtcNow().UtcDateTime; // snapshot float has no per-entry time
                var snap = asm.OfferSnapshotLevel(m, ft, ft, NextSeq());
                if (snap is not null) await Emit(snap, ct);
                break;
            }

            case DtcMessageType.MarketDepthUpdateLevelFloatWithMilliseconds:
            {
                var m = DtcParse.ParseDepthUpdate(frame.Body.Span);
                if (!_depthBySymbolId.TryGetValue(m.SymbolId, out var asm)) break;
                var ft = DtcParse.UnixToUtc(m.UnixSeconds);
                var now = _time.GetUtcNow().UtcDateTime;
                await Emit(asm.MapIncremental(m, ft, now, NextSeq()), ct);
                break;
            }

            // MarketDataReject / MarketDepthReject: logged by Task 11 lifecycle; ignored here.
        }
    }

    private void MaybeEmitHealth(string symbol, DateTime ft, DateTime now)
    {
        var changed = _health.OnData(symbol, _bbo.Get(symbol));
        if (changed is { } state)
            _channel.Writer.TryWrite(new FeedStatusEvent(symbol, ft, now, NextSeq(), state, $"book:{state}"));
    }

    private long NextSeq() => Interlocked.Increment(ref _sequence);

    private async Task Emit(MarketDataEvent ev, CancellationToken ct)
    {
        // Bounded, never-drop input channel (02 §2): block if full (signals overload).
        await _channel.Writer.WriteAsync(ev, ct).ConfigureAwait(false);
    }
}
