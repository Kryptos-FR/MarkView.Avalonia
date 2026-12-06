// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Blocks;

using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

/// <summary>
/// <see cref="SelectionMarkdownWriter"/> on controls that no renderer wrote, which have no Markdig block: each is
/// written from its own control.
/// </summary>
public class SelectionMarkdownWriterTests
{
    private static MarkdownSelectableTextBlock Paragraph(params Inline[] inlines)
    {
        var block = new MarkdownSelectableTextBlock();
        block.Inlines!.AddRange(inlines);
        return block;
    }

    private static Control WithCopyText(Control control, string copyText)
    {
        MarkdownSelection.SetCopyText(control, copyText);
        return control;
    }

    [AvaloniaFact]
    public void A_text_block_without_inlines_is_written_from_its_text()
    {
        var block = new MarkdownSelectableTextBlock { Text = "a*b" };
        var root = new StackPanel { Children = { block } };
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(block, "a*b"));
        layer.SelectAll();

        Assert.Equal("a\\*b", SelectionMarkdownWriter.Write(layer, root));
    }

    [AvaloniaFact]
    public void Text_blocks_with_inlines_are_written_from_their_runs_and_the_copy_texts_of_their_controls()
    {
        var math = WithCopyText(new Border(), "$a_b$");
        math.Classes.Add("markdown-math-inline");
        var blocks = new[]
        {
            // A run without text, and an embedded control without copy text.
            Paragraph(new Run(), new Run("cd"), new InlineUIContainer(new Border()), new Run("ef")),
            // A formula is written as its source, not escaped.
            Paragraph(new Run("x "), new InlineUIContainer(math)),
        };
        var root = new StackPanel();
        root.Children.AddRange(blocks);
        var layer = new DocumentSelectionLayer();
        foreach (var block in blocks)
            layer.Register(new IndexEntry(block, MarkdownSelectableTextBlock.ExtractPlainText(block.Inlines!, out var embedded), "\n", embedded));
        layer.SelectAll();

        Assert.Equal("cdef\n\nx $a_b$", SelectionMarkdownWriter.Write(layer, root));
    }

    [AvaloniaFact]
    public void A_task_box_written_inline_is_copied_as_its_markdown()
    {
        static Run Box(string glyph)
        {
            var run = new Run(glyph);
            run.Classes.Add("markdown-task-list");
            return run;
        }
        var block = Paragraph(Box(TaskCheckGlyph.CheckedGlyph), new Run(" a* "), Box(TaskCheckGlyph.UncheckedGlyph), new Run(" b "), Box("?"));
        var root = new StackPanel { Children = { block } };
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(block, MarkdownSelectableTextBlock.ExtractPlainText(block.Inlines!)));
        layer.SelectAll();

        Assert.Equal("[x] a\\* [ ] b ?", SelectionMarkdownWriter.Write(layer, root));
    }

    [AvaloniaFact]
    public void A_range_over_hidden_entries_only_writes_nothing()
    {
        var hidden = new MarkdownSelectableTextBlock { Text = "hidden", IsVisible = false };
        var root = new StackPanel { Children = { hidden } };
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(hidden, "hidden"));
        layer.SelectAll();

        Assert.Equal(string.Empty, SelectionMarkdownWriter.Write(layer, root));
    }

    [AvaloniaFact]
    public void A_table_without_entries_writes_nothing()
    {
        var table = new Grid();
        table.Classes.Add("markdown-table");

        Assert.Equal(string.Empty, SelectionMarkdownWriter.WriteTable(new DocumentSelectionLayer(), table));
    }
}
