// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Buffers.Binary;

using MarkView.Avalonia.Extensions;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer.Extensions;

/// <summary>
/// The size an image claims in its header, read before it is decoded (<see cref="ImageDimensions"/>).
/// </summary>
public class ImageDimensionsTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(20_000, 20_000)]
    [InlineData(uint.MaxValue, 2)]
    public void A_png_claims_the_size_of_its_header_chunk(uint width, uint height) =>
        Assert.Equal((long)width * height, ImageDimensions.PixelCount(Png(width, height)));

    [Fact]
    public void A_gif_claims_its_logical_screen()
    {
        Assert.Equal(300L * 200, ImageDimensions.PixelCount(Gif("GIF89a", 300, 200)));
        Assert.Equal(65_535L * 65_535, ImageDimensions.PixelCount(Gif("GIF87a", 65_535, 65_535)));
    }

    [Fact]
    public void A_bmp_claims_its_info_header_size_whichever_way_its_rows_run()
    {
        Assert.Equal(640L * 480, ImageDimensions.PixelCount(Bmp(640, 480)));
        Assert.Equal(640L * 480, ImageDimensions.PixelCount(Bmp(640, -480)));
        Assert.Equal(640L * 480, ImageDimensions.PixelCount(Bmp(-640, 480)));
    }

    [Fact]
    public void An_os2_bmp_claims_its_core_header_size()
    {
        var bmp = new byte[26];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(14), 12);
        BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(18), 300);
        BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(20), 40_000);

        Assert.Equal(300L * 40_000, ImageDimensions.PixelCount(bmp));
    }

    [Theory]
    [InlineData(0xC0)]
    [InlineData(0xC1)]
    [InlineData(0xC2)]
    [InlineData(0xCF)]
    public void A_jpeg_claims_the_size_of_its_frame_header(byte frameMarker) =>
        Assert.Equal(4000L * 3000, ImageDimensions.PixelCount(Jpeg(frameMarker, 4000, 3000, metadata: 100)));

    [Fact]
    public void A_jpeg_frame_header_is_found_past_large_metadata_fill_bytes_and_markers_without_length()
    {
        var jpeg = new List<byte> { 0xFF, 0xD8, 0xFF, 0xFF, 0xFF, 0xD0, 0xFF, 0x01 };
        jpeg.AddRange(Jpeg(0xC0, 65_535, 65_535, metadata: 600_000).Skip(2));

        Assert.Equal(65_535L * 65_535, ImageDimensions.PixelCount(jpeg.ToArray()));
    }

    [Theory]
    [InlineData(0xC4)]
    [InlineData(0xC8)]
    [InlineData(0xCC)]
    public void Jpeg_tables_are_not_taken_for_a_frame_header(byte marker)
    {
        // A table segment that would read as a huge frame, then the real frame.
        byte[] table = [0xFF, marker, 0x00, 0x07, 0x08, 0xFF, 0xFF, 0xFF, 0xFF];
        var jpeg = new List<byte> { 0xFF, 0xD8 };
        jpeg.AddRange(table);
        jpeg.AddRange(Jpeg(0xC0, 10, 20, metadata: 0).Skip(2));

        Assert.Equal(200L, ImageDimensions.PixelCount(jpeg.ToArray()));
    }

    [Fact]
    public void A_jpeg_whose_scan_comes_before_any_frame_claims_nothing()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x08, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0x03];

        Assert.Null(ImageDimensions.PixelCount(jpeg));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0x00, 0xC0, 0x00, 0x11 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x01, 0x00, 0x00 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0xFF })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x00, 0x00 })]
    public void A_broken_or_cut_jpeg_claims_nothing(byte[] jpeg) =>
        Assert.Null(ImageDimensions.PixelCount(jpeg));

    [Fact]
    public void A_lossy_webp_claims_14_bits_each_way()
    {
        var webp = WebP("VP8 ", 30);
        BinaryPrimitives.WriteUInt16LittleEndian(webp.AsSpan(26), 0xC000 | 16_383);
        BinaryPrimitives.WriteUInt16LittleEndian(webp.AsSpan(28), 0x4000 | 1000);

        Assert.Equal(16_383L * 1000, ImageDimensions.PixelCount(webp));
    }

    [Fact]
    public void A_lossless_webp_claims_14_bits_each_way_plus_one()
    {
        var webp = WebP("VP8L", 25);
        BinaryPrimitives.WriteUInt32LittleEndian(webp.AsSpan(21), 0xF000_0000 | (uint)(1999 << 14) | 2999);

        Assert.Equal(3000L * 2000, ImageDimensions.PixelCount(webp));
    }

    [Fact]
    public void An_extended_webp_claims_its_canvas_24_bits_each_way_plus_one()
    {
        var webp = WebP("VP8X", 30);
        webp[24] = 0xFF; webp[25] = 0xFF; webp[26] = 0x0F;
        webp[27] = 0x01; webp[28] = 0x02; webp[29] = 0x03;

        Assert.Equal(0x10_0000L * 0x03_0202, ImageDimensions.PixelCount(webp));
    }

    [Theory]
    [InlineData("VP8 ", 29)]
    [InlineData("VP8L", 24)]
    [InlineData("VP8X", 29)]
    [InlineData("ALPH", 40)]
    public void A_cut_or_unknown_webp_claims_nothing(string chunk, int length) =>
        Assert.Null(ImageDimensions.PixelCount(WebP(chunk, length)));

    public static TheoryData<byte[]> Unknown => new()
    {
        Array.Empty<byte>(),
        "<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray(),
        Png(10, 10)[..23],
        Gif("GIF89a", 10, 10)[..9],
        Gif("GIF90a", 10, 10),
        Bmp(10, 10)[..25],
        "RIFF\0\0\0\0WAVEfmt "u8.ToArray(),
        new byte[] { 0xFF, 0xD8, 0xFF },
    };

    [Theory]
    [MemberData(nameof(Unknown))]
    public void An_unknown_or_cut_format_claims_nothing(byte[] data) =>
        Assert.Null(ImageDimensions.PixelCount(data));

    [Fact]
    public void A_stream_is_read_from_its_position_and_put_back_there()
    {
        var bytes = new byte[] { 1, 2, 3 }.Concat(Png(30, 40)).Concat(new byte[100]).ToArray();
        using var stream = new UnbufferedStream(bytes) { Position = 3 };

        Assert.Equal(1200L, ImageDimensions.PixelCount(stream));
        Assert.Equal(3, stream.Position);
    }

    [Fact]
    public void A_memory_stream_is_read_from_its_position()
    {
        var bytes = new byte[] { 1, 2, 3 }.Concat(Png(30, 40)).ToArray();
        using var stream = new MemoryStream(bytes, 0, bytes.Length, writable: false, publiclyVisible: true) { Position = 3 };

        Assert.Equal(1200L, ImageDimensions.PixelCount(stream));
        Assert.Equal(3, stream.Position);
    }

    [Fact]
    public void A_stream_jpeg_frame_header_past_the_first_read_is_found()
    {
        using var stream = new UnbufferedStream(Jpeg(0xC2, 50_000, 40_000, metadata: 200_000));

        Assert.Equal(50_000L * 40_000, ImageDimensions.PixelCount(stream));
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void A_stream_jpeg_frame_header_past_a_megabyte_is_not_looked_for()
    {
        using var stream = new UnbufferedStream(Jpeg(0xC0, 50_000, 40_000, metadata: 1_100_000));

        Assert.Null(ImageDimensions.PixelCount(stream));
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void A_short_stream_of_an_unknown_format_claims_nothing()
    {
        using var stream = new UnbufferedStream("not an image"u8.ToArray());

        Assert.Null(ImageDimensions.PixelCount(stream));
        Assert.Equal(0, stream.Position);
    }

    internal static byte[] Png(uint width, uint height)
    {
        var png = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(png, 0);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), height);
        png[24] = 8;
        png[25] = 6;
        return png;
    }

    private static byte[] Gif(string signature, ushort width, ushort height)
    {
        var gif = new byte[13];
        System.Text.Encoding.ASCII.GetBytes(signature).CopyTo(gif, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6), width);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8), height);
        return gif;
    }

    private static byte[] Bmp(int width, int height)
    {
        var bmp = new byte[54];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), height);
        return bmp;
    }

    // Start of image, an APP1 segment of about `metadata` bytes in segments of at most 65,535, then a frame header.
    private static byte[] Jpeg(byte frameMarker, ushort width, ushort height, int metadata)
    {
        var jpeg = new List<byte> { 0xFF, 0xD8 };
        while (metadata > 0)
        {
            var length = Math.Min(metadata, 65_533);
            jpeg.AddRange([0xFF, 0xE1, (byte)((length + 2) >> 8), (byte)(length + 2)]);
            jpeg.AddRange(new byte[length]);
            metadata -= length;
        }
        jpeg.AddRange([0xFF, frameMarker, 0x00, 0x11, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 0x03]);
        jpeg.AddRange(new byte[9]);
        return [.. jpeg];
    }

    private static byte[] WebP(string chunk, int length)
    {
        var webp = new byte[length];
        "RIFF"u8.CopyTo(webp);
        "WEBP"u8.CopyTo(webp.AsSpan(8));
        System.Text.Encoding.ASCII.GetBytes(chunk).CopyTo(webp, 12);
        return webp;
    }

    // A seekable stream that is not a MemoryStream, like a file.
    private sealed class UnbufferedStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
