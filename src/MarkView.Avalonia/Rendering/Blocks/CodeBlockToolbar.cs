// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Markdig.Syntax;

namespace MarkView.Avalonia.Rendering.Blocks;

/// <summary>
/// Writes a code block, preceded by a toolbar with its language and a copy button when the
/// renderer enables them, and lays its code out with the renderer's line-number, wrapping,
/// scrolling and height options. Shared by every code block renderer, including those of the
/// extension packages.
/// </summary>
internal static class CodeBlockToolbar
{
    /// <summary>How long the copy button keeps its <c>copied</c> class after a copy.</summary>
    internal static readonly TimeSpan CopiedFeedbackDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Writes <paramref name="border"/> (the <c>markdown-code-block</c>) as is when the toolbar
    /// would be empty, or inside a <c>markdown-code-container</c> panel below a
    /// <c>markdown-code-header</c> otherwise. The code block itself is the same either way, so
    /// styles and text selection that target it keep working. When <paramref name="border"/>
    /// holds the code's <see cref="TextBlock"/>, the code is first laid out as described in
    /// <see cref="LayOut"/>. The copy button copies what <paramref name="code"/> returns, the code of
    /// <paramref name="block"/> by default.
    /// </summary>
    public static void Write(AvaloniaRenderer renderer, Border border, CodeBlock block, string? language, Func<string>? code = null)
    {
        if (border.Child is TextBlock text)
            LayOut(renderer, border, text, block.Lines.Count);

        var showLanguage = renderer.ShowCodeBlockLanguage && !string.IsNullOrEmpty(language);
        var showCopyButton = renderer.ShowCodeBlockCopyButton;
        if (!showLanguage && !showCopyButton)
        {
            renderer.ApplyTheme(border, "MarkdownCodeBlockTheme");
            renderer.WriteBlock(border);
            return;
        }
        renderer.ApplyTheme(border, "MarkdownToolbarCodeBlockTheme");

        var toolbar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        if (showLanguage)
        {
            var label = new TextBlock { Text = language, VerticalAlignment = VerticalAlignment.Center };
            label.Classes.Add("markdown-code-language");
            renderer.ApplyTheme(label, "MarkdownCodeLanguageTheme");
            toolbar.Children.Add(label);
        }
        if (showCopyButton)
        {
            var button = CreateCopyButton(code ?? (() => GetCode(block)), MarkdownCopyOrigin.CodeBlock);
            Grid.SetColumn(button, 1);
            toolbar.Children.Add(button);
        }

        var header = new Border { Child = toolbar };
        header.Classes.Add("markdown-code-header");
        renderer.ApplyTheme(header, "MarkdownCodeHeaderTheme");

        var container = new StackPanel();
        container.Classes.Add("markdown-code-container");
        renderer.ApplyTheme(container, "MarkdownCodeContainerTheme");
        container.Children.Add(header);
        container.Children.Add(border);

        renderer.WriteBlock(container);
    }

    /// <summary>
    /// Applies the renderer's code block options to <paramref name="code"/>, the only child of
    /// <paramref name="border"/>: wrapping its lines, putting it next to a
    /// <c>markdown-code-line-numbers</c> gutter in a two-column <see cref="Grid"/>, and scrolling
    /// the code in a <c>markdown-code-scroll</c> <see cref="ScrollViewer"/> when unwrapped
    /// horizontal scrolling or a maximum height is set. With none of them set, the block keeps the
    /// code as its only child.
    /// </summary>
    private static void LayOut(AvaloniaRenderer renderer, Border border, TextBlock code, int lineCount)
    {
        border.Child = null;
        var fixedGutter = renderer.ScrollCodeBlocksHorizontally
            && !renderer.WrapCodeBlockLines
            && renderer.ShowCodeBlockLineNumbers;
        border.Child = fixedGutter
            ? LayOutHorizontallyScrollableLines(renderer, border, code, lineCount)
            : CapHeight(renderer, border, LayOutLines(renderer, code, 1, lineCount, sharedGutter: false));
    }

    /// <summary>
    /// Applies the renderer's code options to <paramref name="code"/>, which holds <paramref name="lineCount"/> lines of
    /// a code block from line <paramref name="firstLine"/> (1 for the first), and returns the control to show in its
    /// place: the code itself, or a two-column <see cref="Grid"/> with a <c>markdown-code-line-numbers</c> gutter
    /// before it. With <paramref name="sharedGutter"/>, the gutter column is in the <c>MarkdownCodeLineNumbers</c>
    /// shared size group, so the gutters of the chunks of one block (see <see cref="GrowingCodeBlock"/>) line up.
    /// </summary>
    internal static Control LayOutLines(AvaloniaRenderer renderer, TextBlock code, int firstLine, int lineCount, bool sharedGutter)
    {
        renderer.ApplyTheme(code, "MarkdownCodeTheme");
        var wrap = renderer.WrapCodeBlockLines;
        if (wrap)
            code.TextWrapping = TextWrapping.Wrap;

        if (!renderer.ShowCodeBlockLineNumbers)
            return code;

        var numbers = CreateLineNumbers(renderer, lineCount, firstLine);
        // A wrapped line takes several rows of the code, and the gutter leaves all but its
        // first blank; which lines wrap is only known once the code is laid out at its width.
        if (wrap)
            code.SizeChanged += (_, _) => numbers.Text = LineNumbers(
                code.TextLayout, MarkdownSelectableTextBlock.ExtractPlainText(code.Inlines!), lineCount, firstLine);

        Grid.SetColumn(code, 1);
        var columns = sharedGutter
            ? new ColumnDefinitions { new(GridLength.Auto) { SharedSizeGroup = "MarkdownCodeLineNumbers" }, new(GridLength.Star) }
            : new ColumnDefinitions("Auto,*");
        return new Grid { ColumnDefinitions = columns, Children = { numbers, code } };
    }

    private static TextBlock CreateLineNumbers(AvaloniaRenderer renderer, int lineCount, int firstLine)
    {
        // The numbers are a text block of their own, which text selection never registers, so
        // they are neither highlighted nor copied with the code.
        var numbers = new TextBlock { Text = LineNumbers(lineCount, firstLine), TextAlignment = TextAlignment.Right };
        numbers.Classes.Add("markdown-code-line-numbers");
        renderer.ApplyTheme(numbers, "MarkdownCodeLineNumbersTheme");
        // Nor are they read out by screen readers.
        AutomationRoles.Hide(numbers);
        return numbers;
    }

    /// <summary>
    /// Puts <paramref name="content"/> in a <c>markdown-code-scroll</c> <see cref="ScrollViewer"/> when
    /// unwrapped horizontal scrolling or a maximum height is set, using one viewer for both directions.
    /// </summary>
    internal static Control CapHeight(AvaloniaRenderer renderer, Border border, Control content)
    {
        var hasMaximumHeight = !double.IsPositiveInfinity(renderer.CodeBlockMaxHeight);
        var scrollHorizontally = renderer.ScrollCodeBlocksHorizontally && !renderer.WrapCodeBlockLines;
        if (!hasMaximumHeight && !scrollHorizontally)
        {
            return content;
        }

        if (hasMaximumHeight)
        {
            border.MaxHeight = renderer.CodeBlockMaxHeight;
        }

        // ScrollContentPresenter maps Shift+wheel to horizontal movement and chains at a scroll limit.
        var paddedContent = new Border { Child = content };
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = scrollHorizontally ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = hasMaximumHeight ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            Content = paddedContent,
        };
        scroll.Classes.Add("markdown-code-scroll");
        FollowBlockPadding(border, scroll, paddedContent, scroll);
        return scroll;
    }

    private static Control LayOutHorizontallyScrollableLines(AvaloniaRenderer renderer, Border border, TextBlock code, int lineCount)
    {
        renderer.ApplyTheme(code, "MarkdownCodeTheme");
        var numbers = CreateLineNumbers(renderer, lineCount, 1);
        var hasMaximumHeight = !double.IsPositiveInfinity(renderer.CodeBlockMaxHeight);
        if (hasMaximumHeight)
        {
            border.MaxHeight = renderer.CodeBlockMaxHeight;
        }

        var codeScroll = new ScrollViewer
        {
            FlowDirection = FlowDirection.LeftToRight,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = hasMaximumHeight ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            Content = new Border { Child = code },
        };
        codeScroll.Classes.Add("markdown-code-scroll");

        var gutterContent = new Border { Child = numbers };
        Control gutter = gutterContent;
        if (hasMaximumHeight)
        {
            var gutterScroll = new ScrollViewer
            {
                FlowDirection = FlowDirection.LeftToRight,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Content = gutterContent,
            };
            gutterScroll.Classes.Add("markdown-code-line-numbers-scroll");
            SynchronizeVerticalOffsets(gutterScroll, codeScroll);
            gutter = gutterScroll;
        }

        Grid.SetColumn(codeScroll, 1);
        var grid = new Grid
        {
            FlowDirection = FlowDirection.LeftToRight,
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Children = { gutter, codeScroll },
        };
        FollowBlockPadding(border, grid, (Border)codeScroll.Content!, codeScroll, gutterContent);
        return grid;
    }

    private static void SynchronizeVerticalOffsets(ScrollViewer gutter, ScrollViewer code)
    {
        // The gutter stays outside the horizontal scroller, so both viewers must share vertical movement.
        var synchronizing = false;
        void Sync(object? sender, ScrollChangedEventArgs e)
        {
            if (synchronizing)
            {
                return;
            }

            var source = (ScrollViewer)sender!;
            var target = ReferenceEquals(source, gutter) ? code : gutter;
            var offset = target.Offset.WithY(source.Offset.Y);
            if (offset == target.Offset)
            {
                return;
            }

            synchronizing = true;
            try
            {
                target.Offset = offset;
            }
            finally
            {
                synchronizing = false;
            }
        }

        gutter.ScrollChanged += Sync;
        code.ScrollChanged += Sync;
    }

    private static void FollowBlockPadding(Border block, Control viewport, Border codeContent,
        ScrollViewer codeScroll, Border? gutterContent = null)
    {
        var hookedScrollBars = new HashSet<ScrollBar>();

        void UpdatePadding()
        {
            var padding = block.Padding;
            var extraBottom = codeScroll.Extent.Width > codeScroll.Viewport.Width
                ? Math.Max(0, ScrollBarThickness(codeScroll, Orientation.Horizontal) - padding.Bottom)
                : 0;
            var extraRight = codeScroll.Extent.Height > codeScroll.Viewport.Height
                ? Math.Max(0, ScrollBarThickness(codeScroll, Orientation.Vertical) - padding.Right)
                : 0;
            viewport.Margin = new Thickness(-padding.Left, -padding.Top, -padding.Right, -padding.Bottom);
            codeContent.Margin = new Thickness(
                gutterContent is null ? padding.Left : 0,
                padding.Top,
                padding.Right + extraRight,
                padding.Bottom + extraBottom);
            if (gutterContent is not null)
            {
                gutterContent.Margin = new Thickness(padding.Left, padding.Top, 0, padding.Bottom + extraBottom);
            }

            foreach (var scrollBar in codeScroll.GetVisualDescendants().OfType<ScrollBar>())
            {
                if (hookedScrollBars.Add(scrollBar))
                {
                    scrollBar.SizeChanged += OnSizeChanged;
                }
            }
        }

        void OnBlockPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Border.PaddingProperty)
            {
                UpdatePadding();
            }
        }

        void OnScrollChanged(object? sender, ScrollChangedEventArgs e) => UpdatePadding();
        void OnSizeChanged(object? sender, SizeChangedEventArgs e) => UpdatePadding();

        block.PropertyChanged += OnBlockPropertyChanged;
        codeScroll.ScrollChanged += OnScrollChanged;
        codeScroll.SizeChanged += OnSizeChanged;
        viewport.SizeChanged += OnSizeChanged;
        UpdatePadding();
    }

    private static double ScrollBarThickness(ScrollViewer scrollViewer, Orientation orientation)
    {
        var scrollBar = scrollViewer.GetVisualDescendants().OfType<ScrollBar>()
            .FirstOrDefault(bar => bar.Orientation == orientation);
        return orientation == Orientation.Horizontal ? scrollBar?.Bounds.Height ?? 0 : scrollBar?.Bounds.Width ?? 0;
    }

    /// <summary>Returns <paramref name="lineCount"/> numbers from <paramref name="first"/> on, one per line.</summary>
    internal static string LineNumbers(int lineCount, int first = 1)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < lineCount; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append(first + i);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Returns one line per row of <paramref name="layout"/>, the layout of <paramref name="text"/>,
    /// holding the number of the code line that starts on that row, or nothing for the rows a
    /// wrapped line continues on. The first code line is number <paramref name="first"/>.
    /// </summary>
    internal static string LineNumbers(TextLayout layout, string text, int lineCount, int first = 1)
    {
        var sb = new StringBuilder();
        var number = 0;
        var rows = layout.TextLines;
        for (int i = 0; i < rows.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            // A code line starts on the first row and after each line break, not after a wrap. The
            // rows' own NewLineLength can't tell: it stays 0 after a LineBreak inline.
            var start = rows[i].FirstTextSourceIndex;
            if ((i == 0 || text[start - 1] == '\n') && number < lineCount)
                sb.Append(first + number++);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Returns the <see cref="TextBlock"/> holding the code of a <c>markdown-code-block</c>
    /// border, whichever options it was laid out with, or <c>null</c> when it holds anything else.
    /// </summary>
    internal static TextBlock? FindCode(Border codeBlock) => FindCode(codeBlock.Child);

    private static TextBlock? FindCode(object? content) => content switch
    {
        TextBlock code when !code.Classes.Contains("markdown-code-line-numbers") => code,
        ScrollViewer scroll when scroll.Classes.Contains("markdown-code-scroll") => FindCode(scroll.Content),
        ScrollViewer scroll when scroll.Classes.Contains("markdown-code-line-numbers-scroll") => null,
        Grid { Children: [TextBlock numbers, Control code] } when numbers.Classes.Contains("markdown-code-line-numbers") => FindCode(code),
        Grid { Children: [Border { Child: TextBlock numbers }, Control code] } when numbers.Classes.Contains("markdown-code-line-numbers") => FindCode(code),
        Grid { Children: [ScrollViewer gutter, Control code] } when gutter.Classes.Contains("markdown-code-line-numbers-scroll") => FindCode(code),
        Border border => FindCode(border.Child),
        _ => null,
    };

    /// <summary>
    /// Returns the <see cref="TextBlock"/> of each chunk of a <c>markdown-code-block</c> border written as a
    /// <see cref="GrowingCodeBlock"/>, in order, or <c>null</c> when the border holds anything else.
    /// </summary>
    internal static IEnumerable<TextBlock>? FindCodeChunks(Border codeBlock)
    {
        var chunks = FindChunks(codeBlock.Child);
        return chunks?.Children.Select(FindCode).OfType<TextBlock>();
    }

    private static StackPanel? FindChunks(object? content) => content switch
    {
        ScrollViewer scroll when scroll.Classes.Contains("markdown-code-scroll") => FindChunks(scroll.Content),
        Border border => FindChunks(border.Child),
        StackPanel chunks when chunks.Classes.Contains(GrowingCodeBlock.ChunksClass) => chunks,
        _ => null,
    };

    /// <summary>
    /// Creates a <c>markdown-code-copy</c> button that copies the text <paramref name="text"/> returns
    /// when it is clicked, reported to the viewer's <see cref="MarkdownViewer.CopyingToClipboard"/>
    /// handlers as coming from <paramref name="origin"/>, and takes the <c>copied</c> class for a moment
    /// once it did.
    /// </summary>
    internal static Button CreateCopyButton(Func<string> text, MarkdownCopyOrigin origin)
    {
        // The icon's geometry, the tooltip and the accessible name come from the theme, so they
        // can be restyled or translated, and can change with the "copied" class.
        var button = new Button { Content = new CopyIcon() };
        button.Classes.Add("markdown-code-copy");

        IDisposable? resetTimer = null;
        button.Click += async (_, e) =>
        {
            e.Handled = true;
            try
            {
                // In a viewer, the copy goes through its CopyingToClipboard event.
                if (!await CopyAsync(button, origin, text()))
                    return;
            }
            catch (Exception)
            {
                // Clipboard access can be refused (e.g. by the browser); there is nothing to report
                // it to, so the button just shows no confirmation.
                return;
            }

            button.Classes.Add("copied");
            resetTimer?.Dispose();
            resetTimer = DispatcherTimer.RunOnce(() => button.Classes.Remove("copied"), CopiedFeedbackDuration);
        };
        return button;
    }

    /// <summary>
    /// Copies <paramref name="text"/> through the viewer <paramref name="button"/> is in, or straight to the
    /// clipboard when it is in none. Returns whether anything was written.
    /// </summary>
    private static async Task<bool> CopyAsync(Button button, MarkdownCopyOrigin origin, string text)
    {
        if (button.FindAncestorOfType<MarkdownViewer>() is { } viewer)
            return await viewer.CopyAsync(origin, text);

        if (TopLevel.GetTopLevel(button)?.Clipboard is not { } clipboard)
            return false;
        // Like a copied selection, the text gets the platform's line endings.
        await clipboard.SetTextAsync(text.ReplaceLineEndings());
        return true;
    }

    /// <summary>Returns the code of <paramref name="block"/>, one line per source line.</summary>
    internal static string GetCode(CodeBlock block)
    {
        var lines = block.Lines;
        if (lines.Lines == null)
            return string.Empty;

        var sb = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append(lines.Lines[i].Slice.AsSpan());
        }
        return sb.ToString();
    }
}
