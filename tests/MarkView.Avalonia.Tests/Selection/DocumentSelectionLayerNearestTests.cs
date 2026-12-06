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
/// <see cref="DocumentSelectionLayer.NearestOffset"/> and a press beside the text, on blocks laid out in a window
/// without a viewer around them.
/// </summary>
public class DocumentSelectionLayerNearestTests
{
    private sealed record Fixture(Window Window, StackPanel Document, DocumentSelectionLayer Layer) : IDisposable
    {
        public void Dispose() => Window.Close();
    }

    /// <summary>
    /// Shows <paramref name="blocks"/> one below the other, 10 pixels apart, each registered with its text as one
    /// entry, with its text blocks' texts as one entry each when it is a panel, or as a block control.
    /// </summary>
    private static Fixture Show(params Control[] blocks)
    {
        var document = new StackPanel { Spacing = 10 };
        var layer = new DocumentSelectionLayer { Document = document };
        foreach (var block in blocks)
        {
            document.Children.Add(block);
            foreach (var element in block is Panel panel ? panel.Children : [block])
            {
                layer.Register(element switch
                {
                    TextBlock text => new IndexEntry(text, text.Text!, "\n"),
                    _ => IndexEntry.ForBlockControl(element, "[block]"),
                });
            }
        }
        var window = new Window { Width = 300, Height = 300, Content = new Grid { Children = { document, layer } } };
        window.Show();
        return new Fixture(window, document, layer);
    }

    // The headless text drawing has no hit-testable glyphs; a background stands in.
    private static TextBlock Text(string text, double width = double.NaN) => new()
    {
        Text = text, Width = width, Background = Brushes.Transparent,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };

    private static (double Top, double Bottom) Extent(Fixture f, IndexEntry entry)
    {
        var top = entry.Element.TranslatePoint(default, f.Layer)!.Value.Y;
        return (top, top + entry.Element.Bounds.Height);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_point_on_the_top_or_bottom_edge_of_a_block_is_beside_it(bool bottom)
    {
        using var f = Show(Text("alpha"), Text("beta"), Text("gamma"));
        var beta = f.Layer.Entries[1];
        var (top, end) = Extent(f, beta);

        Assert.Equal(beta.AbsEnd, f.Layer.NearestOffset(new Point(299, bottom ? end : top)));
    }

    [AvaloniaTheory]
    [InlineData(105, 5)]
    // In the right block's left padding.
    [InlineData(125, 5)]
    [InlineData(70, 4)]
    public void Beside_blocks_on_the_same_height_the_nearest_one_is_used(double x, int expected)
    {
        var left = Text("left", 80);
        var right = Text("right", 80);
        right.Margin = new Thickness(120, 0, 0, 0);
        right.Padding = new Thickness(10, 0, 0, 0);
        using var f = Show(new Grid { Children = { left, right } });

        Assert.Equal(expected, f.Layer.NearestOffset(new Point(x, 5)));
    }

    [AvaloniaFact]
    public void Beside_a_block_with_top_padding_the_line_on_that_height_is_used()
    {
        var block = Text("one\ntwo\nthree", 100);
        block.Padding = new Thickness(0, 20, 0, 0);
        using var f = Show(block);
        var lineHeight = block.TextLayout.TextLines[0].Height;

        Assert.Equal(7, f.Layer.NearestOffset(new Point(200, 20 + lineHeight * 1.5)));
    }

    [AvaloniaTheory]
    [InlineData(2, 0)]
    [InlineData(18, 1)]
    public void Beside_a_block_control_its_top_half_is_before_it_and_its_bottom_half_after(double y, int after)
    {
        using var f = Show(Text("alpha"), new Border { Width = 50, Height = 20, Background = Brushes.Transparent });
        var control = f.Layer.Entries[1];
        var (top, _) = Extent(f, control);

        Assert.Equal(control.AbsStart + after, f.Layer.NearestOffset(new Point(200, top + y)));
    }

    [AvaloniaTheory]
    [InlineData(true, "two")]
    [InlineData(false, "three")]
    public void A_double_click_in_a_gap_selects_the_nearest_word_of_the_text_above_or_below(bool nearAbove, string expected)
    {
        using var f = Show(Text("one two"), Text("three four"));
        var (_, aboveBottom) = Extent(f, f.Layer.Entries[0]);
        var (belowTop, _) = Extent(f, f.Layer.Entries[1]);

        Assert.True(f.Layer.OnPointerPressedBesideText(new Point(5, nearAbove ? aboveBottom + 1 : belowTop - 1), clickCount: 2));

        Assert.Equal(expected, f.Layer.GetSelectedText());
    }

    [AvaloniaFact]
    public void A_double_click_below_text_that_ends_with_a_surrogate_pair_selects_its_whole_last_word()
    {
        using var f = Show(Text("one \U0001D400\U0001D401"), Text("two"));
        var (_, aboveBottom) = Extent(f, f.Layer.Entries[0]);

        Assert.True(f.Layer.OnPointerPressedBesideText(new Point(5, aboveBottom + 1), clickCount: 2));

        Assert.Equal("\U0001D400\U0001D401", f.Layer.GetSelectedText());
    }
}
