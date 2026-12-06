// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

/// <summary>
/// A double-click selects the word under the pointer and a triple-click its paragraph (a line, in a code block), as in
/// a browser; a drag that goes on from either extends the selection a whole word or paragraph at a time.
/// </summary>
public class MarkdownViewerMultiClickSelectionTests
{
    private sealed record Fixture(Window Window, MarkdownViewer Viewer) : IDisposable
    {
        public MarkdownSelectableTextBlock[] Blocks =>
            Viewer.GetVisualDescendants().OfType<MarkdownSelectableTextBlock>().ToArray();

        /// <summary>
        /// The point on character <paramref name="index"/> of <paramref name="block"/>, in the window, a
        /// <paramref name="fraction"/> of the way across it.
        /// </summary>
        public Point On(TextBlock block, int index, double fraction = 0.25)
        {
            var character = block.TextLayout.HitTestTextRange(index, 1).First();
            var origin = block.TranslatePoint(default, Window)!.Value;
            return new Point(origin.X + block.Padding.Left + character.X + character.Width * fraction,
                origin.Y + block.Padding.Top + character.Y + character.Height / 2);
        }

        /// <summary>The point on the first character of <paramref name="text"/> in <paramref name="block"/>.</summary>
        public Point On(TextBlock block, string text, double fraction = 0.25) =>
            On(block, MarkdownSelectableTextBlock.ExtractPlainText(block.Inlines!).IndexOf(text, StringComparison.Ordinal), fraction);

        /// <summary>Presses and releases the left button <paramref name="count"/> times at <paramref name="point"/>.</summary>
        public void Click(Point point, int count)
        {
            for (var i = 0; i < count; i++)
            {
                Window.MouseDown(point, MouseButton.Left);
                Window.MouseUp(point, MouseButton.Left);
            }
        }

        /// <summary>Clicks <paramref name="count"/> times at <paramref name="from"/>, with the last press dragged to <paramref name="to"/>.</summary>
        public void ClickAndDrag(Point from, int count, Point to)
        {
            Click(from, count - 1);
            Window.MouseDown(from, MouseButton.Left);
            Window.MouseMove(from + new Vector(0, 5), RawInputModifiers.LeftMouseButton);
            Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Window.MouseUp(to, MouseButton.Left);
        }

        public void Dispose() => Window.Close();
    }

    private static Fixture Show(string markdown, Thickness padding = default)
    {
        var viewer = new MarkdownViewer
        {
            Template = ScrollingViewerTemplate.Create(),
            Padding = padding,
            Markdown = markdown,
        };
        var window = new Window { Width = 500, Height = 400, Content = viewer };
        // The headless text drawing has no hit-testable glyphs; a transparent background stands in.
        window.Styles.Add(new Style(x => x.OfType<MarkdownSelectableTextBlock>())
        {
            Setters = { new Setter(TextBlock.BackgroundProperty, Brushes.Transparent) },
        });
        window.Show();
        window.UpdateLayout();
        return new Fixture(window, viewer);
    }

    private const string Paragraph = "First paragraph with a few words to double-click.";

    [AvaloniaFact]
    public void A_double_click_selects_the_word_under_the_pointer()
    {
        using var f = Show(Paragraph);

        f.Click(f.On(f.Blocks[0], "words"), 2);

        Assert.Equal("words", f.Viewer.SelectedText);
        Assert.True(f.Viewer.HasSelection);
    }

    [AvaloniaFact]
    public void A_double_click_on_the_right_half_of_a_word_s_last_letter_selects_that_word()
    {
        using var f = Show(Paragraph);
        var block = f.Blocks[0];

        f.Click(f.On(block, Paragraph.IndexOf("few", StringComparison.Ordinal) + 2, 0.9), 2);

        Assert.Equal("few", f.Viewer.SelectedText);
    }

    [AvaloniaTheory]
    [InlineData("Don't stop", "Don't", "Don't")]
    [InlineData("It isn’t here", "n’t", "isn’t")]
    [InlineData("Pi is 3.14 or so", "14", "3.14")]
    [InlineData("About 1,000 people", "000", "1,000")]
    [InlineData("snake_case name", "case", "snake_case")]
    [InlineData("The end.", "end", "end")]
    [InlineData("Ends with 'quotes' here", "quotes", "quotes")]
    [InlineData("a, b", ",", ",")]
    [InlineData("double-click", "click", "click")]
    [InlineData("שלום עולם יפה", "עולם", "עולם")]
    // Letters and symbols outside the Basic Multilingual Plane, written as surrogate pairs.
    [InlineData("ab\U0001D400cd x", "cd", "ab\U0001D400cd")]
    [InlineData("a smile \U0001F600 here", "\U0001F600", "\U0001F600")]
    public void A_double_click_selects_a_word_with_its_inner_apostrophes_and_number_separators(string text, string at, string word)
    {
        using var f = Show(text);

        f.Click(f.On(f.Blocks[0], at), 2);

        Assert.Equal(word, f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_double_click_between_words_selects_the_spaces()
    {
        using var f = Show("one   two");

        f.Click(f.On(f.Blocks[0], 4), 2);

        Assert.Equal("   ", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_double_click_on_the_spaces_that_end_a_code_block_selects_them()
    {
        using var f = Show("```\nab   \n```");
        var code = f.Viewer.GetVisualDescendants().OfType<TextBlock>()
            .First(block => block.Inlines is { } inlines && MarkdownSelectableTextBlock.ExtractPlainText(inlines).StartsWith("ab", StringComparison.Ordinal));

        f.Click(f.On(code, 3), 2);

        Assert.Equal("   ", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_double_click_in_formatted_text_selects_across_the_formatting_inside_a_word()
    {
        using var f = Show("Some **bold**er text");

        f.Click(f.On(f.Blocks[0], "er"), 2);

        Assert.Equal("bolder", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_triple_click_selects_the_paragraph()
    {
        using var f = Show(Paragraph + "\n\nSecond paragraph after a gap.");

        f.Click(f.On(f.Blocks[0], "few"), 3);

        Assert.Equal(Paragraph, f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_triple_click_on_an_empty_line_of_a_code_block_selects_none_of_the_next_line()
    {
        using var f = Show("```\nline one\n\nline three\n```");
        var code = f.Viewer.GetVisualDescendants().OfType<TextBlock>()
            .First(block => block.Inlines is { } inlines && MarkdownSelectableTextBlock.ExtractPlainText(inlines).StartsWith("line one", StringComparison.Ordinal));

        f.Click(f.On(code, 9), 3);

        Assert.Equal(string.Empty, f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_triple_click_past_the_end_of_a_line_of_a_code_block_selects_that_line()
    {
        using var f = Show("```\nline one\nline two\n```");
        var code = f.Viewer.GetVisualDescendants().OfType<TextBlock>()
            .First(block => block.Inlines is { } inlines && MarkdownSelectableTextBlock.ExtractPlainText(inlines).StartsWith("line one", StringComparison.Ordinal));
        var end = f.On(code, "one", 0.9);

        f.Click(end + new Vector(100, 0), 3);

        Assert.Equal("line one", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_triple_click_in_a_code_block_selects_the_line()
    {
        using var f = Show("```\nline one\nline two\nline three\n```");
        var code = f.Viewer.GetVisualDescendants().OfType<TextBlock>()
            .First(block => block.Text?.Contains("line two", StringComparison.Ordinal) == true
                || (block.Inlines is { } inlines && MarkdownSelectableTextBlock.ExtractPlainText(inlines).Contains("line two", StringComparison.Ordinal)));

        f.Click(f.On(code, "two"), 3);

        Assert.Equal("line two", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_drag_after_a_double_click_extends_the_selection_a_word_at_a_time()
    {
        using var f = Show(Paragraph);
        var block = f.Blocks[0];

        f.ClickAndDrag(f.On(block, "few"), 2, f.On(block, "words", 0.5));

        Assert.Equal("few words", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_drag_back_after_a_double_click_keeps_the_first_word_and_extends_to_the_start_of_a_word()
    {
        using var f = Show(Paragraph);
        var block = f.Blocks[0];

        f.ClickAndDrag(f.On(block, "few"), 2, f.On(block, "with", 0.6));

        Assert.Equal("with a few", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_drag_after_a_triple_click_extends_the_selection_a_paragraph_at_a_time()
    {
        using var f = Show(Paragraph + "\n\nSecond paragraph after a gap.\n\nThird.");

        f.ClickAndDrag(f.On(f.Blocks[0], "few"), 3, f.On(f.Blocks[1], "after"));

        Assert.Equal(Paragraph + "\nSecond paragraph after a gap.", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_double_click_past_the_end_of_a_short_line_selects_its_last_word()
    {
        using var f = Show("Short line\n\nSecond paragraph", new Thickness(0, 0, 180, 0));
        var line = f.On(f.Blocks[0], "line");
        var origin = f.Viewer.TranslatePoint(default, f.Window)!.Value;
        var press = new Point(origin.X + f.Viewer.Bounds.Width - 90, line.Y);

        f.Click(press, 2);

        Assert.Equal("line", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_triple_click_left_of_a_paragraph_selects_it()
    {
        using var f = Show(Paragraph + "\n\nSecond paragraph after a gap.", new Thickness(100, 0, 0, 0));
        var text = f.On(f.Blocks[1], "paragraph");
        var viewerLeft = f.Viewer.TranslatePoint(default, f.Window)!.Value.X;

        f.Click(new Point(viewerLeft + 20, text.Y), 3);

        Assert.Equal("Second paragraph after a gap.", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_double_click_on_a_link_raises_LinkClicked_once_and_selects_the_word()
    {
        using var f = Show("Read [the manual](https://example.com/) first.");
        var urls = new List<string>();
        f.Viewer.LinkClicked += (_, e) => { urls.Add(e.Url); e.Handled = true; };

        f.Click(f.On(f.Blocks[0], "manual"), 2);

        Assert.Equal(["https://example.com/"], urls);
        Assert.Equal("manual", f.Viewer.SelectedText);
    }

    [AvaloniaFact]
    public void A_double_click_raises_SelectionChanged_with_the_word_selected()
    {
        using var f = Show(Paragraph);
        var seen = new List<string>();
        f.Viewer.SelectionChanged += (_, _) => seen.Add(f.Viewer.SelectedText);

        f.Click(f.On(f.Blocks[0], "words"), 2);

        Assert.Equal("words", seen[^1]);
    }
}
