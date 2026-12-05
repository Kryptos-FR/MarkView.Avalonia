// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;

using MarkView.Avalonia.Rendering.Blocks;

using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

/// <summary>
/// Selecting and finding text in a language model's folded reasoning.
/// </summary>
public class ThinkingBlockSelectionTests
{
    private const string Output = "<think>\nThe user wants **two** things.\n</think>\n\nHere they are.";

    private static MarkdownViewer Viewer(string markdown)
    {
        var viewer = new MarkdownViewer().UseThinkingBlocks();
        viewer.Markdown = markdown;
        return viewer;
    }

    private static Border? FindBlock(MarkdownViewer viewer) =>
        viewer.GetLogicalDescendants().OfType<Border>().SingleOrDefault(b => b.Classes.Contains("markdown-thinking"));

    private static Border Block(MarkdownViewer viewer) => Assert.IsType<Border>(FindBlock(viewer));

    private static CollapsibleAlert Fold(MarkdownViewer viewer) => CollapsibleAlert.Get(Block(viewer))!;

    private static Border Body(MarkdownViewer viewer) =>
        viewer.GetLogicalDescendants().OfType<Border>().Single(b => b.Classes.Contains("markdown-thinking-content"));

    [AvaloniaFact]
    public void Clicking_the_header_shows_the_reasoning_which_selection_then_includes()
    {
        var viewer = Viewer(Output);
        viewer.SelectAll();
        Assert.Equal("Here they are.", viewer.GetSelectedText());

        Fold(viewer).Toggle();

        Assert.Contains(":expanded", Block(viewer).Classes);
        Assert.True(Body(viewer).IsVisible);
        viewer.SelectAll();
        Assert.Equal("The user wants two things.\nHere they are.", viewer.GetSelectedText());
    }

    [AvaloniaFact]
    public void Finding_a_match_in_folded_reasoning_expands_it()
    {
        var viewer = Viewer(Output);

        Assert.Equal(1, viewer.Find("wants"));
        Assert.True(viewer.FindNext());

        Assert.True(Fold(viewer).IsExpanded);
    }
}
