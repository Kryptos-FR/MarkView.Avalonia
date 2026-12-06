// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Markdig;
using Markdig.Syntax;
using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Blocks;
using MarkView.Avalonia.Tests.Shared;
using Xunit;

namespace MarkView.Avalonia.Tests.Rendering;

// Tests non-rendering behaviour directly on AvaloniaRenderer; RenderTestBase not needed.
public class AvaloniaRendererTests
{
    [AvaloniaFact]
    public void ResolveUrl_relative_with_BaseUri_returns_absolute_url()
    {
        var renderer = new AvaloniaRenderer { BaseUri = new Uri("https://example.com/docs/") };
        var result = renderer.ResolveUrl("images/pic.png");
        Assert.Equal("https://example.com/docs/images/pic.png", result);
    }

    [AvaloniaFact]
    public void ResolveUrl_absolute_url_is_returned_unchanged()
    {
        var renderer = new AvaloniaRenderer { BaseUri = new Uri("https://example.com/docs/") };
        var result = renderer.ResolveUrl("https://other.com/file.png");
        Assert.Equal("https://other.com/file.png", result);
    }

    [AvaloniaFact]
    public void ResolveUrl_relative_url_without_BaseUri_is_returned_unchanged()
    {
        var renderer = new AvaloniaRenderer();
        var result = renderer.ResolveUrl("images/pic.png");
        Assert.Equal("images/pic.png", result);
    }

    [AvaloniaFact]
    public void ResolveUrl_pure_fragment_with_BaseUri_is_returned_unchanged()
    {
        var renderer = new AvaloniaRenderer { BaseUri = new Uri("https://example.com/docs/page.md") };
        var result = renderer.ResolveUrl("#heading-1");
        Assert.Equal("#heading-1", result);
    }

    [AvaloniaFact]
    public void ImageResizeMode_defaults_to_ScaleDownToFit()
    {
        var renderer = new AvaloniaRenderer();
        Assert.Equal(ImageResizeMode.ScaleDownToFit, renderer.ImageResizeMode);
    }

    [AvaloniaFact]
    public void ImageResizeMode_can_be_set()
    {
        var renderer = new AvaloniaRenderer { ImageResizeMode = ImageResizeMode.Fill };
        Assert.Equal(ImageResizeMode.Fill, renderer.ImageResizeMode);
    }

    [AvaloniaFact]
    public void HeadingEntries_records_level_text_and_slug_in_document_order()
    {
        var pipeline = new Markdig.MarkdownPipelineBuilder().Build();
        var document = Markdig.Markdown.Parse("# Title\n\n## Sub Heading", pipeline);
        var renderer = new AvaloniaRenderer();
        pipeline.Setup(renderer);
        renderer.Render(document);

        Assert.Equal(
            new List<(int Level, string Text, string Slug)>
            {
                (1, "Title", "title"),
                (2, "Sub Heading", "sub-heading"),
            },
            renderer.HeadingEntries);
    }

    [AvaloniaFact]
    public void HeadingEntries_cleared_on_next_render()
    {
        var pipeline = new Markdig.MarkdownPipelineBuilder().Build();
        var renderer = new AvaloniaRenderer();
        pipeline.Setup(renderer);
        renderer.Render(Markdig.Markdown.Parse("# First", pipeline));
        renderer.Render(Markdig.Markdown.Parse("Just a paragraph", pipeline));

        Assert.Empty(renderer.HeadingEntries);
    }

    [AvaloniaFact]
    public void ResolveUrl_keeps_fragment_unencoded_when_resolving_against_base()
    {
        var renderer = new AvaloniaRenderer { BaseUri = new Uri("https://example.com/docs/") };

        Assert.Equal("https://example.com/docs/guide/page.md#intro", renderer.ResolveUrl("guide/page.md#intro"));
    }

    [AvaloniaFact]
    public void ResolveUrl_keeps_percent_encoded_fragment_verbatim()
    {
        var renderer = new AvaloniaRenderer { BaseUri = new Uri("https://example.com/docs/") };

        Assert.Equal("https://example.com/docs/page.md#a%20b", renderer.ResolveUrl("page.md#a%20b"));
    }

    private static StackPanel RenderMarkdown(string markdown)
    {
        var pipeline = new MarkdownPipelineBuilder().Build();
        var renderer = new AvaloniaRenderer();
        pipeline.Setup(renderer);
        renderer.Render(Markdown.Parse(markdown, pipeline));
        return renderer.RootPanel;
    }

    [AvaloniaFact]
    public void Indented_code_lines_are_one_run_separated_by_line_ends()
    {
        var root = RenderMarkdown("""
                one
                two
            """);
        var text = Assert.IsType<TextBlock>(CodeBlockAssert.CodeBorder(Assert.Single(root.Children)).Child);

        Assert.Equal("one\ntwo", Assert.IsType<Run>(Assert.Single(text.Inlines!)).Text);
    }

    [AvaloniaFact]
    public void Empty_fenced_code_block_has_no_inlines()
    {
        var root = RenderMarkdown("""
            ```
            ```
            """);
        var text = Assert.IsType<TextBlock>(CodeBlockAssert.CodeBorder(Assert.Single(root.Children)).Child);

        Assert.Empty(text.Inlines!);
    }

    // ── Extension points ──────────────────────────────────────────────────────

    [AvaloniaFact]
    public void AvaloniaRenderer_exposes_CodeHighlighter_settable()
    {
        var renderer = new AvaloniaRenderer();
        Assert.Null(renderer.CodeHighlighter);
    }

    [AvaloniaFact]
    public void AvaloniaRenderer_exposes_ImageLoaders_collection()
    {
        var renderer = new AvaloniaRenderer();
        Assert.NotNull(renderer.ImageLoaders);
        Assert.Single(renderer.ImageLoaders);
        Assert.IsType<BitmapImageLoader>(renderer.ImageLoaders[0]);
    }

    [AvaloniaFact]
    public void ReplaceOrAdd_replaces_existing_renderer()
    {
        var renderer = new AvaloniaRenderer();
        // CodeBlockRenderer is registered by LoadRenderers()
        var replacement = new CodeBlockRenderer();
        renderer.ReplaceOrAdd<CodeBlockRenderer>(replacement);
        // Only one CodeBlockRenderer must exist
        var found = renderer.ObjectRenderers.OfType<CodeBlockRenderer>().ToList();
        Assert.Single(found);
        Assert.Same(replacement, found[0]);
    }

    [AvaloniaFact]
    public void ReplaceOrAdd_adds_when_not_present()
    {
        var renderer = new AvaloniaRenderer();
        // Remove the existing one first
        var existing = renderer.ObjectRenderers.OfType<CodeBlockRenderer>().Single();
        renderer.ObjectRenderers.Remove(existing);

        var count = renderer.ObjectRenderers.Count;

        var newRenderer = new CodeBlockRenderer();
        renderer.ReplaceOrAdd<CodeBlockRenderer>(newRenderer);

        Assert.Equal(count + 1, renderer.ObjectRenderers.Count);
        Assert.Same(newRenderer, renderer.ObjectRenderers[^1]);
    }

    // ── Which images a document may load ──────────────────────────────────────

    [AvaloniaTheory]
    [InlineData(null, "https://example.com/a.png", true)]
    [InlineData(null, "data:image/png;base64,AAAA", true)]
    [InlineData(null, "file:///home/me/a.png", true)]
    [InlineData("file:///home/me/doc.md", "file:///home/me/a.png", true)]
    [InlineData("https://example.com/doc.md", "file:///home/me/a.png", false)]
    [InlineData("http://example.com/doc.md", "FILE:///home/me/a.png", false)]
    [InlineData("https://example.com/doc.md", "https://example.com/a.png", true)]
    [InlineData(null, "file://server/share/a.png", false)]
    [InlineData("file:///home/me/doc.md", "file://server/share/a.png", false)]
    [InlineData("file://server/share/doc.md", "file://server/share/a.png", true)]
    [InlineData("file://SERVER/share/doc.md", "file://server/share/a.png", true)]
    [InlineData("file://other/share/doc.md", "file://server/share/a.png", false)]
    [InlineData("avares://App/doc.md", "file://server/share/a.png", false)]
    [InlineData("https://example.com/doc.md", "file:relative.png", true)]
    // .NET parses these as network shares too.
    [InlineData(null, "//server/share/a.png", false)]
    [InlineData(null, @"\\server\share\a.png", false)]
    [InlineData(null, " file://server/share/a.png", false)]
    [InlineData("file:///home/me/doc.md", @"\\server\share\a.png", false)]
    [InlineData("file://server/share/doc.md", @"\\server\share\a.png", true)]
    [InlineData(null, "/home/me/a.png", true)]
    [InlineData(null, "HTTPS://example.com/a.png", true)]
    [InlineData(null, "relative.png", true)]
    public void A_file_image_is_read_only_from_the_document_machine(string? baseUri, string url, bool allowed)
    {
        var renderer = new AvaloniaRenderer { BaseUri = baseUri is null ? null : new Uri(baseUri) };

        Assert.Equal(allowed, renderer.MayLoadImage(url));
    }

    // On Linux and macOS, .NET reads a rooted path as a file URI; on Windows it is a relative address.
    [AvaloniaFact]
    public void A_rooted_path_is_refused_under_an_http_document_where_it_names_a_file()
    {
        var renderer = new AvaloniaRenderer { BaseUri = new Uri("https://example.com/doc.md") };

        Assert.Equal(OperatingSystem.IsWindows(), renderer.MayLoadImage("/home/me/a.png"));
    }

    // ── What is recorded by source position ───────────────────────────────────

    private static Block Paragraph(string markdown) => Markdown.Parse(markdown).Descendants<ParagraphBlock>().Last();

    [AvaloniaFact]
    public void A_fold_state_is_kept_for_the_block_at_the_same_place()
    {
        var renderer = new AvaloniaRenderer();
        var block = Paragraph("text");

        Assert.True(renderer.GetFoldState(block, defaultValue: true));
        renderer.FoldStateRecorder(block)(false);

        Assert.False(renderer.GetFoldState(Paragraph("text"), defaultValue: true));
        Assert.True(renderer.GetFoldState(Paragraph("before\n\ntext"), defaultValue: true));
        Assert.True(renderer.GetFoldState(Markdown.Parse("# text")[0], defaultValue: true));
    }

    [AvaloniaFact]
    public void An_edit_before_a_block_moves_its_fold_state_with_it()
    {
        var renderer = new AvaloniaRenderer();
        renderer.FoldStateRecorder(Paragraph("a\n\ntext"))(false);
        renderer.FoldStateRecorder(Paragraph("text"))(false);

        // Five characters inserted at position 3, where the second block starts: it moves, the first does not.
        renderer.ShiftSourcePositions(3, 5);

        Assert.False(renderer.GetFoldState(Paragraph("text"), defaultValue: true));
        Assert.True(renderer.GetFoldState(Paragraph("a\n\ntext"), defaultValue: true));
        Assert.False(renderer.GetFoldState(Paragraph("abcdef\n\ntext"), defaultValue: true));
    }

    [AvaloniaFact]
    public void An_edit_before_a_block_moves_its_thinking_time_with_it()
    {
        var clock = new ManualClock();
        var renderer = new AvaloniaRenderer { TimeProvider = clock };
        var block = Paragraph("text");
        Assert.Null(renderer.MeasureThinking(block, isThinking: true));
        clock.Advance(TimeSpan.FromSeconds(4));

        renderer.ShiftSourcePositions(0, 2);
        Assert.Null(renderer.MeasureThinking(block, isThinking: false));
        var moved = Paragraph("\n\ntext");
        Assert.Equal(TimeSpan.FromSeconds(4), renderer.MeasureThinking(moved, isThinking: false));

        clock.Advance(TimeSpan.FromSeconds(4));
        renderer.ShiftSourcePositions(0, -2);
        Assert.Equal(TimeSpan.FromSeconds(4), renderer.MeasureThinking(block, isThinking: false));
    }

    [AvaloniaFact]
    public void A_block_seen_complete_first_has_no_thinking_time()
    {
        var renderer = new AvaloniaRenderer();

        Assert.Null(renderer.MeasureThinking(Paragraph("text"), isThinking: false));
    }

    /// <summary>A clock that only moves when told to.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }
}
