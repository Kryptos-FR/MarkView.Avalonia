// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

/// <summary>
/// <see cref="DocumentSelectionLayer.GetSelectedText"/> builds the text of a range once, and again only when the
/// range changes or an entry in it is hidden or shown (as the body of an alert folded or unfolded).
/// </summary>
public class DocumentSelectionLayerSelectedTextTests
{
    // Each entry is followed by a "\n" separator: "a" is 0-1, "b" 2-3, "c" 4-5, "d" 6-7 and "e" 8-9.
    private static DocumentSelectionLayer Entries(params string[] texts)
    {
        var layer = new DocumentSelectionLayer();
        foreach (var text in texts)
            layer.Register(new IndexEntry(new TextBlock { Text = text }, text, "\n"));
        return layer;
    }

    private static void Hide(DocumentSelectionLayer layer, int index, bool hidden = true) =>
        layer.Entries[index].Element.IsVisible = !hidden;

    [AvaloniaFact]
    public void The_text_is_built_once_while_the_same_entries_are_hidden()
    {
        var layer = Entries("a", "b", "c", "d", "e");
        Hide(layer, 1);
        Hide(layer, 3);
        layer.SelectAll();

        var text = layer.GetSelectedText();

        Assert.Equal("a\nc\ne", text);
        Assert.Same(text, layer.GetSelectedText());
    }

    [AvaloniaFact]
    public void The_text_is_built_again_when_an_entry_in_the_range_is_shown()
    {
        var layer = Entries("a", "b", "c");
        Hide(layer, 1);
        layer.SelectAll();
        Assert.Equal("a\nc", layer.GetSelectedText());

        Hide(layer, 1, hidden: false);

        Assert.Equal("a\nb\nc", layer.GetSelectedText());
    }

    [AvaloniaFact]
    public void A_hidden_entry_just_before_the_range_does_not_change_the_text()
    {
        var layer = Entries("a", "b", "c");
        Hide(layer, 0);
        layer.SetSelectionForTest(2, 5);   // "b\nc", from right after the separator of "a"

        var text = layer.GetSelectedText();

        Assert.Equal("b\nc", text);
        Assert.Same(text, layer.GetSelectedText());
    }

    [AvaloniaFact]
    public void A_hidden_entry_just_after_the_range_does_not_change_the_text()
    {
        var layer = Entries("a", "b", "c", "d");
        Hide(layer, 2);
        Hide(layer, 3);
        layer.SetSelectionForTest(0, 4);   // "a\nb\n", up to the start of "c"

        var text = layer.GetSelectedText();

        Assert.Equal("a\nb\n", text);
        Assert.Same(text, layer.GetSelectedText());
    }
}
