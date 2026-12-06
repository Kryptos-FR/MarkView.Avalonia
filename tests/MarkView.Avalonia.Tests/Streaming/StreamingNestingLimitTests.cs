// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Tests.Shared;

using Xunit;

namespace MarkView.Avalonia.Tests.Streaming;

/// <summary>
/// Streamed and incrementally edited text nested deeper than Markdig's limit shows as its text: each update is
/// parsed from a dispatcher callback, where an exception would end the application.
/// </summary>
public class StreamingNestingLimitTests
{
    private static readonly string Deep = new string('>', 200) + " x";

    private static string Shown(MarkdownViewer viewer)
    {
        viewer.Measure(new Size(800, 600));
        viewer.Arrange(new Rect(0, 0, 800, 600));
        viewer.SelectAll();
        return viewer.GetSelectedText();
    }

    [AvaloniaFact]
    public async Task A_streamed_update_nested_deeper_than_the_limit_shows_as_its_text()
    {
        var viewer = new MarkdownViewer();
        var session = viewer.BeginStreaming();
        var updates = 0;
        session.Updated += (_, _) => updates++;

        session.Append("Intro\n\n" + Deep);
        await AsyncTestHelpers.WaitUntilAsync(() => updates > 0);

        Assert.Equal("Intro\n\n" + Deep, Shown(viewer));
    }

    [AvaloniaFact]
    public async Task A_completed_stream_nested_deeper_than_the_limit_shows_as_its_text()
    {
        var viewer = new MarkdownViewer();
        var session = viewer.BeginStreaming();

        session.Append(Deep);
        await session.CompleteAsync();

        Assert.Equal(Deep, Shown(viewer));
    }

    [AvaloniaFact]
    public void An_edit_nested_deeper_than_the_limit_shows_as_its_text()
    {
        var viewer = new MarkdownViewer { IsIncrementalRenderingEnabled = true, Markdown = "Intro" };

        viewer.Markdown = "Intro\n\n" + Deep;

        Assert.Equal("Intro\n\n" + Deep, Shown(viewer));
    }

    [AvaloniaFact]
    public void An_edit_back_under_the_limit_renders_normally()
    {
        var viewer = new MarkdownViewer { IsIncrementalRenderingEnabled = true, Markdown = Deep };

        viewer.Markdown = "*emphasis*";

        Assert.Equal("emphasis", Shown(viewer));
    }
}
