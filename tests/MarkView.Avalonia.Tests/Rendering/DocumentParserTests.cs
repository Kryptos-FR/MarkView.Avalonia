// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Markdig;
using Markdig.Syntax;

using MarkView.Avalonia.Parsing;

using Xunit;

namespace MarkView.Avalonia.Tests.Rendering;

/// <summary>
/// <see cref="DocumentParser"/>: text Markdig refuses (here, nested deeper than its default limit of 128) becomes
/// one code block of the text instead of an exception. Builds no Avalonia object, so plain facts.
/// </summary>
public class DocumentParserTests
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().Build();

    private static string Lines(CodeBlock block) => string.Join("|", block.Lines.Lines.Take(block.Lines.Count).Select(l => l.Slice.ToString()));

    [Fact]
    public void Text_Markdig_parses_is_its_document()
    {
        var document = DocumentParser.Parse("> quoted", Pipeline);

        Assert.IsType<QuoteBlock>(Assert.Single(document));
    }

    [Fact]
    public void Text_nested_deeper_than_the_limit_is_one_code_block_of_its_text()
    {
        var text = new string('>', 128) + " x";

        var document = DocumentParser.Parse(text, Pipeline);

        var block = Assert.IsType<CodeBlock>(Assert.Single(document));
        Assert.Equal(text, Lines(block));
        Assert.Equal(new SourceSpan(0, text.Length - 1), block.Span);
        Assert.Equal(block.Span, document.Span);
    }

    [Fact]
    public void A_limit_raised_in_the_pipeline_parses_deeper_text()
    {
        var pipeline = new MarkdownPipelineBuilder { MaximumNestingDepth = 512 }.Build();

        var document = DocumentParser.Parse(new string('>', 128) + " x", pipeline);

        Assert.IsType<QuoteBlock>(Assert.Single(document));
    }

    [Fact]
    public void Each_line_keeps_its_line_number_and_position_whatever_its_line_break()
    {
        var document = DocumentParser.AsCodeBlock("ab\r\ncd\ne\rf");

        var block = Assert.IsType<CodeBlock>(Assert.Single(document));
        Assert.Equal("ab|cd|e|f", Lines(block));
        var lines = block.Lines.Lines.Take(block.Lines.Count).ToArray();
        Assert.Equal([0, 1, 2, 3], lines.Select(l => l.Line));
        Assert.Equal([0, 4, 7, 9], lines.Select(l => l.Position));
        Assert.Equal([0, 4, 7, 9], lines.Select(l => l.Slice.Start));
        Assert.Equal(0, block.Line);
    }

    [Fact]
    public void A_line_break_that_ends_the_text_starts_no_line()
    {
        var block = Assert.IsType<CodeBlock>(Assert.Single(DocumentParser.AsCodeBlock("a\n\nb\n")));

        Assert.Equal("a||b", Lines(block));
    }

    [Fact]
    public void A_single_line_is_one_line()
    {
        var block = Assert.IsType<CodeBlock>(Assert.Single(DocumentParser.AsCodeBlock("only")));

        Assert.Equal("only", Lines(block));
        Assert.Equal(new SourceSpan(0, 3), block.Span);
    }
}
