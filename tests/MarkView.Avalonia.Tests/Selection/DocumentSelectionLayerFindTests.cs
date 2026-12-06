// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

/// <summary><see cref="DocumentSelectionLayer.Find"/> from a given entry, as after a streaming update.</summary>
public class DocumentSelectionLayerFindTests
{
    private static DocumentSelectionLayer Entries(params string[] texts)
    {
        var layer = new DocumentSelectionLayer();
        foreach (var text in texts)
            layer.Register(new IndexEntry(new TextBlock { Text = text }, text, "\n"));
        return layer;
    }

    [AvaloniaFact]
    public void Finding_from_an_entry_keeps_the_matches_before_it_and_searches_the_rest()
    {
        var layer = Entries("an apple", "banana", "cherry");
        Assert.Equal(5, layer.Find("a", MarkdownFindOptions.None));

        Assert.Equal(5, layer.Find("a", MarkdownFindOptions.None, fromEntry: 1));

        Assert.Equal([0, 3, 1, 3, 5], layer.FindMatches.Select(m => m.Start));
    }

    [AvaloniaFact]
    public void Finding_from_an_entry_before_every_match_finds_them_again()
    {
        var layer = Entries("none", "banana", "cherry");
        Assert.Equal(3, layer.Find("a", MarkdownFindOptions.None));

        Assert.Equal(3, layer.Find("a", MarkdownFindOptions.None, fromEntry: 1));

        Assert.All(layer.FindMatches, m => Assert.Same(layer.Entries[1], m.Entry));
    }

    [AvaloniaFact]
    public void Finding_from_a_negative_entry_is_rejected()
    {
        var layer = Entries("banana");

        var e = Assert.Throws<ArgumentOutOfRangeException>(() => layer.Find("a", MarkdownFindOptions.None, fromEntry: -1));

        Assert.Equal("fromEntry", e.ParamName);
    }
}
