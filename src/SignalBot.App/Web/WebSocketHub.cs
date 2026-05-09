using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SignalBot.App.Web.Dtos;
using SignalBot.Core.Channels;

namespace SignalBot.App.Web;

/// <summary>
/// Broadcasts WsMessage frames to connected dashboard sockets (08 §4). Each frame
/// serializes to { "type": ..., "seq": ..., ...payload }. Signal frames are
/// must-deliver; quote frames are coalesced upstream on the ws channel
/// (DropOldest, 02 §3). The hub never touches engine state — it only reads the ws
/// output channel via the consumer service (Task 13 step 5). NO command/order
/// channel is read from clients (ADR-0006).
/// </summary>
public sealed class WebSocketHub
{
    private readonly ILogger<WebSocketHub> _log;
    private readonly ConcurrentDictionary<Guid, WebSocket> _clients = new();
    private long _metricsSeq;

    private static readonly JsonSerializerOptions DtoOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public WebSocketHub(ILogger<WebSocketHub> log) => _log = log;

    public string Serialize(WsMessage msg)
    {
        var node = new JsonObject
        {
            ["type"] = TypeOf(msg),
            ["seq"] = msg.Seq,
        };

        switch (msg)
        {
            case HelloWsMessage h:
                node["serverTimeUtc"] = h.ServerTimeUtc;
                node["symbols"] = new JsonArray(h.Symbols.Select(s => (JsonNode)s!).ToArray());
                break;
            case QuoteWsMessage q:
                node["symbol"] = q.Symbol;
                node["bid"] = q.Bid;
                node["ask"] = q.Ask;
                node["last"] = q.Last;
                node["feedTimeUtc"] = q.FeedTimeUtc;
                break;
            case SignalWsMessage s:
                node["signal"] = JsonSerializer.SerializeToNode(s.Signal, DtoOpts);
                break;
        }

        return node.ToJsonString();
    }

    private static string TypeOf(WsMessage msg) => msg switch
    {
        HelloWsMessage => "hello",
        QuoteWsMessage => "quote",
        SignalWsMessage => "signal",
        _ => "unknown",
    };

    public async Task AddClientAsync(WebSocket socket, IReadOnlyList<string> symbols, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        _clients[id] = socket;
        _log.LogInformation("Dashboard WS client {Id} connected.", id);
        try
        {
            await SendRawAsync(socket, Serialize(new HelloWsMessage(0, DateTime.UtcNow.ToString("o"), symbols)), ct);
            var buffer = new byte[1024];
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var result = await socket.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    break;
                // Inbound is ignored except subscribe/ping; NO order channel (ADR-0006).
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            _clients.TryRemove(id, out _);
        }
    }

    public async Task BroadcastAsync(WsMessage msg)
    {
        var payload = Serialize(msg);
        foreach (var (id, socket) in _clients)
        {
            if (socket.State != WebSocketState.Open)
            {
                _clients.TryRemove(id, out _);
                continue;
            }
            try { await SendRawAsync(socket, payload, CancellationToken.None); }
            catch (WebSocketException) { _clients.TryRemove(id, out _); }
        }
    }

    /// <summary>
    /// Broadcasts a metrics frame (08 §4) to all connected dashboard clients.
    /// Called from the WS consumer hosted service timer (~1 s cadence); never on the hot path.
    /// </summary>
    public async Task BroadcastMetricsAsync(MetricsSnapshot snapshot)
    {
        var seq = Interlocked.Increment(ref _metricsSeq);
        var dto = MetricsDto.From(snapshot);
        var node = new JsonObject
        {
            ["type"] = "metrics",
            ["seq"] = seq,
            ["metrics"] = JsonSerializer.SerializeToNode(dto, DtoOpts),
        };
        var payload = node.ToJsonString();

        foreach (var (id, socket) in _clients)
        {
            if (socket.State != WebSocketState.Open)
            {
                _clients.TryRemove(id, out _);
                continue;
            }
            try { await SendRawAsync(socket, payload, CancellationToken.None); }
            catch (WebSocketException) { _clients.TryRemove(id, out _); }
        }
    }

    private static Task SendRawAsync(WebSocket socket, string json, CancellationToken ct)
        => socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, endOfMessage: true, ct);
}
