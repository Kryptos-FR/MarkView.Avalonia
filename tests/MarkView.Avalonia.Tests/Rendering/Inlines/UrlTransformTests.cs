// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Markdig;

using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Inlines;
using MarkView.Avalonia.Tests.Shared;

using Xunit;

namespace MarkView.Avalonia.Tests.Rendering.Inlines;

/// <summary>
/// How the renderer applies <see cref="AvaloniaRenderer.UrlTransform"/> to the links and images it writes: what
/// it is given, and what a link or an image becomes when the transform rewrites or drops its address.
/// </summary>
public class UrlTransformTests : RenderTestBase
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseGitHubExtensions().Build();

    /// <summary>
    /// Records the URLs it is asked to load, and fails each load, or with <paramref name="succeeds"/> returns a
    /// small bitmap (which the shared image cache then keeps: tests that load give their own addresses).
    /// </summary>
    private sealed class CountingLoader(bool succeeds = false) : IImageLoader
    {
        public List<string> Urls { get; } = [];
        public bool CanLoad(string url) => true;

        public Task<IImage?> LoadAsync(string url, CancellationToken cancellationToken = default)
        {
            Urls.Add(url);
            return Task.FromResult<IImage?>(succeeds
                ? new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul)
                : null);
        }
    }

    /// <summary>Records each URL and kind given to it, and returns what <paramref name="map"/> makes of the URL.</summary>
    private static MarkdownUrlTransform Recording(List<(string Url, MarkdownUrlKind Kind)> calls, Func<string, string?>? map = null) =>
        (url, kind) =>
        {
            calls.Add((url, kind));
            return map is null ? url : map(url);
        };

    private static StackPanel RenderWith(string markdown, MarkdownUrlTransform transform, CountingLoader? loader = null,
        Uri? baseUri = null, MarkdownPipeline? pipeline = null) =>
        Render(markdown, pipeline ?? Pipeline, configure: renderer =>
        {
            renderer.UrlTransform = transform;
            renderer.BaseUri = baseUri;
            if (loader is not null)
                renderer.ImageLoaders.Insert(0, loader);
        });

    private static InlineCollection Paragraph(StackPanel root) =>
        Assert.IsType<MarkdownSelectableTextBlock>(root.Children[0]).Inlines!;

    private static MarkdownHyperlink Link(StackPanel root) => Paragraph(root).OfType<MarkdownHyperlink>().Single();

    private static Window Show(Control content)
    {
        var window = new Window { Width = 400, Height = 300, Content = content };
        window.Show();
        return window;
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static IEnumerable<Border> Placeholders(Visual root) =>
        root.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("markdown-image-failed"));

    // ── Links ─────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_link_gets_the_url_the_transform_returns()
    {
        var root = RenderWith("[site](http://example.com/a)", (url, _) => url.Replace("http://", "https://"));

        Assert.Equal(new Uri("https://example.com/a"), Link(root).NavigateUri);
    }

    [AvaloniaFact]
    public void The_transform_is_given_the_url_resolved_against_the_base_uri()
    {
        var calls = new List<(string, MarkdownUrlKind)>();

        RenderWith("[next](next.md#intro)", Recording(calls), baseUri: new Uri("https://example.com/docs/"));

        Assert.Equal([("https://example.com/docs/next.md#intro", MarkdownUrlKind.Link)], calls);
    }

    [AvaloniaFact]
    public void A_dropped_link_renders_as_its_text_alone()
    {
        var inlines = Paragraph(RenderWith("Go [**there**](file:///etc/passwd) now", (_, _) => null));

        Assert.Empty(inlines.OfType<MarkdownHyperlink>());
        Assert.Equal("Go there now", inlines.Text);
        Assert.Single(inlines.OfType<Bold>());
    }

    [AvaloniaFact]
    public void A_same_document_anchor_is_not_given_to_the_transform()
    {
        var calls = new List<(string, MarkdownUrlKind)>();

        var root = RenderWith("[top](#top)", Recording(calls, _ => null));

        Assert.Empty(calls);
        Assert.Equal("#top", Link(root).NavigateUri!.OriginalString);
    }

    [AvaloniaFact]
    public void An_email_autolink_is_given_to_the_transform_as_mailto()
    {
        var calls = new List<(string, MarkdownUrlKind)>();

        var root = RenderWith("<me@example.com>", Recording(calls));

        Assert.Equal([("mailto:me@example.com", MarkdownUrlKind.Link)], calls);
        Assert.Equal(new Uri("mailto:me@example.com"), Link(root).NavigateUri);
    }

    [AvaloniaTheory]
    [InlineData("<me@example.com>", "me@example.com")]
    [InlineData("<https://example.com/a>", "https://example.com/a")]
    public void A_dropped_autolink_renders_as_its_text(string markdown, string text)
    {
        var inlines = Paragraph(RenderWith(markdown, (_, _) => null));

        Assert.Empty(inlines.OfType<MarkdownHyperlink>());
        Assert.Equal(text, inlines.Text);
    }

    [AvaloniaFact]
    public void An_html_link_goes_through_the_transform()
    {
        var calls = new List<(string, MarkdownUrlKind)>();

        RenderWith("""<a href="https://example.com/a">site</a>""", Recording(calls));

        Assert.Equal([("https://example.com/a", MarkdownUrlKind.Link)], calls);
    }

    // ── Images ────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task An_image_loads_the_url_the_transform_returns()
    {
        var loader = new CountingLoader(succeeds: true);
        var root = RenderWith("![pic](https://example.com/transformed/a.png)", (url, _) => url + "?size=small", loader);
        var window = Show(root);

        await AsyncTestHelpers.WaitUntilAsync(() => loader.Urls.Count > 0);
        Pump();

        Assert.Equal(["https://example.com/transformed/a.png?size=small"], loader.Urls);
        var image = root.GetVisualDescendants().OfType<Image>().Single();
        Assert.NotNull(image.Source);
        Assert.Equal("https://example.com/transformed/a.png?size=small", image.Tag);
        Assert.Equal("a", ImageExport.GetFileName(image));
        window.Close();
    }

    [AvaloniaFact]
    public void An_image_url_is_given_to_the_transform_as_an_image()
    {
        var calls = new List<(string, MarkdownUrlKind)>();

        RenderWith("![pic](https://example.com/a.png) <img src=\"https://example.com/b.png\">", Recording(calls));

        Assert.Equal([("https://example.com/a.png", MarkdownUrlKind.Image), ("https://example.com/b.png", MarkdownUrlKind.Image)], calls);
    }

    [AvaloniaFact]
    public void A_dropped_image_shows_its_placeholder_without_being_loaded()
    {
        var loader = new CountingLoader();
        var root = RenderWith("![a tracking pixel](https://evil.example/?secret=1)", (_, _) => null, loader);
        var window = Show(root);
        Pump();

        var placeholder = Placeholders(root).Single();
        Assert.Equal("a tracking pixel", MarkdownSelection.GetCopyText(placeholder));
        Assert.Null(placeholder.Tag);
        Assert.Empty(root.GetVisualDescendants().OfType<Image>());
        Assert.Empty(loader.Urls);
        window.Close();
    }

    [AvaloniaFact]
    public void A_video_whose_link_is_dropped_shows_the_image_placeholder()
    {
        var root = RenderWith("![video](https://www.youtube.com/watch?v=dQw4w9WgXcQ)",
            (url, kind) => kind == MarkdownUrlKind.Link ? null : url,
            pipeline: new MarkdownPipelineBuilder().UseMediaLinks().Build());
        var window = Show(root);

        Assert.Empty(root.GetVisualDescendants().OfType<Button>());
        Assert.Equal("video", MarkdownSelection.GetCopyText(Placeholders(root).Single()));
        window.Close();
    }

    [AvaloniaFact]
    public void A_video_thumbnail_is_given_to_the_transform_as_an_image_and_a_dropped_one_is_never_loaded()
    {
        var calls = new List<(string, MarkdownUrlKind)>();
        var loader = new CountingLoader();
        var root = RenderWith("![video](https://www.youtube.com/watch?v=dQw4w9WgXcQ)",
            Recording(calls, url => url.Contains("img.youtube.com") ? null : url), loader,
            pipeline: new MarkdownPipelineBuilder().UseMediaLinks().Build());
        var window = Show(root);
        Pump();

        Assert.Equal(
            [("https://www.youtube.com/watch?v=dQw4w9WgXcQ", MarkdownUrlKind.Link), ("https://img.youtube.com/vi/dQw4w9WgXcQ/hqdefault.jpg", MarkdownUrlKind.Image)],
            calls);
        var button = root.GetVisualDescendants().OfType<Button>().Single();
        Assert.Equal("video", MarkdownSelection.GetCopyText(button));
        Assert.Empty(loader.Urls);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_video_thumbnail_loads_the_url_the_transform_returns()
    {
        var loader = new CountingLoader();
        var root = RenderWith("![video](https://www.youtube.com/watch?v=dQw4w9WgXcQ)",
            (url, kind) => kind == MarkdownUrlKind.Image ? url + "?small" : url, loader,
            pipeline: new MarkdownPipelineBuilder().UseMediaLinks().Build());
        var window = Show(root);

        await AsyncTestHelpers.WaitUntilAsync(() => loader.Urls.Count > 0);

        Assert.Equal(["https://img.youtube.com/vi/dQw4w9WgXcQ/hqdefault.jpg?small"], loader.Urls);
        window.Close();
    }

    // ── Images for light and dark themes ──────────────────────────────────────

    private const string Picture =
        "<picture><source media=\"(prefers-color-scheme: dark)\" srcset=\"https://example.com/dark.png\"><img src=\"https://example.com/light.png\" alt=\"pic\"></picture>";

    /// <summary>A picture whose addresses are its own, for a test whose images load (and are then cached).</summary>
    private static string PictureNamed(string name) => Picture.Replace("example.com/", $"example.com/{name}/");

    [AvaloniaTheory]
    [InlineData(Picture)]
    [InlineData("![d](https://example.com/dark.png#gh-dark-mode-only)![l](https://example.com/light.png#gh-light-mode-only)")]
    public void Each_theme_image_goes_through_the_transform_as_an_image_and_a_dropped_one_is_never_loaded(string markdown)
    {
        using var theme = new ThemeScope(ThemeVariant.Light);
        var loader = new CountingLoader();
        var calls = new List<(string Url, MarkdownUrlKind Kind)>();
        var root = RenderWith(markdown, Recording(calls, _ => null), loader);
        var window = Show(root);
        Pump();
        Assert.Single(Placeholders(root));

        theme.Switch(ThemeVariant.Dark);
        Pump();

        Assert.Single(Placeholders(root));
        Assert.Empty(loader.Urls);
        Assert.Contains(("https://example.com/light.png", MarkdownUrlKind.Image), calls);
        Assert.Contains(("https://example.com/dark.png", MarkdownUrlKind.Image), calls);
        window.Close();
    }

    [AvaloniaFact]
    public void A_theme_image_dropped_in_one_theme_shows_its_placeholder_there_and_loads_in_the_other()
    {
        using var theme = new ThemeScope(ThemeVariant.Light);
        var loader = new CountingLoader(succeeds: true);
        var root = RenderWith(PictureNamed("leaves"), (url, _) => url.Contains("dark") ? null : url, loader);
        var window = Show(root);
        Pump();
        Assert.Equal(["https://example.com/leaves/light.png"], loader.Urls);
        var image = root.GetVisualDescendants().OfType<Image>().Single();
        Assert.Equal("https://example.com/leaves/light.png", image.Tag);
        Assert.Empty(Placeholders(root));

        theme.Switch(ThemeVariant.Dark);
        Pump();

        Assert.Single(Placeholders(root));
        Assert.Null(image.Tag);
        Assert.Equal(["https://example.com/leaves/light.png"], loader.Urls);
        window.Close();
    }

    [AvaloniaFact]
    public void A_theme_image_dropped_in_one_theme_comes_back_in_the_other()
    {
        using var theme = new ThemeScope(ThemeVariant.Dark);
        var loader = new CountingLoader(succeeds: true);
        var root = RenderWith(PictureNamed("returns"), (url, _) => url.Contains("dark") ? null : url, loader);
        var window = Show(root);
        Pump();
        Assert.Single(Placeholders(root));
        Assert.Empty(loader.Urls);

        theme.Switch(ThemeVariant.Light);
        Pump();

        Assert.Empty(Placeholders(root));
        var image = root.GetVisualDescendants().OfType<Image>().Single();
        Assert.Equal("https://example.com/returns/light.png", image.Tag);
        Assert.NotNull(image.Source);
        Assert.Equal(["https://example.com/returns/light.png"], loader.Urls);
        window.Close();
    }
}
