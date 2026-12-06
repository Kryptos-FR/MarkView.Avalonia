// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Text;

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Svg.Skia;

using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Tests.Shared;

using SkiaSharp;

using Xunit;

namespace MarkView.Avalonia.Svg.Tests;

/// <summary>
/// An SVG a document shows draws the images it references from other files when the document may load them.
/// </summary>
public class SvgImageLoaderDocumentImagesTests
{
    private static readonly byte[] Svg = Encoding.UTF8.GetBytes(
        "<svg xmlns='http://www.w3.org/2000/svg' width='4' height='4'><image href='red.png' width='4' height='4'/></svg>");

    private static byte[] RedPng()
    {
        using var red = new SKBitmap(4, 4);
        red.Erase(SKColors.Red);
        using var png = red.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static MapResolver Files() => new(new()
    {
        ["zip://manual/a.svg"] = Svg,
        ["zip://manual/red.png"] = RedPng(),
    });

    private static SKColor Centre(SvgImage image)
    {
        using var drawn = new SKBitmap(4, 4);
        using (var canvas = new SKCanvas(drawn))
            canvas.DrawPicture(image.Source!.Picture!);
        return drawn.GetPixel(2, 2);
    }

    [AvaloniaFact]
    public async Task An_svg_in_a_document_draws_the_image_it_references_and_is_saved_as_read()
    {
        var files = Files();

        var image = await new SvgImageLoader().LoadAsync("zip://manual/a.svg", new DocumentImageResources(files, null, null),
            TestContext.Current.CancellationToken);

        var svg = Assert.IsType<SvgImage>(image);
        Assert.Equal(SKColors.Red, Centre(svg));
        Assert.Equal(Svg, ImageExport.GetSvg(svg));
        Assert.Equal([new Uri("zip://manual/a.svg"), new Uri("zip://manual/red.png")], files.Requests);
    }

    [AvaloniaFact]
    public async Task An_svg_loaded_outside_a_document_reads_nothing_else()
    {
        var files = Files();

        var image = await new SvgImageLoader().LoadAsync("zip://manual/a.svg", files, TestContext.Current.CancellationToken);

        Assert.NotEqual(SKColors.Red, Centre(Assert.IsType<SvgImage>(image)));
        Assert.Equal([new Uri("zip://manual/a.svg")], files.Requests);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_viewer_reads_an_svg_image_reference_unless_its_url_transform_drops_it(bool drop)
    {
        var files = Files();
        var viewer = new MarkdownViewer
        {
            IsLazyRenderingEnabled = false,
            ResourceResolver = files,
            UrlTransform = (url, _) => drop && url.EndsWith(".png", StringComparison.Ordinal) ? null : url,
        };
        viewer.UseSvg();
        viewer.Markdown = "![a](zip://manual/a.svg)";
        var window = new Window { Width = 400, Height = 300, Content = viewer };
        window.Show();
        try
        {
            var image = ((Control)viewer.Content!).GetLogicalDescendants().OfType<Image>().Single();
            await AsyncTestHelpers.WaitUntilAsync(() => image.Source is SvgImage);

            Assert.Equal(!drop, Centre((SvgImage)image.Source!) == SKColors.Red);
            Assert.Equal(!drop, files.Requests.Contains(new Uri("zip://manual/red.png")));
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class MapResolver(Dictionary<string, byte[]> resources) : IResourceResolver
    {
        public List<Uri> Requests { get; } = [];

        public Task<Stream?> OpenAsync(Uri uri, CancellationToken cancellationToken = default)
        {
            lock (Requests)
                Requests.Add(uri);
            return Task.FromResult<Stream?>(resources.TryGetValue(uri.AbsoluteUri, out var bytes) ? new MemoryStream(bytes) : null);
        }
    }
}
