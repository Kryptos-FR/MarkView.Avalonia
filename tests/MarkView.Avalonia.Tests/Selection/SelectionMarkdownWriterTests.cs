// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

/// <summary>
/// <see cref="SelectionMarkdownWriter"/> on controls that no renderer wrote, which have no Markdig block: each is
/// written from its own control.
/// </summary>
public class SelectionMarkdownWriterTests
{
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
}
