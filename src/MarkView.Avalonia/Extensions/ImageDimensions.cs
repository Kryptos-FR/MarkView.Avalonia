// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Buffers;
using System.Buffers.Binary;

namespace MarkView.Avalonia.Extensions;

/// <summary>
/// Reads the width and height a bitmap claims in its header (PNG, JPEG, GIF, BMP, WebP), without decoding it, so
/// that an image too large to decode is refused before its pixels are allocated: a PNG of a single colour
/// compresses about a thousand times, so a file of 1.5 MB can decode to 1.6 GB.
/// </summary>
internal static class ImageDimensions
{
    /// <summary>The most bytes of a JPEG read in search of its frame header, past its other segments.</summary>
    private const int MaxJpegHeaderSearch = 1024 * 1024;

    /// <summary>The bytes of a stream read first, enough for every header but that of a JPEG with large metadata.</summary>
    private const int FirstHeaderRead = 64 * 1024;

    /// <summary>
    /// The number of pixels the image in <paramref name="data"/> claims, or <c>null</c> when its format is not one
    /// of those read here or its header is cut short.
    /// </summary>
    public static long? PixelCount(ReadOnlySpan<byte> data) => Read(data) is var (width, height) ? (long)width * height : null;

    /// <summary>
    /// The number of pixels the image in <paramref name="stream"/>, which must be seekable, claims, as
    /// <see cref="PixelCount(ReadOnlySpan{byte})"/>; the stream is put back where it was.
    /// </summary>
    public static long? PixelCount(Stream stream)
    {
        if (stream is MemoryStream memory && memory.TryGetBuffer(out var buffer))
            return PixelCount(buffer.AsSpan((int)memory.Position));

        // Most headers are in the first bytes; a JPEG's frame header can follow large metadata segments.
        var start = stream.Position;
        var available = stream.Length - start;
        long? pixels = null;
        foreach (var size in (ReadOnlySpan<int>)[FirstHeaderRead, MaxJpegHeaderSearch])
        {
            var length = (int)Math.Min(size, available);
            var header = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                stream.ReadExactly(header, 0, length);
                pixels = PixelCount(header.AsSpan(0, length));
            }
            finally
            {
                stream.Position = start;
                ArrayPool<byte>.Shared.Return(header);
            }
            if (pixels is not null || length == available)
                break;
        }
        return pixels;
    }

    private static (long Width, long Height)? Read(ReadOnlySpan<byte> data)
    {
        // PNG: signature, then the IHDR chunk, whose data starts with the width and height.
        if (data.Length >= 24 && data[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
            return (BinaryPrimitives.ReadUInt32BigEndian(data[16..]), BinaryPrimitives.ReadUInt32BigEndian(data[20..]));

        // GIF: the logical screen.
        if (data.Length >= 10 && (data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8)))
            return (BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), BinaryPrimitives.ReadUInt16LittleEndian(data[8..]));

        // BMP: the DIB header after the 14-byte file header; a negative height means the rows run top-down.
        if (data.Length >= 26 && data[0] == 'B' && data[1] == 'M')
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(data[14..]) == 12
                ? (BinaryPrimitives.ReadUInt16LittleEndian(data[18..]), BinaryPrimitives.ReadUInt16LittleEndian(data[20..]))
                : (Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(data[18..])), Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(data[22..])));
        }

        if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8)
            return ReadJpeg(data);

        if (data.Length >= 16 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
            return ReadWebP(data);

        return null;
    }

    // The segments after the start-of-image marker, up to the first start-of-frame one, whose header holds the size.
    private static (long Width, long Height)? ReadJpeg(ReadOnlySpan<byte> data)
    {
        var i = 2;
        while (i + 4 <= data.Length)
        {
            if (data[i] != 0xFF)
                return null;
            var marker = data[i + 1];
            // Fill bytes before a marker.
            if (marker == 0xFF)
            {
                i++;
                continue;
            }
            // Markers without a length: restart markers, and TEM.
            if (marker is >= 0xD0 and <= 0xD7 or 0x01)
            {
                i += 2;
                continue;
            }
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 2)..]);
            // SOF0 to SOF15, except DHT (C4), JPG (C8) and DAC (CC): precision, then height, then width.
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                if (i + 9 > data.Length)
                    return null;
                return (BinaryPrimitives.ReadUInt16BigEndian(data[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(data[(i + 5)..]));
            }
            // The scan starts before any frame header: not an image this can read.
            if (marker == 0xDA || length < 2)
                return null;
            i += 2 + length;
        }
        return null;
    }

    // The first chunk after the RIFF header says which kind of WebP it is.
    private static (long Width, long Height)? ReadWebP(ReadOnlySpan<byte> data)
    {
        var chunk = data[12..16];
        // Lossy: the frame header after the start code, 14 bits each.
        if (chunk.SequenceEqual("VP8 "u8) && data.Length >= 30)
            return (BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF);
        // Lossless: after the signature byte, 14 bits each, minus one.
        if (chunk.SequenceEqual("VP8L"u8) && data.Length >= 25)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
            return ((bits & 0x3FFF) + 1, ((bits >> 14) & 0x3FFF) + 1);
        }
        // Extended: the canvas, 24 bits each, minus one.
        if (chunk.SequenceEqual("VP8X"u8) && data.Length >= 30)
            return (ReadUInt24(data[24..]) + 1, ReadUInt24(data[27..]) + 1);
        return null;
    }

    private static long ReadUInt24(ReadOnlySpan<byte> data) => data[0] | data[1] << 8 | data[2] << 16;
}
