// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer;

public class MarkdownViewerInteractionTests
{
    private sealed record Fixture(Window Window, MarkdownViewer Viewer, MarkdownSelectableTextBlock[] Blocks) : IDisposable
    {
        public void Dispose() => Window.Close();
    }

    private const string TwoParagraphs = """
        First paragraph

        Second paragraph
        """;

    private const string LinkAfterIntro = """
        Intro

        [link](https://example.com/) tail
        """;

    private const string LinkThenPlainWords = """
        Intro

        [link](https://example.com/) plain words
        """;

    private const string AlphaBeta = """
        Alpha

        Beta
        """;

    // Under a real renderer the text runs themselves are hit-testable. The headless text
    // drawing contributes no hit-testable glyph geometry, so a transparent background stands
    // in for it and covers each block's whole row; test points must therefore stay on text.
    private static void MakeTextBlocksHitTestable(Window window) =>
        window.Styles.Add(new Style(x => x.OfType<MarkdownSelectableTextBlock>())
        {
            Setters = { new Setter(TextBlock.BackgroundProperty, Brushes.Transparent) },
        });

    private static Fixture Show(string markdown)
    {
        var viewer = new MarkdownViewer { Markdown = markdown };
        var window = new Window { Width = 400, Height = 300, Content = viewer };
        MakeTextBlocksHitTestable(window);
        window.Show();
        return new Fixture(window, viewer, viewer.GetVisualDescendants().OfType<MarkdownSelectableTextBlock>().ToArray());
    }

    private static Point At(Window window, TextBlock block, int index)
    {
        var caret = block.TextLayout.HitTestTextPosition(index);
        var origin = block.TranslatePoint(new Point(0, 0), window)!.Value;
        return new Point(origin.X + block.Padding.Left + caret.X + 0.5, origin.Y + block.Padding.Top + caret.Y + caret.Height / 2);
    }

    private static void Click(Window window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    [AvaloniaFact]
    public void Dragging_across_paragraphs_selects_the_spanned_text()
    {
        using var f = Show(TwoParagraphs);

        f.Window.MouseDown(At(f.Window, f.Blocks[0], 3), MouseButton.Left);
        f.Window.MouseMove(At(f.Window, f.Blocks[1], 5), RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(At(f.Window, f.Blocks[1], 5), MouseButton.Left);

        Assert.Equal("st paragraph\nSecon", f.Viewer.GetSelectedText());
        Assert.True(f.Viewer.IsFocused);
    }

    [AvaloniaTheory]
    [InlineData("ראשון עם [קישור](https://example.com/)")]
    [InlineData("- פריט ראשון עם **הדגשה** ו[קישור](https://example.com/)")]
    [InlineData("> ציטוט עם [קישור](https://example.com/) באמצע")]
    public void Clicking_a_link_in_right_to_left_text_raises_LinkClicked(string markdown)
    {
        using var f = Show(markdown);
        var urls = new List<string>();
        f.Viewer.LinkClicked += (_, e) => { urls.Add(e.Url); e.Handled = true; };
        var block = Assert.Single(f.Blocks);
        var start = MarkdownSelectableTextBlock.ExtractPlainText(block.Inlines!).IndexOf("קישור", StringComparison.Ordinal);
        var link = Assert.Single(block.TextLayout.HitTestTextRange(start, "קישור".Length));
        var origin = block.TranslatePoint(new Point(block.Padding.Left, block.Padding.Top), f.Window)!.Value;

        Click(f.Window, origin + link.Center);

        Assert.Equal(["https://example.com/"], urls);
    }

    [AvaloniaFact]
    public void Click_with_tiny_jitter_on_a_link_raises_LinkClicked_and_selects_nothing()
    {
        using var f = Show(LinkAfterIntro);
        var urls = new List<string>();
        f.Viewer.LinkClicked += (_, e) => { urls.Add(e.Url); e.Handled = true; };
        var start = At(f.Window, f.Blocks[1], 1);

        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(start + new Vector(1, 0), RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(start + new Vector(1, 0), MouseButton.Left);

        Assert.Equal(["https://example.com/"], urls);
        Assert.Equal(string.Empty, f.Viewer.GetSelectedText());
    }

    [AvaloniaFact]
    public void Dragging_over_a_link_selects_instead_of_clicking()
    {
        using var f = Show(LinkAfterIntro);
        var clicks = 0;
        f.Viewer.LinkClicked += (_, e) => { clicks++; e.Handled = true; };

        f.Window.MouseDown(At(f.Window, f.Blocks[1], 0), MouseButton.Left);
        f.Window.MouseMove(At(f.Window, f.Blocks[1], 3), RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(At(f.Window, f.Blocks[1], 3), MouseButton.Left);

        Assert.Equal(0, clicks);
        Assert.Equal("lin", f.Viewer.GetSelectedText());
        Assert.Null(f.Blocks[1].Cursor);
    }

    [AvaloniaFact]
    public void Moving_exactly_the_drag_threshold_is_still_a_click()
    {
        using var f = Show(LinkAfterIntro);
        var urls = new List<string>();
        f.Viewer.LinkClicked += (_, e) => { urls.Add(e.Url); e.Handled = true; };
        // Integral coordinates keep the 3px move exact in floating point, so the distance equals
        // the threshold with no rounding error.
        var caret = At(f.Window, f.Blocks[1], 1);
        var start = new Point(Math.Floor(caret.X), Math.Floor(caret.Y));

        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(start + new Vector(3, 0), RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(start + new Vector(3, 0), MouseButton.Left);

        Assert.Equal(["https://example.com/"], urls);
    }

    [AvaloniaFact]
    public void Moving_past_the_drag_threshold_vertically_turns_the_press_into_a_drag()
    {
        using var f = Show(LinkAfterIntro);
        var clicks = 0;
        f.Viewer.LinkClicked += (_, e) => { clicks++; e.Handled = true; };
        var start = At(f.Window, f.Blocks[1], 1);
        var end = start + new Vector(0, 4);
        Assert.True(end.Y < f.Blocks[1].TranslatePoint(new Point(0, f.Blocks[1].Bounds.Height), f.Window)!.Value.Y);

        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(end, MouseButton.Left);

        Assert.Equal(0, clicks);
    }

    [AvaloniaFact]
    public void Drag_moves_are_handled_but_hover_moves_are_not()
    {
        using var f = Show(TwoParagraphs);
        var bubbled = 0;
        f.Viewer.AddHandler(InputElement.PointerMovedEvent, (_, _) => bubbled++, RoutingStrategies.Bubble);

        f.Window.MouseMove(At(f.Window, f.Blocks[0], 2));
        Assert.Equal(1, bubbled);

        f.Window.MouseDown(At(f.Window, f.Blocks[0], 3), MouseButton.Left);
        f.Window.MouseMove(At(f.Window, f.Blocks[1], 5), RawInputModifiers.LeftMouseButton);
        Assert.Equal(1, bubbled);
    }

    [AvaloniaFact]
    public void Right_button_press_keeps_the_current_selection()
    {
        using var f = Show(AlphaBeta);
        f.Viewer.SelectAll();

        f.Window.MouseDown(At(f.Window, f.Blocks[1], 1), MouseButton.Right);
        f.Window.MouseUp(At(f.Window, f.Blocks[1], 1), MouseButton.Right);

        Assert.Equal("Alpha\nBeta", f.Viewer.GetSelectedText());
    }

    [AvaloniaFact]
    public void Hovering_a_link_shows_the_hand_cursor_and_plain_text_resets_it()
    {
        using var f = Show(LinkThenPlainWords);

        f.Window.MouseMove(At(f.Window, f.Blocks[1], 1));
        Assert.NotSame(Cursor.Default, f.Blocks[1].Cursor);
        Assert.NotNull(f.Blocks[1].Cursor);

        f.Window.MouseMove(At(f.Window, f.Blocks[1], 8));
        Assert.Same(Cursor.Default, f.Blocks[1].Cursor);
    }

    [AvaloniaFact]
    public async Task Select_all_and_copy_hotkeys_select_and_copy_the_document()
    {
        using var f = Show(AlphaBeta);
        var hotkeys = Application.Current!.PlatformSettings!.HotkeyConfiguration;
        var selectAll = hotkeys.SelectAll.First();
        var copy = hotkeys.Copy.First();
        f.Viewer.Focus();

        f.Window.KeyPress(selectAll.Key, (RawInputModifiers)selectAll.KeyModifiers, PhysicalKey.None, null);
        Assert.Equal("Alpha\nBeta", f.Viewer.GetSelectedText());

        f.Window.KeyPress(copy.Key, (RawInputModifiers)copy.KeyModifiers, PhysicalKey.None, null);
        await Dispatcher.UIThread.InvokeAsync(() => { });
        Assert.Equal("Alpha\nBeta".ReplaceLineEndings(), await f.Window.Clipboard!.TryGetTextAsync());
    }

    [AvaloniaFact]
    public void Handled_hotkeys_do_not_bubble_but_other_keys_do()
    {
        using var f = Show(AlphaBeta);
        var hotkeys = Application.Current!.PlatformSettings!.HotkeyConfiguration;
        var bubbled = new List<Key>();
        f.Window.AddHandler(InputElement.KeyDownEvent, (_, e) => bubbled.Add(e.Key), RoutingStrategies.Bubble);
        f.Viewer.Focus();

        foreach (var gesture in hotkeys.SelectAll.Concat(hotkeys.Copy))
            f.Window.KeyPress(gesture.Key, (RawInputModifiers)gesture.KeyModifiers, PhysicalKey.None, null);
        Assert.Empty(bubbled);

        f.Window.KeyPress(Key.Q, RawInputModifiers.None, PhysicalKey.None, null);
        Assert.Equal([Key.Q], bubbled);
    }

    [AvaloniaFact]
    public void CopyToClipboardAsync_outside_a_window_is_a_no_op()
    {
        var viewer = new MarkdownViewer { Markdown = "Alpha" };
        viewer.SelectAll();

        Assert.True(viewer.CopyToClipboardAsync().IsCompletedSuccessfully);
    }

    [AvaloniaFact]
    public void Same_document_link_scrolls_to_anchor_instead_of_raising_LinkClicked()
    {
        var viewer = new MarkdownViewer();
        viewer.Template = ScrollingViewerTemplate.Create();
        var leading = string.Join("\n\n", Enumerable.Range(0, 40).Select(i => $"Paragraph {i}"));
        var trailing = string.Join("\n\n", Enumerable.Range(0, 40).Select(i => $"Trailing paragraph {i}"));
        viewer.Markdown = $"""
            [go](#target-heading)

            {leading}

            ## Target Heading

            {trailing}
            """;
        var window = new Window { Width = 400, Height = 200, Content = viewer };
        MakeTextBlocksHitTestable(window);
        window.Show();
        try
        {
            var clicks = 0;
            viewer.LinkClicked += (_, _) => clicks++;
            var scrollViewer = viewer.GetVisualDescendants().OfType<ScrollViewer>().Single();
            var link = viewer.GetVisualDescendants().OfType<MarkdownSelectableTextBlock>().First();
            var heading = viewer.GetVisualDescendants().OfType<TextBlock>().Single(tb => tb.Classes.Contains("markdown-h2"));
            var expectedY = heading.TranslatePoint(new Point(0, 0), scrollViewer)!.Value.Y - 16;

            Click(window, At(window, link, 0));

            Assert.Equal(0, clicks);
            Assert.Equal(expectedY, scrollViewer.Offset.Y, 3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void Clicking_a_footnote_reference_scrolls_to_its_definition(int reference, int footnote)
    {
        // The demo's footnote paragraph, narrow enough to wrap: references after the first
        // sit on later lines, which a hit test that only accepted the first line ignored.
        var viewer = new MarkdownViewer { Template = ScrollingViewerTemplate.Create() };
        var filler = string.Join("\n\n", Enumerable.Range(0, 40).Select(i => $"Paragraph {i}"));
        // Long enough that both definitions can scroll to the top of the viewport.
        var longText = string.Join(" ", Enumerable.Repeat("word", 300));
        viewer.Markdown = $"""
            The CommonMark spec does not define footnotes, but Markdig supports them.[^1]
            You can reference the same note multiple times.[^1]
            Or add a second footnote.[^2]

            {filler}

            [^1]: This is the first footnote definition.
            [^2]: This is the second footnote definition. {longText}
            """;
        var window = new Window { Width = 1400, Height = 200, Content = viewer };
        MakeTextBlocksHitTestable(window);
        window.Show();
        try
        {
            var scrollViewer = viewer.GetVisualDescendants().OfType<ScrollViewer>().Single();
            var paragraph = viewer.GetVisualDescendants().OfType<MarkdownSelectableTextBlock>().First();
            var text = MarkdownSelectableTextBlock.ExtractPlainText(paragraph.Inlines!);
            var index = -1;
            for (var i = 0; i <= reference; i++)
                index = text.IndexOf('[', index + 1);
            var firstLineLength = paragraph.TextLayout.TextLines[0].Length;
            Assert.True(text.IndexOf('[') < firstLineLength && text.LastIndexOf('[') >= firstLineLength,
                "test assumes the first reference is on the first line and the last one wraps");

            var row = viewer.GetVisualDescendants().OfType<Grid>()
                .Where(g => g.Classes.Contains("markdown-footnote-item"))
                .ElementAt(footnote - 1);
            var expectedY = row.TranslatePoint(new Point(0, 0), scrollViewer)!.Value.Y - 16;

            Click(window, At(window, paragraph, index + 1));

            Assert.Equal(expectedY, scrollViewer.Offset.Y, 3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("target-heading", true)]
    [InlineData("no-such-anchor", false)]
    public void ScrollToAnchor_without_a_templated_scroll_viewer_brings_the_anchor_into_view(string anchor, bool scrolls)
    {
        var viewer = new MarkdownViewer
        {
            Markdown = $"""
                {string.Join("\n\n", Enumerable.Range(0, 40).Select(i => $"Paragraph {i}"))}

                ## Target Heading
                """,
        };
        var outer = new ScrollViewer { Content = viewer };
        var window = new Window { Width = 400, Height = 200, Content = outer };
        window.Show();
        try
        {
            viewer.ScrollToAnchor(anchor);
            window.UpdateLayout();

            Assert.Equal(scrolls, outer.Offset.Y > 0);
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class FakeLauncher(Exception? failure = null) : ILauncher
    {
        public List<Uri> Launched { get; } = [];

        public Task<bool> LaunchUriAsync(Uri uri)
        {
            Launched.Add(uri);
            return failure is null ? Task.FromResult(true) : Task.FromException<bool>(failure);
        }

        public Task<bool> LaunchFileAsync(IStorageItem storageItem) => Task.FromResult(false);
    }

    [AvaloniaFact]
    public async Task Launching_a_link_hands_its_address_to_the_launcher()
    {
        var launcher = new FakeLauncher();
        var uri = new Uri("https://example.com/");

        await MarkdownViewer.LaunchAsync(launcher, uri);

        Assert.Equal([uri], launcher.Launched);
    }

    private sealed class LogSink : ILogSink
    {
        public List<(LogEventLevel Level, string Area, object?[] Values)> Events { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) => true;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Events.Add((level, area, []));

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
            Events.Add((level, area, propertyValues));
    }

    [AvaloniaFact]
    public async Task A_launcher_that_throws_does_not_end_the_application_and_logs_a_warning()
    {
        // OnLinkClicked is async void: an exception escaping it reaches the dispatcher.
        var failure = new InvalidOperationException("No application handles this scheme.");
        var launcher = new FakeLauncher(failure);
        var uri = new Uri("custom:thing");
        var sink = new LogSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        Exception? exception;
        try
        {
            exception = await Record.ExceptionAsync(() => MarkdownViewer.LaunchAsync(launcher, uri));
        }
        finally
        {
            Logger.Sink = previous;
        }

        Assert.Null(exception);
        Assert.Single(launcher.Launched);
        var warning = Assert.Single(sink.Events, e => e.Level == LogEventLevel.Warning);
        Assert.Equal(LogArea.Control, warning.Area);
        Assert.Equal([uri, failure], warning.Values);
    }
}
