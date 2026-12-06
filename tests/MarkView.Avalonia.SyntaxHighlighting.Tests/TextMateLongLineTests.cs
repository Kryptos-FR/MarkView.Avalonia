// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Diagnostics;

using Avalonia.Media;

using TextMateSharp.Grammars;

using Xunit;

namespace MarkView.Avalonia.SyntaxHighlighting.Tests;

/// <summary>
/// Lines a TextMate grammar would take too long on, whose cost grows with the square of their length, are shown
/// in the block's plain colour. Builds no Avalonia object, so plain facts.
/// </summary>
public class TextMateLongLineTests
{
    private static string Code(int length) =>
        string.Concat(Enumerable.Repeat("var x = \"a\" + b; ", length / 17 + 1))[..length];

    private static Color? ColourOf(IBrush? brush) => (brush as ISolidColorBrush)?.Color;

    [Fact]
    public void A_line_at_the_length_limit_is_tokenised()
    {
        // A comment: few tokens, so well within the time limit on any machine.
        var line = "int x; // " + new string('a', TextMateHighlighter.MaxTokenizedLineLength - 10);

        var tokens = new TextMateHighlighter().Highlight(line.AsMemory(), "csharp")!;

        Assert.True(tokens.Count > 1);
        Assert.Equal(line, string.Concat(tokens.Select(t => t.Text)));
    }

    [Fact]
    public void A_line_over_the_length_limit_is_one_token_of_the_plain_colour()
    {
        var highlighter = new TextMateHighlighter(ThemeName.DarkPlus);
        var line = Code(TextMateHighlighter.MaxTokenizedLineLength + 1);

        var token = Assert.Single(highlighter.Highlight(line.AsMemory(), "csharp")!);

        Assert.Equal(line, token.Text);
        // No colour of its own: the code block's text colour.
        Assert.Null(token.Foreground);
    }

    [Fact]
    public void A_very_long_line_is_shown_at_once()
    {
        var line = Code(100_000);
        var watch = Stopwatch.StartNew();

        var tokens = new TextMateHighlighter().Highlight(line.AsMemory(), "csharp");

        Assert.Single(tokens!);
        Assert.InRange(watch.ElapsedMilliseconds, 0, 1000);
    }

    [Fact]
    public void The_line_after_a_long_one_starts_in_the_state_the_long_one_started_in()
    {
        var highlighter = new TextMateHighlighter(ThemeName.DarkPlus);
        object? state = null;

        // Tokenised, the long line would open a block comment that the next line would be in.
        highlighter.Highlight(("int a; /*" + new string(' ', TextMateHighlighter.MaxTokenizedLineLength)).AsMemory(), "csharp", ref state);
        var next = highlighter.Highlight("int z;".AsMemory(), "csharp", ref state)!;

        Assert.Equal(
            highlighter.Highlight("int z;".AsMemory(), "csharp")!.Select(t => (t.Text, ColourOf(t.Foreground))),
            next.Select(t => (t.Text, ColourOf(t.Foreground))));
    }

    [Fact]
    public void A_line_that_takes_longer_than_the_time_limit_is_one_token_without_scopes()
    {
        var grammar = new TextMateGrammars(ThemeName.DarkPlus).Get("csharp")!;
        var tokens = new List<(string Text, IList<string> Scopes)>();

        var end = TextMateHighlighter.Tokenize(grammar, "var x = 1;".AsMemory(), null, (text, scopes) => tokens.Add((text, scopes)),
            TimeSpan.FromTicks(1));

        var token = Assert.Single(tokens);
        Assert.Equal("var x = 1;", token.Text);
        Assert.Empty(token.Scopes);
        Assert.Same(StateStack.NULL, end);
    }

    [Fact]
    public void A_line_within_the_time_limit_is_tokenised()
    {
        var grammar = new TextMateGrammars(ThemeName.DarkPlus).Get("csharp")!;
        var tokens = new List<string>();

        TextMateHighlighter.Tokenize(grammar, "var x = 1;".AsMemory(), null, (text, _) => tokens.Add(text), TimeSpan.FromSeconds(10));

        Assert.True(tokens.Count > 1);
    }

    [Fact]
    public void An_empty_line_over_the_time_limit_has_no_token()
    {
        var grammar = new TextMateGrammars(ThemeName.DarkPlus).Get("csharp")!;
        var tokens = new List<string>();

        TextMateHighlighter.Tokenize(grammar, ReadOnlyMemory<char>.Empty, null, (text, _) => tokens.Add(text), TimeSpan.FromTicks(1));

        Assert.Empty(tokens);
    }

    [Fact]
    public void Both_theme_variants_show_a_long_line_in_their_plain_colour()
    {
        var line = Code(TextMateHighlighter.MaxTokenizedLineLength + 1);

        var token = Assert.Single(new DualThemeTextMateHighlighter(ThemeName.DarkPlus, ThemeName.LightPlus).HighlightBoth(line.AsMemory(), "csharp")!);

        Assert.Equal(line, token.Text);
        Assert.Null(token.Dark);
        Assert.Null(token.Light);
    }
}
