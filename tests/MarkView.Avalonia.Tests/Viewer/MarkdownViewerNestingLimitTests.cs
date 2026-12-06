// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Extensions;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer;

/// <summary>
/// A document Markdig refuses to parse, nested deeper than its limit, shows as its text instead of throwing
/// from the property that set it.
/// </summary>
public class MarkdownViewerNestingLimitTests
{
    private static readonly string Deep = new string('>', 200) + " x";

    private static string Shown(MarkdownViewer viewer)
    {
        viewer.Measure(new Size(800, 600));
        viewer.Arrange(new Rect(0, 0, 800, 600));
        viewer.SelectAll();
        return viewer.GetSelectedText();
    }

    private static StackPanel Root(MarkdownViewer viewer) =>
        Assert.IsType<StackPanel>(Assert.IsType<Grid>(viewer.Content).Children[0]);

    [AvaloniaFact]
    public void Markdown_nested_deeper_than_the_limit_shows_as_its_text()
    {
        var viewer = new MarkdownViewer { Markdown = Deep };

        Assert.Single(Root(viewer).Children);
        Assert.Equal(Deep, Shown(viewer));
    }

    [AvaloniaFact]
    public void Markdown_with_an_image_size_hint_nested_deeper_than_the_limit_shows_as_its_text()
    {
        // The size hints are found with a parse of their own, before the document's.
        var markdown = Deep + "\n\n![a](b.png =10x10)";

        var viewer = new MarkdownViewer { Markdown = markdown };

        Assert.Equal(markdown, Shown(viewer));
    }

    [AvaloniaFact]
    public void The_viewer_renders_the_next_document_normally()
    {
        var viewer = new MarkdownViewer { Markdown = Deep };

        viewer.Markdown = "*emphasis*";

        Assert.Equal("emphasis", Shown(viewer));
    }

    private sealed class MemoryResolver(string text) : IResourceResolver
    {
        public Task<Stream?> OpenAsync(Uri uri, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream?>(new MemoryStream(Encoding.UTF8.GetBytes(text)));
    }

    [AvaloniaFact]
    public void A_source_read_at_once_nested_deeper_than_the_limit_shows_as_its_text()
    {
        var viewer = new MarkdownViewer { ResourceResolver = new MemoryResolver(Deep) };

        viewer.Source = new Uri("memory://doc.md");

        Assert.Equal(Deep, Shown(viewer));
    }
}
