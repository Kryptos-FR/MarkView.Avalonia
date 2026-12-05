// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

// tests/MarkView.Avalonia.Tests/Extensions/ExtensibilityTests.cs
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Blocks;
using Xunit;

namespace MarkView.Avalonia.Tests.Viewer.Extensions;

public class ExtensibilityTests
{
    // ── ICodeHighlighter ──────────────────────────────────────────────────────

    [Fact]
    public void ICodeHighlighter_returns_null_for_unsupported_language()
    {
        ICodeHighlighter highlighter = new StubHighlighter();
        var result = highlighter.Highlight("var x = 1;".AsMemory(), "unsupported");
        Assert.Null(result);
    }

    [Fact]
    public void ICodeHighlighter_returns_tokens_for_supported_language()
    {
        ICodeHighlighter highlighter = new StubHighlighter();
        var result = highlighter.Highlight("hello".AsMemory(), "stub");
        Assert.NotNull(result);
        Assert.Single(result);
        Assert.Equal("hello", result[0].Text);
        Assert.Null(result[0].Foreground);
    }

    [Fact]
    public void ICodeHighlighter_returns_empty_list_for_blank_line()
    {
        ICodeHighlighter highlighter = new StubHighlighter();
        var result = highlighter.Highlight("".AsMemory(), "stub");
        Assert.NotNull(result);
        Assert.Empty(result);
    }

    // ── IImageLoader ──────────────────────────────────────────────────────────

    [Fact]
    public void IImageLoader_CanLoad_returns_true_for_matching_url()
    {
        IImageLoader loader = new StubImageLoader("https://example.com/img.png");
        Assert.True(loader.CanLoad("https://example.com/img.png"));
    }

    [Fact]
    public void IImageLoader_CanLoad_returns_false_for_non_matching_url()
    {
        IImageLoader loader = new StubImageLoader("https://example.com/img.png");
        Assert.False(loader.CanLoad("https://other.com/img.png"));
    }

    [Fact]
    public async Task IImageLoader_LoadAsync_returns_null_when_not_found()
    {
        IImageLoader loader = new StubImageLoader("none");
        var result = await loader.LoadAsync(
            "https://example.com/any.png",
            TestContext.Current.CancellationToken);
        Assert.Null(result);
    }

    // ── Stubs ─────────────────────────────────────────────────────────────────

    private sealed class StubHighlighter : ICodeHighlighter
    {
        public IReadOnlyList<(string Text, IBrush? Foreground)>? Highlight(ReadOnlyMemory<char> line, string? language)
        {
            if (language != "stub") return null;
            if (line.IsEmpty) return [];
            return [(line.ToString(), null)];
        }
    }

    private sealed class StubImageLoader(string matchUrl) : IImageLoader
    {
        public bool CanLoad(string url) => url == matchUrl;
        public Task<IImage?> LoadAsync(string url, CancellationToken cancellationToken = default)
            => Task.FromResult<IImage?>(null);
    }
}
