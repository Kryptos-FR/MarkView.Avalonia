// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

using Markdig.Extensions.Mathematics;
using Markdig.Renderers;

using MarkView.Avalonia.Math.Parsing;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Blocks;

namespace MarkView.Avalonia.Math;

/// <summary>
/// Renders Markdig <see cref="MathBlock"/> nodes (<c>$$...$$</c>, and <c>\[...\]</c> on lines of its own
/// once <c>UseMathBracketDelimiters()</c> is enabled) as a centred image
/// of the vector shapes CSharpMath typesets, once it comes near the viewport when
/// <see cref="AvaloniaRenderer.IsLazyRenderingEnabled"/> is set. While a document is streaming, a block that is still provisional
/// (see <see cref="AvaloniaRenderer.IsProvisional"/>) is rendered as a plain code block, its source as
/// text, until a blank line or another block follows it. With <see cref="AvaloniaRenderer.ShowCodeBlockCopyButton"/>,
/// the formula is written inside a <c>markdown-math-container</c> grid, with a copy button for its TeX source
/// in the top right corner. With <see cref="MarkdownViewer.IsImageZoomEnabled"/>, clicking a rendered formula
/// opens it in the viewer's lightbox, on a card of the page's colour, where it can be zoomed and panned.
/// </summary>
public sealed class MathBlockRenderer : AvaloniaObjectRenderer<MathBlock>
{
    /// <summary>How far the lightbox enlarges a formula, drawn as vectors, at most to fit it: as far as a diagram.</summary>
    internal const double LightboxFitEnlargement = 2;

    /// <summary>The space around a formula on its lightbox card, in its natural size: half the font size.</summary>
    internal static readonly Thickness LightboxPadding = new(MathFormulaRenderer.DefaultFontSize / 2);

    protected override void Write(AvaloniaRenderer renderer, MathBlock obj)
    {
        if (renderer.IsProvisional(obj) && FallbackRenderer(renderer, obj) is { } fallback)
        {
            fallback.Write(renderer, obj);
            return;
        }

        var source = ExtractSource(obj);

        var image = new Image
        {
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        // Screen readers read the TeX source, as they do a formula's alt text on the web.
        AutomationProperties.SetName(image, source);
        // A rendered formula opens in the viewer's lightbox. It is drawn as vectors, so the lightbox may
        // enlarge it to fit, on a card with some room around the ink, whose colour is set with the source.
        if (renderer.IsImageZoomEnabled)
        {
            ImageZoom.MakeZoomable(renderer, image, LightboxFitEnlargement);
            ImageZoom.SetBackingPadding(image, LightboxPadding);
        }

        var border = new Border { Child = image };
        border.Classes.Add("markdown-math-block");
        MarkdownSelection.SetCopyText(border, obj is BracketMathBlock ? $"\\[\n{source}\n\\]" : $"$$\n{source}\n$$");

        // With lazy rendering, the formula is only drawn once it comes within a screen of the viewport;
        // a theme switch or a text scale change before then changes nothing, the formula picking up the
        // theme and the scale of that moment.
        var rendered = false;
        ThemeTracking.ReapplyOnThemeChange(border, Rerender);
        MathFormulaRenderer.RerenderOnTextScaleChange(border, Rerender);

        if (renderer.IsLazyRenderingEnabled)
            ViewportTracking.RunWhenNearViewport(border, Render);
        else
            Render();
        renderer.WriteBlock(renderer.ShowCodeBlockCopyButton ? WithCopyButton(renderer, border, source) : border);

        void Render()
        {
            rendered = true;
            ApplyTheme();
        }

        void Rerender()
        {
            if (rendered) ApplyTheme();
        }

        void ApplyTheme()
        {
            try
            {
                var picture = MathFormulaRenderer.Render(source, MathFormulaRenderer.GetThemeTextColor(), MathFormulaRenderer.FontSizeIn(border));
                // The formula is transparent, so the lightbox paints it on the page's colour, set before
                // the source the lightbox follows.
                ImageZoom.SetBackground(image, MathFormulaRenderer.GetThemeBackground());
                image.Source = picture;
            }
            catch (Exception ex)
            {
                var panel = new StackPanel { Spacing = 4 };
                panel.Children.Add(new TextBlock { Text = $"Math render error: {ex.Message}" });
                panel.Children.Add(new TextBlock { Text = source });
                border.Child = panel;
                border.Classes.Clear();
                border.Classes.Add("markdown-math-fallback");
            }
        }
    }

    /// <summary>
    /// Puts <paramref name="border"/> in a <c>markdown-math-container</c> grid, under a copy button for
    /// <paramref name="source"/> in its top right corner. The button is a <c>markdown-code-copy</c> like a
    /// code block's, so it looks and behaves the same; its <c>markdown-math-copy</c> class gives it its
    /// own tooltip and accessible name. Text selection skips it, as it does a code block's toolbar.
    /// </summary>
    private static Grid WithCopyButton(AvaloniaRenderer renderer, Border border, string source)
    {
        // Kept clear of the button by the theme
        renderer.ApplyTheme(border, "MarkdownMathContentTheme");
        var button = CodeBlockToolbar.CreateCopyButton(() => source, MarkdownCopyOrigin.MathBlock);
        // Its place in the corner comes from the theme, like the rest of its look.
        button.Classes.Add("markdown-math-copy");

        // Transparent, not null, so the whole row is under the pointer, not only the formula and the
        // button: copy buttons shown on hover then stay visible on the way from one to the other.
        var container = new Grid { Background = Brushes.Transparent, Children = { border, button } };
        container.Classes.Add("markdown-math-container");
        return container;
    }

    /// <summary>
    /// Finds the renderer that would render <paramref name="block"/> as a fenced code block, whichever
    /// package registered it, so a half-streamed formula never reaches CSharpMath.
    /// </summary>
    /// <returns>The first registered renderer other than a <see cref="MathBlockRenderer"/> that accepts the block's type, or <c>null</c> when none does.</returns>
    private static IMarkdownObjectRenderer? FallbackRenderer(AvaloniaRenderer renderer, MathBlock block)
    {
        var type = block.GetType();
        return renderer.ObjectRenderers.FirstOrDefault(r => r is not MathBlockRenderer && r.Accept(renderer, type));
    }

    private static string ExtractSource(MathBlock block)
    {
        if (block.Lines.Lines == null)
            return string.Empty;

        var lines = block.Lines;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append(lines.Lines[i].Slice.AsSpan());
        }
        return sb.ToString();
    }
}
