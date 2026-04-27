using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.MarketData;
using SignalBot.MarketData.Dtc;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class DtcAdapterReadLoopTests
{
    /// <summary>
    /// Wraps a body byte array in a 4-byte DTC frame header [Size(2)][Type(2)].
    /// </summary>
    private static byte[] Frame(ushort type, byte[] body)
    {
        var size = (ushort)(4 + body.Length);
        var buf = new byte[size];
        BitConverter.GetBytes(size).CopyTo(buf, 0);
        BitConverter.GetBytes(type).CopyTo(buf, 2);
        body.CopyTo(buf, 4);
        return buf;
    }

    [Fact]
    public async Task ReadLoop_BidAskThenTrade_EmitsQuoteThenClassifiedTrade()
    {
        // Build BidAsk body matching ParseBidAsk body offsets (absolute - 4):
        //   SymbolId@0(u32), BidPrice@4(f64), BidQty@12(f32), AskPrice@20(f64),
        //   AskQty@28(f32), DateTime@32(u32) — body size 36 bytes minimum.
        var bidAsk = new byte[36];
        BitConverter.TryWriteBytes(bidAsk.AsSpan(0, 4), 1u);            // SymbolID = 1 (ES)
        BitConverter.TryWriteBytes(bidAsk.AsSpan(4, 8), 6424.75);       // BidPrice
        BitConverter.TryWriteBytes(bidAsk.AsSpan(12, 4), 50f);          // BidQty
        BitConverter.TryWriteBytes(bidAsk.AsSpan(20, 8), 6425.00);      // AskPrice
        BitConverter.TryWriteBytes(bidAsk.AsSpan(28, 4), 40f);          // AskQty
        BitConverter.TryWriteBytes(bidAsk.AsSpan(32, 4), 1782999000u);  // DateTime (uint32 UNIX secs)

        // Build Trade body matching ParseTrade body offsets (absolute - 4):
        //   SymbolId@0(u32), AtBidOrAsk@4(u16), [pad@6(6 bytes)], Price@12(f64),
        //   Volume@20(f64), DateTime@28(f64) — body size 36 bytes minimum.
        var trade = new byte[36];
        BitConverter.TryWriteBytes(trade.AsSpan(0, 4), 1u);                        // SymbolID = 1 (ES)
        BitConverter.TryWriteBytes(trade.AsSpan(4, 2), (ushort)AtBidOrAsk.AtAsk); // buyer aggressor
        BitConverter.TryWriteBytes(trade.AsSpan(12, 8), 6425.00);                  // Price
        BitConverter.TryWriteBytes(trade.AsSpan(20, 8), 5d);                       // Volume
        BitConverter.TryWriteBytes(trade.AsSpan(28, 8), 1782999000d);              // DateTime (double secs)

        var ms = new MemoryStream();
        ms.Write(Frame(DtcMessageType.MarketDataUpdateBidAsk, bidAsk));
        ms.Write(Frame(DtcMessageType.MarketDataUpdateTrade, trade));
        ms.Position = 0;

        var adapter = TestAdapterFactory.Create(ms);

        await adapter.RunReadLoopAsync(ms, CancellationToken.None);

        var events = await DrainAsync(adapter.Events, expected: 2);
        events[0].Should().BeOfType<QuoteEvent>();
        var trd = events[1].Should().BeOfType<TradeEvent>().Subject;
        trd.Symbol.Should().Be("ES");
        trd.Aggressor.Should().Be(AggressorSide.Buy);
        trd.BestBid.Should().Be(6424.75m);
        trd.BestAsk.Should().Be(6425.00m);
    }

    [Fact]
    public async Task DepthReject_MarksSymbolDegraded_AndEmitsFeedStatus()
    {
        // A MARKET_DEPTH_REJECT frame for ES (SymbolID 1).
        var body = new byte[72];
        BitConverter.TryWriteBytes(body.AsSpan(0, 4), 1u); // SymbolID at offset 0 (verify vs Appendix A)
        var size = (ushort)(4 + body.Length);
        var frame = new byte[size];
        BitConverter.GetBytes(size).CopyTo(frame, 0);
        BitConverter.GetBytes(DtcMessageType.MarketDepthReject).CopyTo(frame, 2);
        body.CopyTo(frame, 4);

        // Use an expandable MemoryStream so HandleDepthResetAsync can write the
        // re-subscription request back to the same stream without throwing.
        var ms = new MemoryStream();
        ms.Write(frame, 0, frame.Length);
        ms.Position = 0;
        var adapter = TestAdapterFactory.Create(ms);
        adapter.GetType(); // ensure constructed

        // Drive the read loop; the reject should be dispatched and a FeedStatusEvent emitted.
        await adapter.RunReadLoopAsync(ms, CancellationToken.None);

        var got = new List<MarketDataEvent>();
        while (adapter.Events.TryRead(out var e)) got.Add(e);

        got.OfType<FeedStatusEvent>().Should().ContainSingle(fs => fs.State == FeedHealthState.Degraded);
    }

    private static async Task<List<MarketDataEvent>> DrainAsync(
        System.Threading.Channels.ChannelReader<MarketDataEvent> reader, int expected)
    {
        var list = new List<MarketDataEvent>();
        while (list.Count < expected && await reader.WaitToReadAsync())
            while (list.Count < expected && reader.TryRead(out var e)) list.Add(e);
        return list;
    }
}

internal sealed class FakeDtcConnection : IDtcConnection
{
    private readonly Stream _stream;
    public FakeDtcConnection(Stream stream) => _stream = stream;
    public Task<Stream> ConnectAsync(string host, int port, CancellationToken ct) => Task.FromResult(_stream);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal static class TestAdapterFactory
{
    public static DtcMarketDataAdapter Create(Stream stream)
    {
        var instruments = new List<InstrumentConfig>
        {
            new() { Symbol = "ES", SierraSymbol = "ESU26_FUT_CME", TickSize = 0.25m, DtcSymbolId = 1 },
            new() { Symbol = "NQ", SierraSymbol = "NQU26_FUT_CME", TickSize = 0.25m, DtcSymbolId = 2 },
        };
        var config = new MarketDataConfig
        {
            DepthLevels = 10,
            StalenessMs = 2000,
            MaxSpreadTicks = 8,
            HeartbeatSeconds = 15,
        };
        return new DtcMarketDataAdapter(
            config, instruments,
            new FakeDtcConnection(stream),
            new FakeDelayScheduler(),           // from ReconnectBackoffTests.cs
            new FakeTimeProvider(new DateTimeOffset(2026, 6, 28, 13, 30, 0, TimeSpan.Zero)));
    }

    public static DtcMarketDataAdapter CreateWith(IDtcConnection conn, IDelayScheduler delay)
    {
        var instruments = new List<InstrumentConfig>
        {
            new() { Symbol = "ES", DtcSymbol = "ESU26_FUT_CME", Exchange = "CME", TickSize = 0.25m, DtcSymbolId = 1 },
            new() { Symbol = "NQ", DtcSymbol = "NQU26_FUT_CME", Exchange = "CME", TickSize = 0.25m, DtcSymbolId = 2 },
        };
        var config = new MarketDataConfig
        {
            Host = "127.0.0.1", Port = 11099, DepthLevels = 10,
            StalenessMs = 2000, MaxSpreadTicks = 8, HeartbeatSeconds = 15,
            BackoffBaseMs = 1000, BackoffMaxMs = 30000, BackoffJitterFraction = 0.0, BackoffSeed = 7,
        };
        return new DtcMarketDataAdapter(config, instruments, conn, delay,
            new Microsoft.Extensions.Time.Testing.FakeTimeProvider(
                new DateTimeOffset(2026, 6, 28, 13, 30, 0, TimeSpan.Zero)));
    }
}
