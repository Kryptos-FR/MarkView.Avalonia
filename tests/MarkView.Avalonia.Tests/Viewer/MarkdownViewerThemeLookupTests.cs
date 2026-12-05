// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Styling;

using MarkView.Avalonia.Tests.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer;

/// <summary>
/// Where a viewer finds the control themes of its document: in its own resources and the tree above it, looked
/// up again when they change. Which theme each renderer asks for is in <see cref="ThemeKeyTests"/>.
/// </summary>
public class MarkdownViewerThemeLookupTests
{
    private static IEnumerable<T> All<T>(ILogical root, string className) where T : StyledElement =>
        root.GetLogicalDescendants().OfType<T>().Where(e => e.Classes.Contains(className));

    [AvaloniaFact]
    public void The_document_and_a_fence_renderer_control_take_their_themes_from_the_viewer()
    {
        var viewer = new MarkdownViewer().UseFenceRenderer("chart", (code, _) => new TextBlock { Text = code });
        var themes = new ThemeKeyTests.TaggedThemes();
        themes.AddTo(viewer.Resources, "MarkdownDocumentTheme", "MarkdownCustomFenceTheme");
        viewer.Markdown = "```chart\ndata\n```";

        Assert.Equal("MarkdownDocumentTheme", themes.KeyOf(Assert.IsType<Grid>(viewer.Content)));
        Assert.Equal("MarkdownCustomFenceTheme", themes.KeyOf(All<Border>(viewer, "markdown-custom-fence").Single()));
    }

    [AvaloniaFact]
    public void A_viewer_swaps_in_a_theme_defined_or_removed_while_it_shows_the_document()
    {
        var viewer = new MarkdownViewer { Markdown = "Text" };
        var window = new Window { Content = viewer };
        window.Show();
        var paragraph = viewer.GetLogicalDescendants().OfType<TextBlock>().Single();
        var themes = new ThemeKeyTests.TaggedThemes();
        var preset = new Styles();
        themes.AddTo(preset.Resources, "MarkdownParagraphTheme");

        viewer.Styles.Add(preset);
        Assert.Equal("MarkdownParagraphTheme", themes.KeyOf(paragraph));

        viewer.Styles.Remove(preset);
        Assert.Null(themes.KeyOf(paragraph));
        window.Close();
    }

    [AvaloniaFact]
    public void A_viewer_looks_its_themes_up_again_when_attached_to_a_tree_that_defines_them()
    {
        var viewer = new MarkdownViewer { Markdown = "Text" };
        var paragraph = viewer.GetLogicalDescendants().OfType<TextBlock>().Single();
        var themes = new ThemeKeyTests.TaggedThemes();
        var window = new Window();
        themes.AddTo(window.Resources, "MarkdownParagraphTheme");
        Assert.Null(themes.KeyOf(paragraph));

        window.Content = viewer;
        window.Show();

        Assert.Equal("MarkdownParagraphTheme", themes.KeyOf(paragraph));
        window.Close();
    }

    [AvaloniaFact]
    public void A_viewer_swaps_in_a_theme_defined_in_its_own_resources_while_it_shows_the_document()
    {
        var viewer = new MarkdownViewer { Markdown = "Text" };
        var window = new Window { Content = viewer };
        window.Show();
        var paragraph = viewer.GetLogicalDescendants().OfType<TextBlock>().Single();
        var themes = new ThemeKeyTests.TaggedThemes();

        themes.AddTo(viewer.Resources, "MarkdownParagraphTheme");
        Assert.Equal("MarkdownParagraphTheme", themes.KeyOf(paragraph));

        viewer.Resources.Remove("MarkdownParagraphTheme");
        Assert.Null(themes.KeyOf(paragraph));
        window.Close();
    }
}
