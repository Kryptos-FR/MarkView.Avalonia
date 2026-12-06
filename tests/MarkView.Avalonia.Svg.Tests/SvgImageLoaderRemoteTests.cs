// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Net;
using System.Text;

using Avalonia.Headless.XUnit;
using Avalonia.Svg.Skia;

using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Tests.Shared;

using Xunit;

namespace MarkView.Avalonia.Svg.Tests;

public sealed class SvgImageLoaderRemoteTests : IDisposable
{
    private static readonly byte[] SvgBytes =
        Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><rect width=\"4\" height=\"4\"/></svg>");

    private int _referenced;

    private readonly LoopbackHttpServer _server;

    public SvgImageLoaderRemoteTests() => _server = new(new Dictionary<string, Action<HttpListenerResponse>>
    {
        ["/referenced.png"] = response =>
        {
            Interlocked.Increment(ref _referenced);
            response.StatusCode = 404;
            response.Close();
        },
        ["/references.svg"] = response => LoopbackHttpServer.Content("image/svg+xml", Referencing(_server!.Url("referenced.png")))(response),
        ["/icon.svg"] = LoopbackHttpServer.Content("image/svg+xml", SvgBytes),
        ["/not-svg"] = LoopbackHttpServer.Content("text/plain", Encoding.UTF8.GetBytes("hello world")),
        ["/truncated.svg"] = LoopbackHttpServer.Truncated(SvgBytes[..10]),
    });

    private readonly SvgImageLoader _loader = new();

    public void Dispose() => _server.Dispose();

    [Fact]
    public async Task Server_serves_routes_and_404s_unknown_paths()
    {
        using var client = new HttpClient();
        Assert.Equal(SvgBytes, await client.GetByteArrayAsync(_server.Url("icon.svg"), TestContext.Current.CancellationToken));
        var missing = await client.GetAsync(_server.Url("missing"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [AvaloniaFact]
    public async Task Remote_svg_is_loaded_into_an_SvgImage()
    {
        var image = await _loader.LoadAsync(_server.Url("icon.svg"), TestContext.Current.CancellationToken);

        var svg = Assert.IsType<SvgImage>(image);
        Assert.NotNull(svg.Source);
        // Saved as its own file.
        Assert.Equal(SvgBytes, ImageExport.GetSvg(svg));
    }

    private static byte[] Referencing(string url) => Encoding.UTF8.GetBytes(
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\">"
        + $"<image href=\"{url}\" width=\"4\" height=\"4\"/><use href=\"{url}#x\"/><rect width=\"4\" height=\"4\"/></svg>");

    [AvaloniaFact]
    public async Task An_svg_data_image_does_not_load_what_it_references()
    {
        var url = "data:image/svg+xml;base64," + Convert.ToBase64String(Referencing(_server.Url("referenced.png")));

        var image = await _loader.LoadAsync(url, TestContext.Current.CancellationToken);

        Assert.NotNull(Assert.IsType<SvgImage>(image).Source?.Picture);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(0, _referenced);
    }

    [AvaloniaFact]
    public async Task A_remote_svg_does_not_load_what_it_references_and_is_saved_as_served()
    {
        var image = await _loader.LoadAsync(_server.Url("references.svg"), TestContext.Current.CancellationToken);

        var svg = Assert.IsType<SvgImage>(image);
        Assert.NotNull(svg.Source?.Picture);
        Assert.Equal(Referencing(_server.Url("referenced.png")), ImageExport.GetSvg(svg));
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(0, _referenced);
    }

    [AvaloniaTheory]
    [InlineData("missing.svg")]
    [InlineData("not-svg")]
    [InlineData("truncated.svg")]
    public async Task Remote_failures_return_null_so_the_bitmap_loader_can_try(string path)
    {
        Assert.Null(await _loader.LoadAsync(_server.Url(path), TestContext.Current.CancellationToken));
    }
}
