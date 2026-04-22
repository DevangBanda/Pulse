using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using SignalBot.MarketData.Dtc;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class DtcMessageReaderTests
{
    private static byte[] Frame(ushort type, byte[] body)
    {
        var size = (ushort)(4 + body.Length);
        var buf = new byte[size];
        BitConverter.GetBytes(size).CopyTo(buf, 0); // little-endian Size
        BitConverter.GetBytes(type).CopyTo(buf, 2); // little-endian Type
        body.CopyTo(buf, 4);
        return buf;
    }

    [Fact]
    public async Task ReadFrameAsync_ReturnsTypeAndBody_ForTwoBackToBackFrames()
    {
        var stream = new MemoryStream();
        var f1 = Frame(107, new byte[] { 1, 2, 3, 4 });
        var f2 = Frame(108, new byte[] { 9, 8 });
        stream.Write(f1); stream.Write(f2);
        stream.Position = 0;

        var reader = new DtcMessageReader(stream);

        var a = await reader.ReadFrameAsync(CancellationToken.None);
        a.Should().NotBeNull();
        a!.Value.Type.Should().Be(107);
        a.Value.Body.ToArray().Should().Equal(1, 2, 3, 4);

        var b = await reader.ReadFrameAsync(CancellationToken.None);
        b!.Value.Type.Should().Be(108);
        b.Value.Body.ToArray().Should().Equal(9, 8);

        var end = await reader.ReadFrameAsync(CancellationToken.None);
        end.Should().BeNull(); // clean EOS
    }

    private sealed class DripStream : Stream
    {
        private readonly byte[] _data; private int _pos;
        public DripStream(byte[] data) => _data = data;
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= _data.Length) return 0;
            buffer[offset] = _data[_pos++]; return 1; // one byte per call
        }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => _data.Length; public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { } public override long Seek(long o, SeekOrigin r) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ReadFrameAsync_HandlesByteAtATimePartialReads()
    {
        var frame = Frame(122, new byte[] { 5, 6, 7 });
        var reader = new DtcMessageReader(new DripStream(frame));

        var f = await reader.ReadFrameAsync(CancellationToken.None);
        f!.Value.Type.Should().Be(122);
        f.Value.Body.ToArray().Should().Equal(5, 6, 7);
    }
}
