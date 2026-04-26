using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.MarketData;
using SignalBot.MarketData.Dtc;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class DtcAdapterReconnectTests
{
    // A connection that hands back a fresh, immediately-EOS stream each connect,
    // then signals after N connects so the supervisor can be stopped.
    private sealed class CountingConnection : IDtcConnection
    {
        private readonly int _maxConnects;
        private readonly CancellationTokenSource _stopAfter;
        public int Connects { get; private set; }
        public CountingConnection(int maxConnects, CancellationTokenSource stopAfter)
        { _maxConnects = maxConnects; _stopAfter = stopAfter; }

        public Task<Stream> ConnectAsync(string host, int port, CancellationToken ct)
        {
            Connects++;
            if (Connects >= _maxConnects) _stopAfter.Cancel();
            // Stream that yields a valid LOGON_RESPONSE(success) then EOS so the
            // read loop returns and triggers a reconnect.
            return Task.FromResult<Stream>(new MemoryStream(LogonSuccessThenEos()));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private static byte[] LogonSuccessThenEos()
        {
            // LOGON_RESPONSE body: ProtocolVersion(i32)@0, Result(i32)@4=Success(1)
            var body = new byte[200];
            BitConverter.TryWriteBytes(body.AsSpan(4, 4), (int)LogonStatus.Success);
            var size = (ushort)(4 + body.Length);
            var frame = new byte[size];
            BitConverter.GetBytes(size).CopyTo(frame, 0);
            BitConverter.GetBytes(DtcMessageType.LogonResponse).CopyTo(frame, 2);
            body.CopyTo(frame, 4);
            return frame;
        }
    }

    [Fact]
    public async Task Supervisor_OnRepeatedDisconnect_UsesExponentialBackoffViaScheduler()
    {
        var stop = new CancellationTokenSource();
        var conn = new CountingConnection(maxConnects: 4, stopAfter: stop);
        var fakeDelay = new FakeDelayScheduler(); // records requested delays (Task 2)

        var adapter = TestAdapterFactory.CreateWith(conn, fakeDelay);

        await adapter.RunSupervisorAsync(new[] { "ES", "NQ" }, stop.Token);

        conn.Connects.Should().BeGreaterThanOrEqualTo(3);
        // First reconnect waits 1s, then 2s, then 4s (jitter 0 in test config).
        fakeDelay.RequestedDelays.Count.Should().BeGreaterThanOrEqualTo(2);
        fakeDelay.RequestedDelays[0].Should().Be(TimeSpan.FromSeconds(1));
        fakeDelay.RequestedDelays[1].Should().Be(TimeSpan.FromSeconds(2));
    }
}
