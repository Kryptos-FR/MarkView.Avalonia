// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Text;
using System.Xml.Linq;

using MarkView.Avalonia.Extensions;

using Xunit;

namespace MarkView.Avalonia.Svg.Tests;

/// <summary>
/// The images an SVG draws from other files, loaded under the document's rules and written into it
/// (<see cref="SvgImages"/>).
/// </summary>
public class SvgImagesTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static readonly Uri Location = new("zip://manual/img/a.svg");

    private static string Svg(string content) =>
        $"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='4' height='4'>{content}</svg>";

    private static async Task<XDocument> EmbedAsync(string svg, MapResolver resolver, Uri? location = null, MarkdownUrlTransform? transform = null,
        Uri? document = null) =>
        XDocument.Parse(Encoding.UTF8.GetString(await SvgImages.EmbedAsync(Encoding.UTF8.GetBytes(svg), location ?? Location,
            new DocumentImageResources(resolver, transform, document), TestContext.Current.CancellationToken)));

    private static string[] Hrefs(XDocument svg) =>
        svg.Descendants().Select(e => (string?)e.Attribute("href") ?? (string?)e.Attribute(XNamespace.Get("http://www.w3.org/1999/xlink") + "href"))
            .OfType<string>().ToArray();

    private static string PngData => "data:image/png;base64," + Convert.ToBase64String(Png);

    [Theory]
    [InlineData("<image href='b.png'/>")]
    [InlineData("<image xlink:href='b.png'/>")]
    [InlineData("<image href=' ../img/b.png '/>")]
    [InlineData("<image href='zip://manual/img/b.png'/>")]
    public async Task An_image_is_read_relative_to_the_svg_and_written_in(string content)
    {
        var resolver = new MapResolver(new() { ["zip://manual/img/b.png"] = Png });

        var svg = await EmbedAsync(Svg(content), resolver);

        Assert.Equal([PngData], Hrefs(svg));
        Assert.Equal([new Uri("zip://manual/img/b.png")], resolver.Requests);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [InlineData(new byte[] { 0x42, 0x4D, 0, 0 }, "image/bmp")]
    public async Task A_bitmap_is_written_in_with_its_type(byte[] bitmap, string type)
    {
        var svg = await EmbedAsync(Svg("<image href='b'/>"), new MapResolver(new() { ["zip://manual/img/b"] = bitmap }));

        Assert.Equal([$"data:{type};base64,{Convert.ToBase64String(bitmap)}"], Hrefs(svg));
    }

    [Fact]
    public async Task An_svg_without_images_from_other_files_is_kept_as_it_is()
    {
        var bytes = Encoding.UTF8.GetBytes(Svg($"<image href='{PngData}'/><image href='#x'/><use href='other.svg#x'/><rect id='x'/>"));
        var resolver = new MapResolver([]);

        var result = await SvgImages.EmbedAsync(bytes, Location, new DocumentImageResources(resolver, null, null), TestContext.Current.CancellationToken);

        Assert.Same(bytes, result);
        Assert.Empty(resolver.Requests);
    }

    [Fact]
    public async Task An_svg_that_names_no_image_is_kept_without_being_parsed()
    {
        // Not even well-formed: it is not read here, but by Svg.Skia, which then fails on it.
        var bytes = "<svg><rect></svg>"u8.ToArray();

        Assert.Same(bytes, await SvgImages.EmbedAsync(bytes, Location, new DocumentImageResources(new MapResolver([]), null, null), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_malformed_svg_that_names_an_image_is_refused()
    {
        var bytes = "<svg><image href='b.png'></svg>"u8.ToArray();

        await Assert.ThrowsAsync<System.Xml.XmlException>(() =>
            SvgImages.EmbedAsync(bytes, Location, new DocumentImageResources(new MapResolver([]), null, null), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Only_images_are_loaded_and_references_inside_the_svg_are_kept()
    {
        var resolver = new MapResolver(new() { ["zip://manual/img/b.png"] = Png });

        var svg = await EmbedAsync(Svg("<image href='b.png'/><use href='other.svg#x'/><image href='#x'/><rect id='x'/>"), resolver);

        Assert.Equal([PngData, "other.svg#x", "#x"], Hrefs(svg));
        Assert.Equal([new Uri("zip://manual/img/b.png")], resolver.Requests);
    }

    [Fact]
    public async Task An_image_drawn_twice_is_read_once()
    {
        var resolver = new MapResolver(new() { ["zip://manual/img/b.png"] = Png });

        var svg = await EmbedAsync(Svg("<image href='b.png'/><g><image href='b.png'/></g>"), resolver);

        Assert.Equal([PngData, PngData], Hrefs(svg));
        Assert.Single(resolver.Requests);
    }

    [Fact]
    public async Task An_image_that_cannot_be_read_is_left_out()
    {
        var resolver = new MapResolver(new() { ["zip://manual/img/text"] = "not an image"u8.ToArray() });

        var svg = await EmbedAsync(Svg("<image href='missing.png'/><image href='text'/>"), resolver);

        Assert.Empty(Hrefs(svg));
        Assert.Equal(2, svg.Descendants(XNamespace.Get("http://www.w3.org/2000/svg") + "image").Count());
    }

    [Fact]
    public async Task An_image_the_transform_drops_is_left_out_without_being_read()
    {
        var resolver = new MapResolver(new() { ["zip://manual/img/b.png"] = Png });

        var svg = await EmbedAsync(Svg("<image href='b.png'/>"), resolver, transform: (_, _) => null);

        Assert.Empty(Hrefs(svg));
        Assert.Empty(resolver.Requests);
    }

    [Fact]
    public async Task An_image_is_read_from_where_the_transform_sends_it()
    {
        var resolver = new MapResolver(new() { ["zip://mirror/b.png"] = Png });

        var svg = await EmbedAsync(Svg("<image href='b.png'/>"), resolver, transform: (url, _) => url.Replace("manual/img", "mirror"));

        Assert.Equal([PngData], Hrefs(svg));
    }

    [Fact]
    public async Task A_file_image_is_left_out_of_an_svg_in_a_web_document()
    {
        var resolver = new MapResolver(new() { ["file:///home/me/b.png"] = Png });

        var svg = await EmbedAsync(Svg("<image href='file:///home/me/b.png'/>"), resolver, document: new Uri("https://example.com/doc.md"));

        Assert.Empty(Hrefs(svg));
        Assert.Empty(resolver.Requests);
    }

    [Fact]
    public async Task A_data_svg_reads_only_absolute_images()
    {
        var resolver = new MapResolver(new() { ["zip://manual/b.png"] = Png });
        var bytes = Encoding.UTF8.GetBytes(Svg("<image href='b.png'/><image href='zip://manual/b.png'/>"));

        var result = await SvgImages.EmbedAsync(bytes, null, new DocumentImageResources(resolver, null, null), TestContext.Current.CancellationToken);

        Assert.Equal([PngData], Hrefs(XDocument.Parse(Encoding.UTF8.GetString(result))));
        Assert.Equal([new Uri("zip://manual/b.png")], resolver.Requests);
    }

    [Fact]
    public async Task An_svg_image_has_its_own_images_read_relative_to_it()
    {
        var resolver = new MapResolver(new()
        {
            ["zip://manual/icons/b.svg"] = Encoding.UTF8.GetBytes(Svg("<image href='c.png'/>")),
            ["zip://manual/icons/c.png"] = Png,
        });

        var svg = await EmbedAsync(Svg("<image href='../icons/b.svg'/>"), resolver);

        var nested = Assert.Single(Hrefs(svg));
        Assert.StartsWith("data:image/svg+xml;base64,", nested);
        var inner = XDocument.Parse(Encoding.UTF8.GetString(DataUri.Decode(nested)));
        Assert.Equal([PngData], Hrefs(inner));
    }

    [Fact]
    public async Task Svg_images_are_read_four_levels_deep()
    {
        var files = new Dictionary<string, byte[]>();
        for (var i = 1; i <= 5; i++)
            files[$"zip://manual/img/{i}.svg"] = Encoding.UTF8.GetBytes(Svg($"<image href='{i + 1}.svg'/>"));

        var svg = await EmbedAsync(Svg("<image href='1.svg'/>"), new MapResolver(files));

        var depth = 0;
        for (var hrefs = Hrefs(svg); hrefs.Length > 0; hrefs = Hrefs(XDocument.Parse(Encoding.UTF8.GetString(DataUri.Decode(hrefs[0])))))
            depth++;
        Assert.Equal(SvgImages.MaxDepth - 1, depth);
    }

    [Fact]
    public async Task At_most_32_images_are_read_for_an_svg_and_the_svg_images_it_draws()
    {
        var files = new Dictionary<string, byte[]>();
        var images = string.Concat(Enumerable.Range(0, 20).Select(i => $"<image href='{i}.png'/>"));
        for (var i = 0; i < 20; i++)
            files[$"zip://manual/img/{i}.png"] = Png;
        files["zip://manual/img/nested.svg"] = Encoding.UTF8.GetBytes(Svg(images.Replace(".png", "b.png")));
        for (var i = 0; i < 20; i++)
            files[$"zip://manual/img/{i}b.png"] = Png;
        var resolver = new MapResolver(files);

        await EmbedAsync(Svg(images + "<image href='nested.svg'/>"), resolver);

        Assert.Equal(SvgImages.MaxImages, resolver.Requests.Count);
    }

    [Fact]
    public async Task A_gzipped_svg_is_read()
    {
        var resolver = new MapResolver(new() { ["zip://manual/img/b.png"] = Png });
        using var gzipped = new MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(gzipped, System.IO.Compression.CompressionLevel.Fastest))
            gzip.Write(Encoding.UTF8.GetBytes(Svg("<image href='b.png'/>")));

        var result = await SvgImages.EmbedAsync(gzipped.ToArray(), Location, new DocumentImageResources(resolver, null, null), TestContext.Current.CancellationToken);

        Assert.Equal([PngData], Hrefs(XDocument.Parse(Encoding.UTF8.GetString(result))));
    }

    [Fact]
    public async Task Internal_entities_are_expanded_and_external_ones_never_read()
    {
        var resolver = new MapResolver(new() { ["zip://manual/img/b.png"] = Png });
        var svg = "<!DOCTYPE svg [<!ENTITY img 'b.png'><!ENTITY ext SYSTEM 'zip://manual/secret'>]>"
            + Svg("<image href='&img;'/><text>&ext;</text>");

        var result = await EmbedAsync(svg, resolver);

        Assert.Equal([PngData], Hrefs(result));
        Assert.Equal([new Uri("zip://manual/img/b.png")], resolver.Requests);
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
