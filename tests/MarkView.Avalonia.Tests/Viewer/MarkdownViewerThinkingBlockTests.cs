// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Parsing;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer;

/// <summary>
/// <see cref="MarkdownViewerExtensions.UseThinkingBlocks"/> on a viewer. How the block renders is in
/// <c>Rendering/Blocks/ThinkingBlockTests</c>, how it streams in <c>Streaming/ThinkingBlockStreamingTests</c>.
/// </summary>
public class MarkdownViewerThinkingBlockTests
{
    [AvaloniaFact]
    public void The_viewer_shortcut_keeps_the_default_pipeline()
    {
        var viewer = new MarkdownViewer().UseThinkingBlocks();

        Assert.NotNull(viewer.Pipeline!.Extensions.Find<ThinkingBlockExtension>());
        Assert.NotNull(viewer.Pipeline.Extensions.Find<Markdig.Extensions.Tables.PipeTableExtension>());
    }
}
