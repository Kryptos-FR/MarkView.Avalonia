// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

using MarkView.Avalonia.Math.Painting;
using MarkView.Avalonia.Rendering;

namespace MarkView.Avalonia.Math;

/// <summary>
/// Typesets a LaTeX formula with CSharpMath and draws it as vector shapes. Shared by
/// <see cref="MathBlockRenderer"/> and <see cref="MathInlineRenderer"/>.
/// </summary>
internal static class MathFormulaRenderer
{
    private const int MaxLatexLength = 10_000;
    private const int MaxBraceNestingDepth = 50;

    /// <summary>The font size formulas are typeset at, before the document's text scale.</summary>
    internal const float DefaultFontSize = 16f;

    private static readonly IBrush LightBackground = new ImmutableSolidColorBrush(Color.Parse("#FFFFFF"));
    private static readonly IBrush DarkBackground = new ImmutableSolidColorBrush(Color.Parse("#18181B"));

    /// <summary>The font size of a formula shown in <paramref name="host"/>: <see cref="DefaultFontSize"/> times the document's text scale.</summary>
    internal static float FontSizeIn(AvaloniaObject host) => DefaultFontSize * (float)host.GetValue(TextScaling.ScaleProperty);

    /// <summary>
    /// Calls <paramref name="rerender"/> each time the text scale of the document showing <paramref name="host"/>
    /// changes, so the formula is typeset again at its new size rather than stretched.
    /// </summary>
    internal static void RerenderOnTextScaleChange(AvaloniaObject host, Action rerender) =>
        host.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextScaling.ScaleProperty)
                rerender();
        };

    /// <summary>
    /// Returns the picture of <paramref name="latex"/> in <paramref name="textColor"/>, from
    /// <see cref="FormulaCache.Shared"/> when it was rendered recently.
    /// </summary>
    public static IImage Render(string latex, Color textColor, float fontSize = DefaultFontSize)
    {
        EnsureSafeToRender(latex);
        return FormulaCache.Shared.GetOrAdd(latex, textColor, fontSize, () => Draw(latex, textColor, fontSize));
    }

    /// <summary>
    /// Typesets <paramref name="latex"/> and records its drawing. The picture's box is CSharpMath's
    /// fractional measure rounded up to whole device-independent pixels, as the bitmaps of earlier versions
    /// were, so that formulas take the same room and line up as before.
    /// </summary>
    internal static FormulaImage Draw(string latex, Color textColor, float fontSize)
    {
        var painter = new FormulaPainter
        {
            LaTeX = latex,
            FontSize = fontSize,
            TextColor = textColor,
            DisplayErrorInline = true, // bad LaTeX renders its own error text instead of throwing
        };

        var measure = painter.Measure().Size;
        var size = new Size(
            System.Math.Max(System.Math.Ceiling(measure.Width), 1), System.Math.Max(System.Math.Ceiling(measure.Height), 1));
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
            painter.Draw(new FormulaCanvas(context, size), CSharpMath.Rendering.FrontEnd.TextAlignment.TopLeft);
        return new FormulaImage(drawing, size);
    }

    /// <summary>
    /// CSharpMath's typesetter recurses per nesting level (confirmed: deeply nested
    /// \frac/\sqrt overflow the stack). A StackOverflowException there is uncatchable and kills
    /// the whole host process, not just this control — and MarkdownViewer.Source accepts http(s)
    /// URLs, so rendering untrusted/remote markdown is a supported scenario. Reject pathological
    /// input before it ever reaches CSharpMath, so the existing (catchable) fallback path handles
    /// it instead.
    /// </summary>
    internal static void EnsureSafeToRender(string latex)
    {
        if (latex.Length > MaxLatexLength)
            throw new InvalidOperationException($"LaTeX source exceeds the {MaxLatexLength}-character safety limit.");

        int depth = 0, maxDepth = 0;
        foreach (var c in latex)
        {
            if (c == '{') { depth++; maxDepth = System.Math.Max(maxDepth, depth); }
            else if (c == '}') { depth--; }
        }
        if (maxDepth > MaxBraceNestingDepth)
            throw new InvalidOperationException($"LaTeX source exceeds the {MaxBraceNestingDepth}-level brace-nesting safety limit.");
    }

    /// <summary>
    /// Matches MarkView.Avalonia.Mermaid's exact two-hardcoded-hex-per-theme convention.
    /// </summary>
    public static Color GetThemeTextColor() =>
        Application.Current?.ActualThemeVariant == ThemeVariant.Dark
            ? Color.Parse("#FAFAFA")
            : Color.Parse("#27272A");

    /// <summary>
    /// The page colour <see cref="GetThemeTextColor"/> is drawn on, for a formula shown away from the document,
    /// as in the lightbox: the background Mermaid diagrams are painted on in the same theme.
    /// </summary>
    public static IBrush GetThemeBackground() =>
        Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? DarkBackground : LightBackground;
}
