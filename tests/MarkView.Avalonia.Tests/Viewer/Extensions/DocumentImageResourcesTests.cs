// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer.Extensions;

/// <summary>
/// What an image a document shows (an SVG) may load in turn (<see cref="DocumentImageResources"/>): the document's
/// own rules for images, applied to addresses relative to the image.
/// </summary>
public class DocumentImageResourcesTests
{
    private static DocumentImageResources Resources(string? document = null, MarkdownUrlTransform? transform = null, IResourceResolver? resolver = null) =>
        new(resolver ?? new MapResolver([]), transform, document is null ? null : new Uri(document));

    [Theory]
    [InlineData("https://example.com/img/a.svg", "b.png", "https://example.com/img/b.png")]
    [InlineData("https://example.com/img/a.svg", "../b.png", "https://example.com/b.png")]
    [InlineData("https://example.com/img/a.svg", "/b.png", "https://example.com/b.png")]
    [InlineData("https://example.com/img/a.svg", " //cdn.example.com/b.png ", "https://cdn.example.com/b.png")]
    [InlineData("https://example.com/img/a.svg", "http://other.example/b.png", "http://other.example/b.png")]
    [InlineData("file:///home/me/a.svg", "b.png", "file:///home/me/b.png")]
    [InlineData(null, "https://example.com/b.png", "https://example.com/b.png")]
    public void A_reference_resolves_against_the_image(string? image, string href, string expected) =>
        Assert.Equal(new Uri(expected), Resources().ResolveReference(href, image is null ? null : new Uri(image)));

    [Fact]
    public void A_relative_reference_in_a_data_image_leads_nowhere() =>
        Assert.Null(Resources().ResolveReference("b.png", null));

    [Fact]
    public void A_reference_goes_through_the_transform_as_an_image()
    {
        var seen = new List<(string, MarkdownUrlKind)>();
        var resources = Resources(transform: (url, kind) =>
        {
            seen.Add((url, kind));
            return url.Replace("example.com", "mirror.example");
        });

        Assert.Equal(new Uri("https://mirror.example/b.png"), resources.ResolveReference("b.png", new Uri("https://example.com/a.svg")));
        Assert.Equal([("https://example.com/b.png", MarkdownUrlKind.Image)], seen);
    }

    [Fact]
    public void A_reference_the_transform_drops_leads_nowhere() =>
        Assert.Null(Resources(transform: (_, _) => null).ResolveReference("b.png", new Uri("https://example.com/a.svg")));

    [Theory]
    [InlineData("https://example.com/doc.md", "file:///home/me/b.png", false)]
    [InlineData(null, "file:///home/me/b.png", true)]
    [InlineData(null, "file://server/share/b.png", false)]
    [InlineData("file://server/share/doc.md", "file://server/share/b.png", true)]
    [InlineData("file:///home/me/doc.md", @"\\server\share\b.png", false)]
    public void A_reference_follows_the_document_rules_for_files(string? document, string href, bool allowed) =>
        Assert.Equal(allowed, Resources(document).ResolveReference(href, null) is not null);

    [Fact]
    public void The_transform_decides_before_the_rules_for_files()
    {
        var resources = Resources("https://example.com/doc.md", (_, _) => "file:///home/me/b.png");

        Assert.Null(resources.ResolveReference("b.png", new Uri("https://example.com/a.svg")));
    }

    [Fact]
    public async Task A_reference_is_read_through_the_resolver()
    {
        var resolver = new MapResolver(new() { ["zip://manual/b.png"] = [1, 2, 3] });

        Assert.Equal([1, 2, 3], await Resources(resolver: resolver).ReadReferenceAsync(new Uri("zip://manual/b.png"), TestContext.Current.CancellationToken));
        Assert.Null(await Resources(resolver: resolver).ReadReferenceAsync(new Uri("zip://manual/missing.png"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_reference_the_resolver_fails_on_is_not_read()
    {
        var resources = Resources(resolver: new ThrowingResolver(new InvalidOperationException()));

        Assert.Null(await resources.ReadReferenceAsync(new Uri("zip://manual/b.png"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Cancelling_a_reference_read_is_not_a_failure()
    {
        var resources = Resources(resolver: new ThrowingResolver(new OperationCanceledException()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => resources.ReadReferenceAsync(new Uri("zip://manual/b.png"), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(DocumentImageResources.MaxReferenceLength, true)]
    [InlineData(DocumentImageResources.MaxReferenceLength + 1, false)]
    public async Task A_reference_over_the_size_limit_is_not_read(int length, bool read)
    {
        var resolver = new MapResolver(new() { ["zip://manual/b.png"] = new byte[length] });

        var bytes = await Resources(resolver: resolver).ReadReferenceAsync(new Uri("zip://manual/b.png"), TestContext.Current.CancellationToken);

        Assert.Equal(read, bytes is not null);
        if (read)
            Assert.Equal(length, bytes!.Length);
    }

    [Fact]
    public async Task The_document_images_open_through_the_resolver()
    {
        var resolver = new MapResolver(new() { ["zip://manual/a.png"] = [7] });

        using var stream = await Resources(resolver: resolver).OpenAsync(new Uri("zip://manual/a.png"), TestContext.Current.CancellationToken);

        Assert.Equal(7, stream!.ReadByte());
    }

    [Fact]
    public void Resources_under_the_same_rules_are_equal_so_the_image_cache_shares_their_images()
    {
        var resolver = new MapResolver([]);
        MarkdownUrlTransform transform = (url, _) => url;

        Assert.Equal(Resources("https://example.com/doc.md", transform, resolver), Resources("https://example.com/doc.md", transform, resolver));
        Assert.NotEqual(Resources("https://example.com/doc.md", transform, resolver), Resources("https://other.example/doc.md", transform, resolver));
        Assert.NotEqual(Resources(null, transform, resolver), Resources(null, (url, _) => url, resolver));
        Assert.NotEqual(Resources(null, null, resolver), Resources(null, null, new MapResolver([])));
    }

    private sealed class MapResolver(Dictionary<string, byte[]> resources) : IResourceResolver
    {
        public Task<Stream?> OpenAsync(Uri uri, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream?>(resources.TryGetValue(uri.AbsoluteUri, out var bytes) ? new MemoryStream(bytes) : null);
    }

    private sealed class ThrowingResolver(Exception exception) : IResourceResolver
    {
        public Task<Stream?> OpenAsync(Uri uri, CancellationToken cancellationToken = default) => Task.FromException<Stream?>(exception);
    }
}
