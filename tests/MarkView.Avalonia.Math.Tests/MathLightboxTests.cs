// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Inlines;
using MarkView.Avalonia.Tests.Shared;

using Xunit;

namespace MarkView.Avalonia.Math.Tests;

/// <summary>A rendered display formula opens in the viewer's lightbox (<see cref="MarkdownViewer.IsImageZoomEnabled"/>).</summary>
public class MathLightboxTests
{
    private const string Source = @"\int_0^\infty e^{-x^2}\,dx = \frac{\sqrt{\pi}}{2}";
    private const string Formula = $"$$\n{Source}\n$$";

    private sealed record Fixture(Window Window, MarkdownViewer Viewer, Image Image) : IDisposable
    {
        public void Click(Visual target)
        {
            var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), Window)!.Value;
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseUp(point, MouseButton.Left);
            Window.UpdateLayout();
        }

        public void Dispose() => Window.Close();
    }

    private static async Task<Fixture> ShowAsync(string markdown = Formula, Action<MarkdownViewer>? configure = null)
    {
        var viewer = new MarkdownViewer { IsImageZoomEnabled = true }.UseMath();
        configure?.Invoke(viewer);
        viewer.Markdown = markdown;
        var window = new Window { Width = 800, Height = 600, Content = viewer };
        window.Styles.Add(new StyleInclude((Uri?)null)
        {
            Source = new Uri("avares://MarkView.Avalonia/Themes/MarkdownTheme.axaml"),
        });
        window.Show();
        var image = viewer.GetVisualDescendants().OfType<Image>().First();
        await AsyncTestHelpers.WaitUntilAsync(() => image.Source is not null);
        window.UpdateLayout();
        return new Fixture(window, viewer, image);
    }

    private static void RaiseKey(InputElement element, Key key) =>
        element.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    private static Color BackingColor(ImageLightbox lightbox) =>
        Assert.IsAssignableFrom<ISolidColorBrush>(lightbox.Backing.Background).Color;

    [AvaloniaFact]
    public async Task A_rendered_formula_is_zoomable()
    {
        using var f = await ShowAsync();

        Assert.Same(ZoomCursor.Instance, f.Image.Cursor);
        Assert.True(f.Image.Focusable);
        Assert.Contains("markdown-image-zoomable", f.Image.Classes);
        Assert.Equal(MathBlockRenderer.LightboxFitEnlargement, ImageZoom.GetMaxFitEnlargement(f.Image));
        Assert.Equal(new Thickness(8), ImageZoom.GetBackingPadding(f.Image));
    }

    [AvaloniaFact]
    public async Task Clicking_a_formula_opens_it_in_the_lightbox_enlarged_to_fit()
    {
        using var f = await ShowAsync();

        f.Click(f.Image);

        var lightbox = Assert.IsType<ImageLightbox>(f.Viewer.Lightbox);
        Assert.Same(f.Image.Source, lightbox.Image.Source);
        Assert.Equal(Source, AutomationProperties.GetName(lightbox));
        // Fitted inside the lightbox picture's margin, up to twice the formula's size.
        var natural = f.Image.Source!.Size;
        var view = new Rect(0, 0, 800, 600).Deflate(lightbox.Image.Margin);
        var fit = System.Math.Min(System.Math.Min(view.Width / natural.Width, view.Height / natural.Height),
            MathBlockRenderer.LightboxFitEnlargement);
        // This formula would fit larger, so it is held at the limit.
        Assert.Equal(2, fit);
        Assert.Equal(fit, lightbox.Zoom, 9);
        // The card leaves half an em around the formula, at the zoom.
        Assert.Equal(lightbox.Image.Bounds.Width + 16 * fit, lightbox.Backing.Bounds.Width, 0);
    }

    [AvaloniaFact]
    public async Task The_blank_space_between_a_formula_s_glyphs_opens_it_too()
    {
        // The middle of the formula is the blank space of \qquad, with no ink under the pointer.
        using var f = await ShowAsync("$$\na \\qquad\\qquad b\n$$");
        var centre = f.Image.TranslatePoint(new Point(f.Image.Bounds.Width / 2, f.Image.Bounds.Height / 2), f.Window)!.Value;

        // The pointer is over the formula there, so it shows the zoom cursor.
        f.Window.MouseMove(centre);
        Assert.True(f.Image.IsPointerOver);

        f.Click(f.Image);

        Assert.NotNull(f.Viewer.Lightbox);
    }

    [AvaloniaFact]
    public async Task A_formula_wider_than_the_lightbox_is_shrunk_to_fit()
    {
        var wide = string.Join(" + ", Enumerable.Range(1, 60).Select(i => $"x_{{{i}}}"));
        using var f = await ShowAsync($"$$\n{wide}\n$$");
        RaiseKey(f.Image, Key.Enter);
        f.Window.UpdateLayout();

        var lightbox = f.Viewer.Lightbox!;
        Assert.True(lightbox.Zoom < 1, $"{lightbox.Zoom}");
        Assert.True(lightbox.Image.Bounds.Width <= 800 - lightbox.Image.Margin.Left - lightbox.Image.Margin.Right + 1);
    }

    [AvaloniaFact]
    public async Task The_card_follows_the_theme_while_the_lightbox_is_open()
    {
        using var theme = new ThemeScope(ThemeVariant.Light);
        using var f = await ShowAsync();
        RaiseKey(f.Image, Key.Enter);
        var lightbox = f.Viewer.Lightbox!;
        var light = lightbox.Image.Source;

        Assert.Equal(Colors.White, BackingColor(lightbox));

        theme.Switch(ThemeVariant.Dark);
        await AsyncTestHelpers.WaitUntilAsync(() => !ReferenceEquals(f.Image.Source, light));

        Assert.Same(lightbox, f.Viewer.Lightbox);
        Assert.Same(f.Image.Source, lightbox.Image.Source);
        Assert.Equal(Color.Parse("#18181B"), BackingColor(lightbox));
    }

    [AvaloniaFact]
    public async Task Clicking_the_copy_button_does_not_open_the_lightbox()
    {
        using var f = await ShowAsync(configure: v => v.ShowCodeBlockCopyButtonOnHover = false);
        var button = f.Viewer.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("markdown-math-copy"));

        f.Click(button);

        // The button copied the source.
        Assert.Contains("copied", button.Classes);
        Assert.Null(f.Viewer.Lightbox);
    }

    [AvaloniaFact]
    public async Task Turning_zoom_off_leaves_formulas_inert()
    {
        using var f = await ShowAsync(configure: v => v.IsImageZoomEnabled = false);

        RaiseKey(f.Image, Key.Enter);

        Assert.Null(f.Viewer.Lightbox);
        Assert.False(f.Image.Focusable);
        Assert.Null(f.Image.Cursor);
        Assert.Equal(1, ImageZoom.GetMaxFitEnlargement(f.Image));
    }

    [AvaloniaFact]
    public async Task Inline_formulas_are_not_zoomable()
    {
        using var f = await ShowAsync("Euler: $e^{i\\pi} + 1 = 0$");

        Assert.Contains("markdown-math-inline", f.Image.Classes);
        RaiseKey(f.Image, Key.Enter);

        Assert.Null(f.Viewer.Lightbox);
        Assert.False(f.Image.Focusable);
        Assert.DoesNotContain("markdown-image-zoomable", f.Image.Classes);
    }
}
