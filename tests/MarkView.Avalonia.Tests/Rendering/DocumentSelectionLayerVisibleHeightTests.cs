// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Rendering;

/// <summary>
/// <see cref="DocumentSelectionLayer.VisibleHeight"/>: the text below it can't be selected or copied, as in a
/// preview cut by <see cref="MarkdownViewer.MaxLines"/>.
/// </summary>
public class DocumentSelectionLayerVisibleHeightTests
{
    private sealed record Shown(Window Window, DocumentSelectionLayer Layer) : IDisposable
    {
        public void Dispose() => Window.Close();

        /// <summary>The bottom of the paragraph whose text is <paramref name="text"/>, in the layer.</summary>
        public double BottomOf(string text)
        {
            var paragraph = Layer.Entries.Single(e => e.PlainText == text).Element;
            return paragraph.TranslatePoint(new Point(0, paragraph.Bounds.Height), Layer)!.Value.Y;
        }
    }

    private static Shown Show(string markdown = "Paragraph 1\n\nParagraph 2\n\nParagraph 3")
    {
        var viewer = new MarkdownViewer { Markdown = markdown };
        var window = new Window { Width = 400, Height = 300, Content = viewer };
        window.Show();
        var layer = Assert.IsType<DocumentSelectionLayer>(Assert.IsType<Grid>(viewer.Content).Children[1]);
        return new Shown(window, layer);
    }

    [AvaloniaFact]
    public void The_whole_document_shows_by_default()
    {
        using var s = Show();

        s.Layer.SelectAll();

        Assert.True(double.IsPositiveInfinity(s.Layer.VisibleHeight));
        Assert.Equal("Paragraph 1\nParagraph 2\nParagraph 3", s.Layer.GetSelectedText());
    }

    [AvaloniaFact]
    public void Select_all_ends_at_the_last_line_shown()
    {
        using var s = Show();

        s.Layer.VisibleHeight = s.BottomOf("Paragraph 2");
        s.Layer.SelectAll();

        Assert.Equal(s.BottomOf("Paragraph 2"), s.Layer.VisibleHeight);
        Assert.Equal("Paragraph 1\nParagraph 2", s.Layer.GetSelectedText());
        Assert.Equal((0, "Paragraph 1\nParagraph 2".Length), s.Layer.SelectedRange);
    }

    [AvaloniaFact]
    public void A_selection_that_starts_in_the_lines_shown_ends_at_the_cut()
    {
        using var s = Show();
        s.Layer.VisibleHeight = s.BottomOf("Paragraph 1");

        s.Layer.SetSelectionForTest(10, 20);

        Assert.Equal((10, 11), s.Layer.SelectedRange);
        Assert.Equal("1", s.Layer.GetSelectedText());
    }

    [AvaloniaFact]
    public void A_selection_only_in_the_hidden_lines_is_empty()
    {
        using var s = Show();
        s.Layer.VisibleHeight = s.BottomOf("Paragraph 1");

        s.Layer.SetSelectionForTest(15, 20);

        Assert.Null(s.Layer.SelectedRange);
        Assert.Equal(string.Empty, s.Layer.GetSelectedText());
    }

    [AvaloniaFact]
    public void Moving_the_cut_changes_the_selection_once_and_only_when_it_moves()
    {
        using var s = Show();
        s.Layer.SelectAll();
        var changes = 0;
        s.Layer.SelectionChanged += (_, _) => changes++;

        s.Layer.VisibleHeight = s.BottomOf("Paragraph 1");
        Assert.Equal(1, changes);
        Assert.Equal("Paragraph 1", s.Layer.GetSelectedText());

        s.Layer.VisibleHeight = s.BottomOf("Paragraph 1");
        Assert.Equal(1, changes);

        s.Layer.VisibleHeight = double.PositiveInfinity;
        Assert.Equal(2, changes);
        Assert.Equal("Paragraph 1\nParagraph 2\nParagraph 3", s.Layer.GetSelectedText());
    }
}
