// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Diagnostics;

using MarkView.Avalonia.Parsing;

using Xunit;

namespace MarkView.Avalonia.Tests.Rendering;

/// <summary>
/// <see cref="HtmlToken.Tokenize"/>: how the HTML subset splits HTML into tags and text. Builds no Avalonia
/// object, so plain facts.
/// </summary>
public class HtmlTokenTests
{
    private static string Describe(HtmlToken token) =>
        token.Tag is { } tag ? $"<{(tag.IsEnd ? "/" : "")}{tag.Name}>" : $"'{token.Raw}'";

    private static string Tokens(string html) => string.Join(" ", HtmlToken.Tokenize(html).Select(Describe));

    [Fact]
    public void Tags_and_text_are_split()
    {
        Assert.Equal("<p> 'Hello ' <b> 'world' </b> </p>", Tokens("<p>Hello <b>world</b></p>"));
    }

    [Fact]
    public void Attributes_with_quotes_spaces_and_no_value_are_part_of_their_tag()
    {
        var token = Assert.Single(HtmlToken.Tokenize("<img src=\"a b.png\" alt='x > y' width=10 hidden>"));

        Assert.Equal("img", token.Tag!.Name);
        Assert.Equal("a b.png", token.Tag.Attribute("src"));
        Assert.Equal("x > y", token.Tag.Attribute("alt"));
    }

    [Fact]
    public void An_attribute_name_ends_at_a_less_than_sign()
    {
        // As in CommonMark's raw HTML: what comes before it is text, and a tag may start there.
        Assert.Equal("'<a b' <c>", Tokens("<a b<c>"));
    }

    [Fact]
    public void Text_full_of_unclosed_tags_is_split_in_time_that_grows_with_its_length()
    {
        // Each start used to take the rest of the text as attributes before failing: 120 KB took nearly a minute.
        var html = "<div>\n" + string.Concat(Enumerable.Repeat("<a ", 40_000));
        var watch = Stopwatch.StartNew();

        var tokens = HtmlToken.Tokenize(html);

        Assert.InRange(watch.ElapsedMilliseconds, 0, 1000);
        Assert.Equal(2, tokens.Count);
        Assert.Equal(html[5..], tokens[1].Raw);
    }
}
