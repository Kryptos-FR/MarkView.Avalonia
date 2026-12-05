// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

using Markdig;

using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Inlines;

using Xunit;

namespace MarkView.Avalonia.Tests.Rendering.Inlines;

/// <summary>
/// Which images the renderer makes zoomable when <see cref="AvaloniaRenderer.IsImageZoomEnabled"/> is set: every
/// image but one inside a link, which opens the link instead.
/// </summary>
public class ZoomableImageTests : RenderTestBase
{
    private static List<Image> Images(string markdown, bool zoom = true)
    {
        var root = Render(markdown, new MarkdownPipelineBuilder().UseGitHubExtensions().Build(),
            configure: renderer => renderer.IsImageZoomEnabled = zoom);
        return Flatten(root.Children.OfType<TextBlock>().SelectMany(t => t.Inlines!))
            .OfType<InlineUIContainer>()
            .Select(c => c.Child)
            .OfType<Image>()
            .ToList();
    }

    private static IEnumerable<Inline> Flatten(IEnumerable<Inline> inlines)
    {
        foreach (var inline in inlines)
        {
            yield return inline;
            if (inline is Span span)
            {
                foreach (var child in Flatten(span.Inlines))
                    yield return child;
            }
        }
    }

    private static bool IsZoomable(Image image) => image.Classes.Contains("markdown-image-zoomable");

    [AvaloniaFact]
    public void An_image_is_zoomable()
    {
        var image = Assert.Single(Images("![A diagram](https://example.com/a.png)"));

        Assert.True(IsZoomable(image));
        Assert.True(image.Focusable);
        Assert.Same(ZoomCursor.Instance, image.Cursor);
    }

    [AvaloniaTheory]
    [InlineData("[![A diagram](https://example.com/a.png)](https://example.com/)")]
    [InlineData("[see *![A diagram](https://example.com/a.png)*](https://example.com/)")]
    [InlineData("[see ***![A diagram](https://example.com/a.png)***](https://example.com/)")]
    public void An_image_inside_a_link_is_not_zoomable(string markdown)
    {
        var image = Assert.Single(Images(markdown));

        Assert.False(IsZoomable(image));
        Assert.False(image.Focusable);
        Assert.Null(image.Cursor);
    }

    [AvaloniaTheory]
    [InlineData("*![A diagram](https://example.com/a.png)*")]
    [InlineData("***![A diagram](https://example.com/a.png)*** and [a link](https://example.com/)")]
    public void An_image_inside_emphasis_but_no_link_is_zoomable(string markdown)
    {
        Assert.True(IsZoomable(Assert.Single(Images(markdown))));
    }

    [AvaloniaFact]
    public void Without_zoom_no_image_is_zoomable()
    {
        var image = Assert.Single(Images("![A diagram](https://example.com/a.png)", zoom: false));

        Assert.False(IsZoomable(image));
        Assert.Null(image.Cursor);
    }

    [AvaloniaFact]
    public void An_image_keeps_its_resize_mode_whether_zoomable_or_not()
    {
        var image = Assert.Single(Images("![A diagram](https://example.com/a.png)"));

        Assert.Equal(Stretch.Uniform, image.Stretch);
        Assert.Equal(StretchDirection.DownOnly, image.StretchDirection);
    }
}
