// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer.Accessibility;

/// <summary>What a screen reader sees of the viewer itself: a document named by its first heading.</summary>
public class MarkdownViewerAutomationPeerTests
{
    private static AutomationPeer Peer(Control control) => ControlAutomationPeer.CreatePeerForElement(control);

    [AvaloniaFact]
    public void Viewer_is_a_document_named_by_its_first_heading()
    {
        var viewer = ShowViewer("Intro\n\n# Release notes\n\n## Fixes");
        var peer = Peer(viewer);

        Assert.Equal(AutomationControlType.Document, peer.GetAutomationControlType());
        Assert.True(peer.IsControlElement());
        Assert.True(peer.IsContentElement());
        Assert.Equal("Release notes", peer.GetName());

        AutomationProperties.SetName(viewer, "Help");
        Assert.Equal("Help", peer.GetName());
    }

    [AvaloniaFact]
    public void Viewer_without_headings_has_no_name()
    {
        Assert.Equal(string.Empty, Peer(ShowViewer("Just text")).GetName());
    }

    private static MarkdownViewer ShowViewer(string markdown)
    {
        var viewer = new MarkdownViewer { Markdown = markdown };
        new Window { Width = 400, Height = 300, Content = viewer }.Show();
        return viewer;
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_name_gives_way_to_the_first_heading(string name)
    {
        var viewer = ShowViewer("# Release notes");
        AutomationProperties.SetName(viewer, name);

        Assert.Equal("Release notes", Peer(viewer).GetName());
    }

    [AvaloniaFact]
    public void The_name_follows_the_document()
    {
        var viewer = ShowViewer("# First");
        var peer = Peer(viewer);

        viewer.Markdown = "# Second\n\n# Third";
        Assert.Equal("Second", peer.GetName());
        Assert.Equal("Second", viewer.FirstHeadingText);

        viewer.Markdown = "No heading";
        Assert.Null(viewer.FirstHeadingText);
    }
}
