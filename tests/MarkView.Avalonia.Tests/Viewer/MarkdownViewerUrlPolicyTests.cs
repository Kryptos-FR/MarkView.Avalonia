// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;

using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Inlines;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer;

/// <summary>
/// <see cref="MarkdownViewer.UrlTransform"/>, and which links the viewer opens with the platform's launcher
/// (<see cref="MarkdownViewerDefaults.LaunchableLinkSchemes"/>).
/// </summary>
public class MarkdownViewerUrlPolicyTests
{
    private static InlineCollection Paragraph(MarkdownViewer viewer)
    {
        var grid = Assert.IsType<Grid>(viewer.Content);
        var block = Assert.IsType<MarkdownSelectableTextBlock>(Assert.IsType<StackPanel>(grid.Children[0]).Children[0]);
        return block.Inlines!;
    }

    private static MarkdownHyperlink Link(MarkdownViewer viewer) => Paragraph(viewer).OfType<MarkdownHyperlink>().Single();

    /// <summary>Records each URL and kind given to it, and returns what <paramref name="map"/> makes of the URL.</summary>
    private static MarkdownUrlTransform Recording(List<(string Url, MarkdownUrlKind Kind)> calls, Func<string, string?>? map = null) =>
        (url, kind) =>
        {
            calls.Add((url, kind));
            return map is null ? url : map(url);
        };

    // ── UrlTransform: streaming ───────────────────────────────────────────────

    [AvaloniaFact]
    public async Task The_url_of_a_link_still_being_streamed_is_not_given_to_the_transform()
    {
        var calls = new List<(string, MarkdownUrlKind)>();
        var viewer = new MarkdownViewer { UrlTransform = Recording(calls) };

        var session = viewer.BeginStreaming();
        session.Append("See [site](https://exam");
        session.Append("ple.com/)");

        Assert.Empty(calls);
        session.Complete();
        await Tests.Shared.AsyncTestHelpers.WaitUntilAsync(() => calls.Count > 0);
        Assert.Equal([("https://example.com/", MarkdownUrlKind.Link)], calls);
    }

    // ── UrlTransform: where it comes from ─────────────────────────────────────

    [AvaloniaFact]
    public void The_application_wide_transform_is_used_by_a_viewer_without_its_own()
    {
        using var _ = new MarkdownViewerDefaultsScope();
        MarkdownViewerDefaults.UrlTransform = (_, _) => "https://app.example/";

        var viewer = new MarkdownViewer { Markdown = "[a](https://example.com/)" };

        Assert.Equal(new Uri("https://app.example/"), Link(viewer).NavigateUri);
    }

    [AvaloniaFact]
    public void A_viewer_transform_takes_precedence_over_the_application_wide_one()
    {
        using var _ = new MarkdownViewerDefaultsScope();
        MarkdownViewerDefaults.UrlTransform = (_, _) => "https://app.example/";

        var viewer = new MarkdownViewer { UrlTransform = (_, _) => "https://viewer.example/", Markdown = "[a](https://example.com/)" };

        Assert.Equal(new Uri("https://viewer.example/"), Link(viewer).NavigateUri);
    }

    [AvaloniaFact]
    public void Setting_the_transform_renders_the_document_again()
    {
        var viewer = new MarkdownViewer { Markdown = "[a](https://example.com/)" };

        viewer.UrlTransform = (_, _) => null;

        Assert.Empty(Paragraph(viewer).OfType<MarkdownHyperlink>());
    }

    // ── Launching ─────────────────────────────────────────────────────────────

    private static (MarkdownViewer Viewer, List<Uri> Launched, List<string> Clicked) Clickable(string markdown)
    {
        var launched = new List<Uri>();
        var clicked = new List<string>();
        var viewer = new MarkdownViewer { Markdown = markdown };
        viewer.LaunchUri = uri =>
        {
            launched.Add(uri);
            return Task.CompletedTask;
        };
        viewer.LinkClicked += (_, e) => clicked.Add(e.Url);
        return (viewer, launched, clicked);
    }

    [AvaloniaTheory]
    [InlineData("https://example.com/")]
    [InlineData("http://example.com/")]
    [InlineData("mailto:me@example.com")]
    [InlineData("HTTPS://EXAMPLE.COM/")]
    public void A_web_or_mail_link_is_opened_with_the_launcher(string url)
    {
        var (viewer, launched, clicked) = Clickable($"[a]({url})");

        viewer.ActivateLink(Link(viewer));

        Assert.Equal([new Uri(url)], launched);
        Assert.Single(clicked);
    }

    [AvaloniaTheory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("ms-appinstaller:?source=https://evil.example/app.msix")]
    [InlineData("myapp://settings")]
    public void A_link_of_another_scheme_raises_LinkClicked_but_is_not_launched(string url)
    {
        var (viewer, launched, clicked) = Clickable($"[a]({url})");

        viewer.ActivateLink(Link(viewer));

        Assert.Empty(launched);
        Assert.Equal([new Uri(url).ToString()], clicked);
    }

    [AvaloniaFact]
    public void A_scheme_added_by_the_application_is_launched()
    {
        using var _ = new MarkdownViewerDefaultsScope();
        MarkdownViewerDefaults.LaunchableLinkSchemes.Add("myapp");
        var (viewer, launched, _) = Clickable("[a](myapp://settings)");

        viewer.ActivateLink(Link(viewer));

        Assert.Equal([new Uri("myapp://settings")], launched);
    }

    [AvaloniaFact]
    public void A_handled_link_is_not_launched()
    {
        var (viewer, launched, _) = Clickable("[a](https://example.com/)");
        viewer.LinkClicked += (_, e) => e.Handled = true;

        viewer.ActivateLink(Link(viewer));

        Assert.Empty(launched);
    }

    [AvaloniaFact]
    public void A_relative_link_is_not_launched()
    {
        var (viewer, launched, clicked) = Clickable("[a](docs/next.md)");

        viewer.ActivateLink(Link(viewer));

        Assert.Empty(launched);
        Assert.Equal(["docs/next.md"], clicked);
    }
}
