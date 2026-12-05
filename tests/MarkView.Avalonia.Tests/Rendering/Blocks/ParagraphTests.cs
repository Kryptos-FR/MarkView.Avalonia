// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using MarkView.Avalonia.Rendering;
using Xunit;

namespace MarkView.Avalonia.Tests.Rendering.Blocks;

public class ParagraphTests : RenderTestBase
{
    [AvaloniaFact]
    public void Simple_paragraph_renders_as_TextBlock_with_Run()
    {
        var result = Render("Hello, world!");
        var textBlock = Assert.IsType<MarkdownSelectableTextBlock>(Assert.Single(result.Children));
        var run = Assert.IsType<Run>(Assert.Single(textBlock.Inlines!));
        Assert.Equal("Hello, world!", run.Text);
    }

    [AvaloniaFact]
    public void Multiple_paragraphs_render_as_separate_TextBlocks()
    {
        var result = Render("First paragraph.\n\nSecond paragraph.");
        Assert.Equal(2, result.Children.Count);
        Assert.All(result.Children, child => Assert.IsType<MarkdownSelectableTextBlock>(child));
    }

    [AvaloniaFact]
    public void Paragraph_TextBlock_has_text_wrapping()
    {
        var result = Render("Hello, world!");
        var textBlock = Assert.IsType<MarkdownSelectableTextBlock>(Assert.Single(result.Children));
        Assert.Equal(TextWrapping.Wrap, textBlock.TextWrapping);
    }

    [AvaloniaFact]
    public void Paragraph_renders_as_MarkdownSelectableTextBlock()
    {
        var result = Render("Hello world");
        Assert.IsType<MarkdownSelectableTextBlock>(Assert.Single(result.Children));
    }
}
