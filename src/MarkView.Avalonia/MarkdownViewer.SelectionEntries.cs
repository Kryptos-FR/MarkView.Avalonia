// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Text;

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;

using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Blocks;

namespace MarkView.Avalonia;

public partial class MarkdownViewer
{
    private static void RegisterBlocks(DocumentSelectionLayer layer, Panel panel) =>
        RegisterBlocks(layer, panel, 0);

    /// <summary>
    /// Registers the selectable blocks of <c>panel.Children[startIndex..]</c>, the children of a renderer's
    /// root panel, in document order, with no enclosing list item's marker. Each entry records the top-level
    /// block it renders part of.
    /// </summary>
    internal static void RegisterBlocks(DocumentSelectionLayer layer, Panel panel, int startIndex)
    {
        TextBlock? marker = null;
        for (var i = startIndex; i < panel.Children.Count; i++)
        {
            var first = layer.EntryCount;
            RegisterBlocks(layer, panel, ref marker, i, i + 1);
            var block = AvaloniaRenderer.GetTopLevelBlock(panel.Children[i]);
            for (var k = first; k < layer.EntryCount; k++)
                layer.Entries[k].TopLevelBlock = block;
        }
    }

    /// <summary>
    /// Registers every selectable block under <paramref name="panel"/> in document order.
    /// A non-null <paramref name="marker"/> (the enclosing list item's bullet, number or
    /// check glyph) is registered as its own entry just before the first registered entry,
    /// then is cleared, so a list item without selectable content contributes no marker.
    /// Only <c>panel.Children[startIndex..endIndex]</c> are registered.
    /// </summary>
    private static void RegisterBlocks(DocumentSelectionLayer layer, Panel panel, ref TextBlock? marker,
        int startIndex = 0, int endIndex = int.MaxValue)
    {
        for (var i = startIndex; i < Math.Min(endIndex, panel.Children.Count); i++)
        {
            var child = panel.Children[i];
            switch (child)
            {
                // A control a renderer gave copy text to (a formula, a diagram) is selected as a whole,
                // whatever it contains.
                case Control blockControl when MarkdownSelection.GetCopyText(blockControl) is { } copyText:
                    Register(layer, IndexEntry.ForBlockControl(blockControl, copyText), ref marker);
                    break;
                case MarkdownSelectableTextBlock tb:
                    var text = MarkdownSelectableTextBlock.ExtractPlainText(tb.Inlines!, out var embeddedText);
                    Register(layer, new IndexEntry(tb, text, "\n", embeddedText), ref marker);
                    break;
                case Border border when border.Classes.Contains("markdown-code-block")
                    && CodeBlockToolbar.FindCode(border) is { } codeTb:
                    // Code renderers write code as runs, and a TextBlock's inlines are never null.
                    Register(layer, new IndexEntry(codeTb, MarkdownSelectableTextBlock.ExtractPlainText(codeTb.Inlines!)), ref marker);
                    break;
                // A code block a streaming session is growing: a text block per chunk of lines (see GrowingCodeBlock).
                case Border border when border.Classes.Contains("markdown-code-block")
                    && CodeBlockToolbar.FindCodeChunks(border) is { } chunks:
                    foreach (var chunk in chunks)
                        Register(layer, CodeChunkEntry(chunk), ref marker);
                    break;
                case Panel listPanel when listPanel.Classes.Contains("markdown-list"):
                    RegisterListItems(layer, listPanel);
                    break;
                case Grid tableGrid when tableGrid.Classes.Contains("markdown-table"):
                    RegisterTableRows(layer, tableGrid, ref marker);
                    break;
                case Border { Child: Panel borderPanel }:
                    RegisterBlocks(layer, borderPanel, ref marker);
                    break;
                case Panel nested:
                    RegisterBlocks(layer, nested, ref marker);
                    break;
            }
        }
    }

    private static void RegisterListItems(DocumentSelectionLayer layer, Panel listPanel)
    {
        foreach (var itemGrid in listPanel.Children.OfType<Grid>())
        {
            // Column 0 holds the marker TextBlock (bullet, number or task-list check glyph), or
            // the toggle wrapping the check glyph of an interactive task-list item.
            // Column 1 holds the content StackPanel
            TextBlock? markerTb = null;
            Panel? contentPanel = null;
            foreach (var gridChild in itemGrid.Children)
            {
                if (gridChild is TextBlock tb && Grid.GetColumn(tb) == 0)
                    markerTb = tb;
                else if (gridChild is ToggleButton { Content: TextBlock glyph } && Grid.GetColumn(gridChild) == 0)
                    markerTb = glyph;
                else if (gridChild is Panel pnl && Grid.GetColumn(pnl) == 1)
                    contentPanel = pnl;
            }
            // Stryker disable once Statement : ListRenderer gives every item its content panel
            if (contentPanel is null) continue;

            var marker = string.IsNullOrEmpty(markerTb?.Text) ? null : markerTb;
            RegisterBlocks(layer, contentPanel, ref marker);
        }
    }

    /// <summary>The selection entry of a chunk of a code block a streaming session is growing (see GrowingCodeBlock).</summary>
    internal static IndexEntry CodeChunkEntry(TextBlock chunk) =>
        new(chunk, MarkdownSelectableTextBlock.ExtractPlainText(chunk.Inlines!));

    private static void Register(DocumentSelectionLayer layer, IndexEntry entry, ref TextBlock? marker)
    {
        if (marker is not null)
        {
            layer.Register(IndexEntry.ForMarker(marker));
            marker = null;
        }
        layer.Register(entry);
    }

    private static void RegisterTableRows(DocumentSelectionLayer layer, Grid tableGrid, ref TextBlock? marker)
    {
        // TableRenderer adds cells in row-major order (rowIndex / colIndex ascending),
        // so iterating Children directly avoids the O(N log N) SortedDictionary sort.
        // Collect borders first, then emit each with "\t" or "\n" based on row boundary.
        var cells = new List<Border>(tableGrid.Children.Count);
        foreach (var child in tableGrid.Children)
            if (child is Border b) cells.Add(b);

        for (int i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            var tb = FindFirstTextBlock(cell);
            if (tb is null) continue;

            Dictionary<int, string>? embeddedText = null;
            // Stryker disable once String : TableRenderer gives every cell a panel
            var text = cell.Child is Panel p ? ExtractPanelText(p, out embeddedText) : string.Empty;
            // Separator: "\n" if this is the last cell in its row, "\t" otherwise.
            bool isLastInRow = i == cells.Count - 1
                || Grid.GetRow(cells[i + 1]) != Grid.GetRow(cell);
            Register(layer, new IndexEntry(tb, text, isLastInRow ? "\n" : "\t", embeddedText), ref marker);
        }
    }

    /// <summary>
    /// Extracts plain text from a panel, joining child texts with a space. <paramref name="embeddedText"/>
    /// maps the position of each embedded control to its copy text, as in
    /// <c>MarkdownSelectableTextBlock.ExtractPlainText</c>.
    /// </summary>
    private static string ExtractPanelText(Panel panel, out Dictionary<int, string>? embeddedText)
    {
        var sb = new StringBuilder();
        embeddedText = null;
        foreach (var child in panel.Children)
        {
            switch (child)
            {
                case MarkdownSelectableTextBlock tb:
                    var t = MarkdownSelectableTextBlock.ExtractPlainText(tb.Inlines!, out var tbEmbeddedText);
                    AppendSpaced(sb, t, tbEmbeddedText, ref embeddedText);
                    break;
                case Panel nested:
                    var nt = ExtractPanelText(nested, out var nestedEmbeddedText);
                    AppendSpaced(sb, nt, nestedEmbeddedText, ref embeddedText);
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Appends non-empty <paramref name="text"/> to <paramref name="sb"/>, space-separated from what
    /// precedes it, and shifts its embedded-control positions into <paramref name="embeddedText"/>.
    /// </summary>
    private static void AppendSpaced(StringBuilder sb, string text, Dictionary<int, string>? textEmbeddedText,
        ref Dictionary<int, string>? embeddedText)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (sb.Length > 0) sb.Append(' ');
        if (textEmbeddedText is not null)
        {
            embeddedText ??= [];
            foreach (var (position, copyText) in textEmbeddedText)
                embeddedText[sb.Length + position] = copyText;
        }
        sb.Append(text);
    }

    /// <summary>Returns the first <see cref="TextBlock"/> found in a control subtree.</summary>
    internal static TextBlock? FindFirstTextBlock(Control control)
    {
        switch (control)
        {
            case TextBlock tb: return tb;
            case Border { Child: Control child }: return FindFirstTextBlock(child);
            case Panel panel:
                foreach (var c in panel.Children)
                {
                    var found = FindFirstTextBlock(c);
                    if (found is not null) return found;
                }
                return null;
            default: return null;
        }
    }
}
