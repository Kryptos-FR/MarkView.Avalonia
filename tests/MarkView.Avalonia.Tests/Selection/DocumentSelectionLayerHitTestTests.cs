// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

/// <summary>
/// <see cref="DocumentSelectionLayer"/> hit-testing of its entries, laid out in a window without a viewer around them.
/// </summary>
public class DocumentSelectionLayerHitTestTests
{
    private sealed record Fixture(Window Window, StackPanel Document, DocumentSelectionLayer Layer) : IDisposable
    {
        public void Dispose() => Window.Close();
    }

    // Three blocks of 20 pixels, one below the other: "alpha" at 0, "beta" at 20, "gamma" at 40 (with spacing pixels
    // between them); the layer's document only when withDocument.
    private static Fixture Show(bool withDocument = false, double spacing = 0)
    {
        var document = new StackPanel { Spacing = spacing };
        var layer = new DocumentSelectionLayer { Document = withDocument ? document : null };
        foreach (var text in new[] { "alpha", "beta", "gamma" })
        {
            // The headless text drawing has no hit-testable glyphs; a background stands in.
            var block = new TextBlock { Text = text, Height = 20, Background = Brushes.Transparent };
            document.Children.Add(block);
            layer.Register(new IndexEntry(block, text, "\n"));
        }
        var window = new Window { Width = 300, Height = 300, Content = new Grid { Children = { document, layer } } };
        window.Show();
        return new Fixture(window, document, layer);
    }

    [AvaloniaFact]
    public void A_hidden_entry_is_not_hit_where_it_was_last_laid_out()
    {
        using var f = Show();
        var beta = f.Layer.Entries[1];
        var gamma = f.Layer.Entries[2];
        Assert.Same(beta, f.Layer.HitTestEntry(new Point(1, 30)));

        // "gamma" moves up to where "beta" was, which keeps those bounds.
        beta.Element.IsVisible = false;
        f.Window.UpdateLayout();

        Assert.Same(gamma, f.Layer.HitTestEntry(new Point(1, 30)));
        Assert.Equal(gamma.AbsStart, f.Layer.HitTestOffset(new Point(0, 30)));
    }

    [AvaloniaFact]
    public void A_block_is_hit_where_the_last_layout_put_it()
    {
        using var f = Show(withDocument: true);
        Assert.Same(f.Layer.Entries[1], f.Layer.HitTestEntry(new Point(1, 30)));

        f.Document.Children[0].Height = 40;
        f.Window.UpdateLayout();

        Assert.Same(f.Layer.Entries[0], f.Layer.HitTestEntry(new Point(1, 30)));
    }

    [AvaloniaFact]
    public void A_point_on_the_top_edge_of_a_block_hits_it()
    {
        using var f = Show(spacing: 10);
        var beta = f.Layer.Entries[1];

        Assert.Same(beta, f.Layer.HitTestEntry(new Point(1, 30)));
        Assert.Equal(beta.AbsStart, f.Layer.HitTestOffset(new Point(0, 30)));
        // Again, with the bounds the first hit test cached.
        Assert.Same(beta, f.Layer.HitTestEntry(new Point(1, 30)));
    }

    [AvaloniaFact]
    public void An_entry_outside_the_document_is_hit_too()
    {
        var document = new StackPanel { Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
        var layer = new DocumentSelectionLayer { Document = document };
        // Beside "beta", registered between it and "gamma".
        var aside = new TextBlock
        {
            Text = "aside", Width = 100, Height = 20, Margin = new Thickness(150, 20, 0, 0), Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        foreach (var text in new[] { "alpha", "beta", "gamma" })
        {
            var block = new TextBlock { Text = text, Height = 20, Background = Brushes.Transparent };
            document.Children.Add(block);
            layer.Register(new IndexEntry(block, text, "\n"));
            if (text == "beta")
                layer.Register(new IndexEntry(aside, "aside", "\n"));
        }
        var window = new Window { Width = 300, Height = 300, Content = new Grid { Children = { document, aside, layer } } };
        window.Show();
        try
        {
            Assert.Same(layer.Entries[2], layer.HitTestEntry(new Point(160, 30)));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Attached_again_the_layer_counts_each_layout_pass_once()
    {
        using var f = Show();
        var grid = (Grid)f.Window.Content!;
        f.Window.Content = null;
        f.Window.UpdateLayout();
        f.Window.Content = grid;
        f.Window.UpdateLayout();
        var count = f.Layer.LayoutCount;

        f.Document.Children[0].Height = 30;
        f.Window.UpdateLayout();

        Assert.Equal(count + 1, f.Layer.LayoutCount);
    }
}
