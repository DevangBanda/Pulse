using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SignalBot.MarketData.Dtc;

/// <summary>A parsed DTC frame: message Type + the body bytes after the header.</summary>
public readonly record struct DtcFrame(ushort Type, ReadOnlyMemory<byte> Body);

/// <summary>
/// Reads length-prefixed DTC binary frames off a stream. Header is
/// [uint16 Size][uint16 Type] little-endian; Size includes the 4-byte header.
/// Handles partial reads. Returns null at clean end-of-stream.
/// </summary>
public sealed class DtcMessageReader
{
    private readonly Stream _stream;
    private readonly byte[] _header = new byte[DtcConstants.HeaderSize];

    public DtcMessageReader(Stream stream) => _stream = stream ?? throw new ArgumentNullException(nameof(stream));

    public async ValueTask<DtcFrame?> ReadFrameAsync(CancellationToken ct)
    {
        if (!await ReadExactAsync(_header, 0, _header.Length, ct).ConfigureAwait(false))
            return null; // clean EOS before any header byte

        var size = BinaryPrimitives.ReadUInt16LittleEndian(_header.AsSpan(0, 2));
        var type = BinaryPrimitives.ReadUInt16LittleEndian(_header.AsSpan(2, 2));
        if (size < DtcConstants.HeaderSize)
            throw new InvalidDataException($"DTC frame Size {size} < header size {DtcConstants.HeaderSize}.");

        var bodyLen = size - DtcConstants.HeaderSize;
        if (bodyLen == 0)
            return new DtcFrame(type, ReadOnlyMemory<byte>.Empty);

        var body = new byte[bodyLen];
        if (!await ReadExactAsync(body, 0, bodyLen, ct).ConfigureAwait(false))
            throw new EndOfStreamException("DTC stream ended mid-frame body.");

        return new DtcFrame(type, body);
    }

    /// <summary>Reads exactly count bytes; returns false only on EOS before byte 1.</summary>
    private async ValueTask<bool> ReadExactAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        var read = 0;
        while (read < count)
        {
            var n = await _stream.ReadAsync(buffer.AsMemory(offset + read, count - read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                if (read == 0) return false;          // clean EOS at a frame boundary
                throw new EndOfStreamException("DTC stream ended mid-read.");
            }
            read += n;
        }
        return true;
    }
}
