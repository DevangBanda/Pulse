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
/// </summary>
public sealed class DtcMarketDataAdapter : IMarketDataAdapter
{
    private readonly MarketDataConfig _config;
    private readonly IReadOnlyList<InstrumentConfig> _instruments;
    private readonly IDtcConnection _connection;
    private readonly IDelayScheduler _delay;
    private readonly TimeProvider _time;
    private readonly ReconnectBackoff _backoff;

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

    private Task? _supervisorTask;
    private CancellationTokenSource? _cts;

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
        _backoff = new ReconnectBackoff(
            TimeSpan.FromMilliseconds(config.BackoffBaseMs),
            TimeSpan.FromMilliseconds(config.BackoffMaxMs),
            config.BackoffJitterFraction,
            config.BackoffSeed);
    }

    public ChannelReader<MarketDataEvent> Events => _channel.Reader;
    public FeedHealthState Health => _health.State;

    private static decimal TickSizeOf(IReadOnlyList<InstrumentConfig> instruments) =>
        instruments.Count > 0 ? instruments[0].TickSize : 0.25m;

    /// <summary>
    /// Spawns the connect-run-reconnect supervisor on a dedicated long-running thread
    /// (02 §9: never blocks the thread pool). Returns immediately.
    /// </summary>
    public Task StartAsync(IReadOnlyList<string> symbols, CancellationToken ct)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // Adapter runs on its OWN long-running thread (01 §9): not a thread-pool task.
        _supervisorTask = Task.Factory.StartNew(
            () => RunSupervisorAsync(symbols, _cts.Token),
            _cts.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken ct)
    {
        _cts?.Cancel();
        if (_supervisorTask is not null)
        {
            try { await _supervisorTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        _channel.Writer.TryComplete();
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        await _connection.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// connect → handshake (encoding+logon) → subscribe → read loop; on any
    /// disconnect/EOS, back off (via IDelayScheduler) and reconnect, rebuilding
    /// books from fresh snapshots. Never re-emits signals across the gap (01 §3.4).
    /// </summary>
    public async Task RunSupervisorAsync(IReadOnlyList<string> symbols, CancellationToken ct)
    {
        // firstConnect suppresses the initial delay; set to false after the first
        // attempt regardless of outcome so every subsequent attempt backs off.
        var firstConnect = true;
        while (!ct.IsCancellationRequested)
        {
            Stream? stream = null;
            var didConnect = false;
            try
            {
                if (!firstConnect)
                {
                    var delay = _backoff.NextDelay();
                    await _delay.Delay(delay, ct).ConfigureAwait(false);
                }
                firstConnect = false; // next attempt will always back off

                stream = await _connection.ConnectAsync(_config.Host, _config.Port, ct).ConfigureAwait(false);
                await PerformHandshakeAsync(stream, ct).ConfigureAwait(false);
                await SubscribeAllAsync(stream, ct).ConfigureAwait(false);

                // Reset depth assemblers so each (re)subscribe rebuilds from snapshot (01 §3.2.1).
                foreach (var inst in _instruments)
                    _depthBySymbolId[(uint)inst.DtcSymbolId] = new DtcDepthAssembler(inst.Symbol, _config.DepthLevels);

                var connected = _health.OnConnected();
                if (connected is { } cs)
                    _channel.Writer.TryWrite(new FeedStatusEvent("*", _time.GetUtcNow().UtcDateTime,
                        _time.GetUtcNow().UtcDateTime, NextSeq(), cs, "Connected"));

                _backoff.Reset();
                didConnect = true;

                await RunReadLoopAsync(stream, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                // swallow: any I/O error triggers the disconnect path below
            }
            finally
            {
                if (stream is not null) await stream.DisposeAsync().ConfigureAwait(false);
            }

            if (didConnect)
            {
                var disc = _health.OnDisconnected();
                if (disc is { } ds && !ct.IsCancellationRequested)
                    _channel.Writer.TryWrite(new FeedStatusEvent("*", _time.GetUtcNow().UtcDateTime,
                        _time.GetUtcNow().UtcDateTime, NextSeq(), ds, "Disconnected"));
            }
        }
    }

    private async Task PerformHandshakeAsync(Stream s, CancellationToken ct)
    {
        // 1) Request binary encoding.
        await s.WriteAsync(DtcBuild.EncodingRequest(MessageEncoding.BinaryEncoding), ct).ConfigureAwait(false);
        // 2) Logon with negotiated heartbeat + market-data float flags. NO trading flags.
        await s.WriteAsync(DtcBuild.LogonRequest(
            _config.HeartbeatSeconds, DtcConstants.LogonInteger1,
            _config.Username ?? string.Empty, _config.Password ?? string.Empty), ct).ConfigureAwait(false);

        // 3) Read frames until LOGON_RESPONSE; verify success.
        var reader = new DtcMessageReader(s);
        while (true)
        {
            var frame = await reader.ReadFrameAsync(ct).ConfigureAwait(false);
            if (frame is null) throw new IOException("Stream ended before LOGON_RESPONSE.");
            if (frame.Value.Type == DtcMessageType.EncodingResponse) continue;
            if (frame.Value.Type == DtcMessageType.LogonResponse)
            {
                var resp = DtcParse.ParseLogonResponse(frame.Value.Body.Span);
                if (resp.Result != LogonStatus.Success)
                    throw new IOException($"DTC logon failed: {resp.Result} {resp.ResultText}");
                return;
            }
        }
    }

    private async Task SubscribeAllAsync(Stream s, CancellationToken ct)
    {
        foreach (var inst in _instruments)
        {
            await s.WriteAsync(DtcBuild.MarketDataRequest(
                RequestAction.Subscribe, (uint)inst.DtcSymbolId, inst.SierraSymbol, inst.Exchange), ct).ConfigureAwait(false);
            await s.WriteAsync(DtcBuild.MarketDepthRequest(
                RequestAction.Subscribe, (uint)inst.DtcSymbolId, inst.SierraSymbol, inst.Exchange, _config.DepthLevels), ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Steady-state read loop: parse each frame, emit the matching MarketDataEvent
    /// to the input channel. Runs on the adapter thread. Returns when the stream
    /// ends or ct is cancelled.
    /// Note: does NOT complete the channel — the supervisor manages channel lifetime.
    /// </summary>
    public async Task RunReadLoopAsync(Stream stream, CancellationToken ct)
    {
        var reader = new DtcMessageReader(stream);
        while (!ct.IsCancellationRequested)
        {
            var frame = await reader.ReadFrameAsync(ct).ConfigureAwait(false);
            if (frame is null) break; // clean EOS
            await DispatchFrameAsync(frame.Value, stream, ct).ConfigureAwait(false);
        }
        // Channel completion is handled by StopAsync / supervisor exit, not here.
    }

    private async Task DispatchFrameAsync(DtcFrame frame, Stream stream, CancellationToken ct)
    {
        switch (frame.Type)
        {
            case DtcMessageType.Heartbeat:
            {
                // Check staleness for each tracked symbol on every heartbeat.
                // Heartbeats arrive even when market data has stopped, making them
                // the right hook to detect the Stale condition (01 §7).
                var now = _time.GetUtcNow().UtcDateTime;
                foreach (var inst in _bySymbolId.Values)
                {
                    var state = _health.CheckStaleness();
                    if (state.HasValue)
                        await _channel.Writer.WriteAsync(
                            new FeedStatusEvent(inst.Symbol, now, now, NextSeq(), state.Value, "stale"), ct);
                }
                break;
            }

            case DtcMessageType.MarketDataUpdateBidAsk:
            {
                var m = DtcParse.ParseBidAsk(frame.Body.Span);
                if (!_bySymbolId.TryGetValue(m.SymbolId, out var inst)) break;
                _bbo.UpdateBidAsk(inst.Symbol, (decimal)m.BidPrice, (decimal)m.BidQty,
                                  (decimal)m.AskPrice, (decimal)m.AskQty);
                var ft = DtcParse.UnixToUtc(m.UnixSeconds);
                var now = _time.GetUtcNow().UtcDateTime;
                await MaybeEmitHealthAsync(inst.Symbol, ft, now, ct);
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

            case DtcMessageType.MarketDepthReject:
            {
                var symbolId = frame.Body.Length >= 4
                    ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(frame.Body.Span.Slice(0, 4))
                    : 0u;
                await HandleDepthResetAsync(symbolId, stream, ct).ConfigureAwait(false);
                break;
            }
        }
    }

    /// <summary>
    /// Sequence-gap / depth-reset recovery (01 §3.2.3-4 + §7): mark the symbol's
    /// book Degraded (suppress signals downstream), reset its assembler, and
    /// re-request a fresh depth snapshot. Does NOT re-emit any signal for the gap.
    /// </summary>
    public async Task HandleDepthResetAsync(uint symbolId, Stream stream, CancellationToken ct)
    {
        if (!_bySymbolId.TryGetValue(symbolId, out var inst)) return;

        var changed = _health.OnSequenceGap(inst.Symbol);
        if (changed is { } st)
            _channel.Writer.TryWrite(new FeedStatusEvent(inst.Symbol,
                _time.GetUtcNow().UtcDateTime, _time.GetUtcNow().UtcDateTime, NextSeq(), st, "depth-reset"));

        _depthBySymbolId[symbolId] = new DtcDepthAssembler(inst.Symbol, _config.DepthLevels);

        await stream.WriteAsync(DtcBuild.MarketDepthRequest(
            RequestAction.Subscribe, symbolId, inst.SierraSymbol, inst.Exchange, _config.DepthLevels), ct)
            .ConfigureAwait(false);
    }

    private async Task MaybeEmitHealthAsync(string symbol, DateTime ft, DateTime now, CancellationToken ct)
    {
        var changed = _health.OnData(symbol, _bbo.Get(symbol));
        if (changed is { } state)
            await _channel.Writer.WriteAsync(new FeedStatusEvent(symbol, ft, now, NextSeq(), state, $"book:{state}"), ct);
    }

    private long NextSeq() => Interlocked.Increment(ref _sequence);

    private async Task Emit(MarketDataEvent ev, CancellationToken ct)
    {
        // Bounded, never-drop input channel (02 §2): block if full (signals overload).
        await _channel.Writer.WriteAsync(ev, ct).ConfigureAwait(false);
    }
}

/// <summary>
/// Production IDtcConnection: a plain TCP socket with TcpNoDelay (DTC recommends
/// it). Localhost-only by posture (06 §8). Lives here as the single I/O seam.
/// </summary>
public sealed class TcpDtcConnection : IDtcConnection
{
    private System.Net.Sockets.TcpClient? _client;

    public async Task<Stream> ConnectAsync(string host, int port, CancellationToken ct)
    {
        _client = new System.Net.Sockets.TcpClient { NoDelay = true };
        await _client.ConnectAsync(host, port, ct).ConfigureAwait(false);
        return _client.GetStream();
    }

    public ValueTask DisposeAsync()
    {
        _client?.Dispose();
        return ValueTask.CompletedTask;
    }
}
