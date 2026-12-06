// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

using MarkView.Avalonia.Extensions;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer.Extensions;

public class BitmapImageLoaderTests
{
    private readonly BitmapImageLoader _loader = new();

    // CanLoad — synchronous, no Avalonia context needed

    [Fact]
    public void CanLoad_empty_string_returns_false() =>
        Assert.False(_loader.CanLoad(""));

    [Fact]
    public void CanLoad_avares_url_returns_true() =>
        Assert.True(_loader.CanLoad("avares://MyAssembly/Assets/logo.png"));

    [Fact]
    public void CanLoad_data_image_url_returns_true() =>
        Assert.True(_loader.CanLoad("data:image/png;base64,abc123"));

    [Fact]
    public void CanLoad_http_url_returns_true() =>
        Assert.True(_loader.CanLoad("http://example.com/image.png"));

    [Fact]
    public void CanLoad_https_url_returns_true() =>
        Assert.True(_loader.CanLoad("https://example.com/image.png"));

    [Fact]
    public void CanLoad_file_url_returns_true() =>
        Assert.True(_loader.CanLoad("file:///C:/images/photo.png"));

    // A resource resolver may open any scheme.
    [Fact]
    public void CanLoad_custom_scheme_url_returns_true() =>
        Assert.True(_loader.CanLoad("zip://manual/images/photo.png"));

    [Fact]
    public void CanLoad_data_uri_that_is_not_an_image_returns_false() =>
        Assert.False(_loader.CanLoad("data:text/plain,hello"));

    [Fact]
    public void CanLoad_relative_path_returns_false() =>
        Assert.False(_loader.CanLoad("images/photo.png"));

    // LoadAsync — data URI path (Avalonia Bitmap needs platform)

    [AvaloniaFact]
    public async Task LoadAsync_base64_data_uri_returns_Bitmap()
    {
        var dataUri = CreatePngDataUri();
        var result = await _loader.LoadAsync(dataUri);
        Assert.NotNull(result);
        Assert.IsType<Bitmap>(result);
    }

    // LoadAsync — non-URI string returns null without any network call

    [Fact]
    public async Task LoadAsync_non_absolute_url_returns_null()
    {
        var result = await _loader.LoadAsync("relative/path.png", TestContext.Current.CancellationToken);
        Assert.Null(result);
    }

    // LoadAsync — cancelled token propagates as OperationCanceledException

    [Fact]
    public async Task LoadAsync_cancelled_token_throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _loader.LoadAsync("http://localhost/image.png", cts.Token));
    }

    // DecodeDataUri — decoding correctness (headless Bitmap accepts any bytes, so test the decoder directly)

    [Fact]
    public void DecodeDataUri_decodes_base64_payload() =>
        Assert.Equal(new byte[] { 1, 2, 3 }, DataUri.Decode("data:image/png;base64,AQID"));

    [Fact]
    public void DecodeDataUri_base64_marker_is_case_insensitive() =>
        Assert.Equal(new byte[] { 1, 2, 3 }, DataUri.Decode("data:image/png;BASE64,AQID"));

    [Fact]
    public void DecodeDataUri_decodes_url_encoded_ascii_payload() =>
        Assert.Equal("<svg/>"u8.ToArray(), DataUri.Decode("data:image/svg+xml,%3Csvg%2F%3E"));

    [Fact]
    public void DecodeDataUri_decodes_url_encoded_payload_as_utf8() =>
        Assert.Equal(new byte[] { 0xC3, 0xA9 }, DataUri.Decode("data:text/plain,%C3%A9"));

    [Fact]
    public void DecodeDataUri_without_comma_returns_empty() =>
        Assert.Empty(DataUri.Decode("data:image/png;base64"));

    [Theory]
    [InlineData("data:image/png;base64,AQIDBA==", new byte[] { 1, 2, 3, 4 })]
    [InlineData("data:image/png;base64,AQIDBAU=", new byte[] { 1, 2, 3, 4, 5 })]
    [InlineData("data:image/png;base64,AQ ID", new byte[] { 1, 2, 3 })]
    [InlineData("data:image/png;base64,AQID    ", new byte[] { 1, 2, 3 })]
    [InlineData("data:image/png;base64,", new byte[0])]
    public void DecodeDataUri_decodes_padded_and_spaced_base64(string uri, byte[] expected) =>
        Assert.Equal(expected, DataUri.Decode(uri));

    [Theory]
    [InlineData(300_000)]
    [InlineData(300_001)]
    [InlineData(300_002)]
    public void DecodeDataUri_decodes_base64_without_copying_the_payload(int length)
    {
        var expected = new byte[length];
        new Random(length).NextBytes(expected);
        var uri = "data:image/png;base64," + Convert.ToBase64String(expected);
        DataUri.Decode("data:image/png;base64,AQID");

        var before = GC.GetAllocatedBytesForCurrentThread();
        var bytes = DataUri.Decode(uri);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(expected, bytes);
        // Only the decoded bytes: a copy of the payload alone would take two bytes per character.
        Assert.InRange(allocated, length, length + 1024);
    }

    [Theory]
    [InlineData("data:image/png;base64,AQI*")]
    [InlineData("data:image/png;base64,A")]
    public void DecodeDataUri_rejects_invalid_base64(string uri) =>
        Assert.Throws<FormatException>(() => DataUri.Decode(uri));

    [Fact]
    public void DecodeDataUri_with_comma_at_start_decodes_the_payload() =>
        Assert.Equal("abc"u8.ToArray(), DataUri.Decode(",abc"));

    // LoadAsync — avares resource

    [AvaloniaFact]
    public async Task LoadAsync_avares_resource_returns_Bitmap()
    {
        var result = await _loader.LoadAsync("avares://MarkView.Avalonia.Tests/TestAssets/pixel.png", TestContext.Current.CancellationToken);

        Assert.IsType<Bitmap>(result);
    }

    // LoadAsync — through a resource resolver

    [AvaloniaFact]
    public async Task LoadAsync_reads_a_non_seekable_stream_from_the_resolver()
    {
        using var asset = AssetLoader.Open(new Uri("avares://MarkView.Avalonia.Tests/TestAssets/pixel.png"));
        using var bytes = new MemoryStream();
        asset.CopyTo(bytes);
        var resolver = new StreamResolver(() => new NonSeekableStream(new MemoryStream(bytes.ToArray())));

        var result = await _loader.LoadAsync("zip://manual/pixel.png", resolver, TestContext.Current.CancellationToken);

        Assert.IsType<Bitmap>(result);
    }

    [Fact]
    public async Task LoadAsync_returns_null_when_the_resolver_opens_nothing()
    {
        var result = await _loader.LoadAsync("zip://manual/pixel.png", new StreamResolver(() => null), TestContext.Current.CancellationToken);

        Assert.Null(result);
    }

    // LoadAsync — pixel budget (MarkdownViewerDefaults.MaxImagePixels), read from the header before decoding

    [AvaloniaTheory]
    [InlineData(8192u, 8193u)]
    [InlineData(20_000u, 20_000u)]
    public async Task LoadAsync_refuses_a_data_uri_image_larger_than_the_pixel_budget(uint width, uint height)
    {
        var uri = "data:image/png;base64," + Convert.ToBase64String(ImageDimensionsTests.Png(width, height));

        Assert.Null(await _loader.LoadAsync(uri, TestContext.Current.CancellationToken));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadAsync_refuses_a_resolved_image_larger_than_the_pixel_budget(bool seekable)
    {
        var png = ImageDimensionsTests.Png(8192, 8193);
        var resolver = new StreamResolver(() => seekable ? new MemoryStream(png) : new NonSeekableStream(new MemoryStream(png)));

        Assert.Null(await _loader.LoadAsync("zip://manual/huge.png", resolver, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_pixel_budget_is_64_megapixels_by_default_and_must_be_positive()
    {
        Assert.Equal(64L * 1024 * 1024, MarkdownViewerDefaults.MaxImagePixels);
        Assert.Throws<ArgumentOutOfRangeException>(() => MarkdownViewerDefaults.MaxImagePixels = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => MarkdownViewerDefaults.MaxImagePixels = -1);
        Assert.Equal(64L * 1024 * 1024, MarkdownViewerDefaults.MaxImagePixels);
    }

    // The headless platform's bitmaps take any bytes, so a header alone shows what reaches the decoder.
    [AvaloniaFact]
    public async Task LoadAsync_decodes_an_image_exactly_at_the_pixel_budget()
    {
        var png = ImageDimensionsTests.Png(8192, 8192);

        var result = await _loader.LoadAsync("zip://manual/large.png", new StreamResolver(() => new MemoryStream(png)), TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    // Helpers

    private sealed class StreamResolver(Func<Stream?> open) : IResourceResolver
    {
        public Task<Stream?> OpenAsync(Uri uri, CancellationToken cancellationToken = default) => Task.FromResult(open());
    }

    // A network stream, say: readable once, from the start.
    private sealed class NonSeekableStream(Stream inner) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }

    private static string CreatePngDataUri()
    {
        var wb = new WriteableBitmap(new PixelSize(1, 1), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var ms = new MemoryStream();
        wb.Save(ms, PngBitmapEncoderOptions.Default);
        return $"data:image/png;base64,{Convert.ToBase64String(ms.ToArray())}";
    }
}
