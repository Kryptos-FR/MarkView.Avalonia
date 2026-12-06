// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;

namespace MarkView.Avalonia.Tests;

/// <summary>
/// A minimal <see cref="MarkdownViewer"/> template that hosts the content in a
/// <c>PART_ScrollViewer</c>, without loading the theme resources, which a test run by Stryker cannot
/// load (it compiles the library without its XAML). Like the shipped theme, it gives the content
/// presenter the viewer's padding as its margin; it omits the ScrollViewer background binding.
/// </summary>
internal static class ScrollingViewerTemplate
{
    public static FuncControlTemplate Create() => new((_, scope) =>
    {
        var presenter = new ContentPresenter { Name = "PART_ContentPresenter" };
        presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty));
        presenter.Bind(Layoutable.MarginProperty, new TemplateBinding(TemplatedControl.PaddingProperty));
        return new ScrollViewer { Name = "PART_ScrollViewer", Content = presenter }.RegisterInNameScope(scope);
    });
}
