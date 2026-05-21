using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.MarketData;

/// <summary>
/// Parses a JSONL session fixture (one event per line) into an ordered list of
/// MarketDataEvent. Used by FakeMarketDataAdapter replay and the golden tests so
/// sessions are deterministic, reviewable artifacts (07 §5). 0.2 supports the
/// quote/trade kinds the stub engine needs; unknown kinds throw so fixtures stay honest.
/// </summary>
public static class SessionFixtureReader
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static IReadOnlyList<MarketDataEvent> ReadFile(string path)
        => ReadLines(File.ReadLines(path));

    /// <summary>Lazily stream events (one per line) without buffering the whole file.</summary>
    public static IEnumerable<MarketDataEvent> StreamFile(string path)
    {
        foreach (var raw in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            using var doc = JsonDocument.Parse(raw);
            yield return MapLine(doc.RootElement);
        }
    }

    public static IReadOnlyList<MarketDataEvent> ReadLines(IEnumerable<string> lines)
    {
        var result = new List<MarketDataEvent>();
        foreach (var raw in lines)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            using var doc = JsonDocument.Parse(raw);
            result.Add(MapLine(doc.RootElement));
        }
        return result;
    }

    private static MarketDataEvent MapLine(JsonElement e)
    {
        var kind = e.GetProperty("kind").GetString();
        var symbol = e.GetProperty("symbol").GetString() ?? "";
        var feed = e.GetProperty("feedTimeUtc").GetDateTime().ToUniversalTime();
        var recv = e.GetProperty("recvTimeUtc").GetDateTime().ToUniversalTime();
        var seq = e.GetProperty("sequence").GetInt64();

        return kind switch
        {
            "quote" => new QuoteEvent(symbol, feed, recv, seq,
                e.GetProperty("bestBid").GetDecimal(), e.GetProperty("bestBidSize").GetInt32(),
                e.GetProperty("bestAsk").GetDecimal(), e.GetProperty("bestAskSize").GetInt32()),
            "trade" => new TradeEvent(symbol, feed, recv, seq,
                e.GetProperty("price").GetDecimal(), e.GetProperty("size").GetInt32(),
                Enum.Parse<AggressorSide>(e.GetProperty("aggressor").GetString() ?? "Unknown"),
                e.GetProperty("bestBid").GetDecimal(), e.GetProperty("bestAsk").GetDecimal()),
            "snapshot" => new SnapshotEvent(symbol, feed, recv, seq,
                ReadLevels(e, "bids"), ReadLevels(e, "asks")),
            "level2" => new Level2Event(symbol, feed, recv, seq,
                Enum.Parse<DepthSide>(e.GetProperty("side").GetString() ?? "Bid"),
                e.GetProperty("price").GetDecimal(), e.GetProperty("size").GetInt32(),
                Enum.Parse<DepthAction>(e.GetProperty("action").GetString() ?? "Update")),
            _ => throw new FormatException($"Unknown fixture event kind '{kind}'."),
        };
    }

    private static IReadOnlyList<DepthLevel> ReadLevels(JsonElement e, string prop)
    {
        var list = new List<DepthLevel>();
        foreach (var lvl in e.GetProperty(prop).EnumerateArray())
            list.Add(new DepthLevel(lvl.GetProperty("price").GetDecimal(), lvl.GetProperty("size").GetInt32()));
        return list;
    }
}
