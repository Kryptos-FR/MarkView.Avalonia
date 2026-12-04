// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

using MarkView.Avalonia.Math.Painting;
using MarkView.Avalonia.Tests.Shared;

using Xunit;

namespace MarkView.Avalonia.Math.Tests;

public class MathFormulaRendererTests
{
    [Fact]
    public void EnsureSafeToRender_accepts_source_at_the_length_limit() =>
        MathFormulaRenderer.EnsureSafeToRender(new string('x', 10_000));

    [Fact]
    public void EnsureSafeToRender_rejects_source_over_the_length_limit()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MathFormulaRenderer.EnsureSafeToRender(new string('x', 10_001)));
        Assert.Contains("10000-character", ex.Message);
    }

    [Fact]
    public void EnsureSafeToRender_accepts_nesting_at_the_depth_limit() =>
        MathFormulaRenderer.EnsureSafeToRender(new string('{', 50) + "x" + new string('}', 50));

    [Fact]
    public void EnsureSafeToRender_rejects_nesting_over_the_depth_limit()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            MathFormulaRenderer.EnsureSafeToRender(new string('{', 51) + "x" + new string('}', 51)));
        Assert.Contains("50-level", ex.Message);
    }

    [Fact]
    public void EnsureSafeToRender_measures_depth_not_total_brace_count() =>
        MathFormulaRenderer.EnsureSafeToRender(string.Concat(Enumerable.Repeat("{x}", 60)));

    [Fact]
    public void EnsureSafeToRender_closing_braces_reset_depth_between_groups() =>
        MathFormulaRenderer.EnsureSafeToRender(new string('{', 30) + new string('}', 30) + new string('{', 30) + new string('}', 30));

    [AvaloniaFact]
    public void Render_with_malformed_latex_returns_a_picture_instead_of_throwing()
    {
        var picture = MathFormulaRenderer.Render(@"\frac{", Colors.Black);

        Assert.NotNull(picture);
        Assert.NotEmpty(Shapes(Assert.IsType<FormulaImage>(picture).Drawing));
    }

    [AvaloniaFact]
    public void Render_returns_the_same_picture_for_the_same_formula()
    {
        // A formula no other test renders, so that the shared cache cannot already hold it.
        var latex = $@"\frac{{a}}{{b}} + \text{{{Guid.NewGuid():N}}}";

        var first = MathFormulaRenderer.Render(latex, Colors.Black);

        Assert.NotNull(first);
        Assert.Same(first, MathFormulaRenderer.Render(latex, Colors.Black));
        Assert.NotSame(first, MathFormulaRenderer.Render(latex, Colors.White));
    }

    [AvaloniaFact]
    public void Render_rejects_unsafe_source_before_the_cache()
    {
        var latex = new string('{', 51) + "x" + new string('}', 51);

        Assert.Throws<InvalidOperationException>(() => MathFormulaRenderer.Render(latex, Colors.Black));
    }

    // CSharpMath measures in fractional pixels: at 16 px, E = mc^2 is about 17.9 px high and its ink
    // reaches the 18th row, which a box sized by truncating the measure cuts off (#269). The headless
    // platform bounds a curve by its control points, which can stick out of the ink, so only the start
    // of the ink is checked against the box. One test over every formula rather than a theory: mutation
    // testing does not map theory cases whose data holds backslashes back to their test.
    [AvaloniaFact]
    public void Draw_keeps_the_whole_formula_in_its_box()
    {
        string[] formulas =
        [
            @"E = mc^2",
            @"x^2",
            @"\sum_{i=0}^{n} i^2 = \frac{n(n+1)(2n+1)}{6}",
            @"\int_0^1 f(x)\,dx",
            @"\begin{pmatrix} a & b \\ c & d \end{pmatrix}",
        ];
        foreach (var latex in formulas)
        {
            var measure = new FormulaPainter { LaTeX = latex, FontSize = 16f, DisplayErrorInline = true }.Measure().Size;

            var picture = MathFormulaRenderer.Draw(latex, Colors.Black, 16f);

            Assert.Equal(new Size(System.Math.Ceiling(measure.Width), System.Math.Ceiling(measure.Height)), picture.Size);
            var ink = picture.Drawing.GetBounds();
            Assert.True(ink.Width > 0 && ink.Height > 0, $"Nothing drawn for {latex}");
            Assert.True(ink.X > -0.01 && ink.Y > -0.01, $"Ink {ink} starts outside the box of {latex}");
        }
    }

    [AvaloniaFact]
    public void Draw_gives_an_empty_formula_a_box_of_one_pixel()
    {
        var picture = MathFormulaRenderer.Draw("", Colors.Black, 16f);

        Assert.Equal(new Size(1, 1), picture.Size);
    }

    [AvaloniaFact]
    public void Draw_draws_formulas_in_their_colour_and_size()
    {
        var dark = MathFormulaRenderer.Draw(@"\frac{x}{y}", Colors.Black, 16f);
        var light = MathFormulaRenderer.Draw(@"\frac{x}{y}", Colors.White, 16f);
        var large = MathFormulaRenderer.Draw(@"\frac{x}{y}", Colors.Black, 32f);

        Assert.All(Colours(dark.Drawing), colour => Assert.Equal(Colors.Black, colour));
        Assert.All(Colours(light.Drawing), colour => Assert.Equal(Colors.White, colour));
        // Two glyphs and the fraction bar
        Assert.Equal(3, Shapes(dark.Drawing).Count);
        Assert.True(large.Size.Width > dark.Size.Width);
        Assert.True(large.Drawing.GetBounds().Height > dark.Drawing.GetBounds().Height);
    }

    [AvaloniaFact]
    public void Draw_keeps_the_colours_the_formula_sets()
    {
        var picture = MathFormulaRenderer.Draw(@"\color{red}{x} + y", Colors.Black, 16f);

        Assert.Equal([Colors.Black, Colors.Red], Colours(picture.Drawing).Distinct().OrderBy(colour => colour.ToUInt32()).ToArray());
    }

    [AvaloniaFact]
    public void Draw_shows_malformed_latex_as_an_error_message()
    {
        var error = MathFormulaRenderer.Draw(@"\frac{", Colors.Black, 16f);
        var formula = MathFormulaRenderer.Draw(@"x", Colors.Black, 16f);

        Assert.True(error.Size.Width > 5 * formula.Size.Width);
        Assert.DoesNotContain(Colors.Black, Colours(error.Drawing));
    }

    [AvaloniaFact]
    public void A_picture_draws_its_formula_from_the_source_rectangle_into_the_destination_one()
    {
        var picture = MathFormulaRenderer.Draw(@"x^2", Colors.Black, 16f);
        var ink = picture.Drawing.GetBounds();
        var target = new DrawingGroup();

        using (var context = target.Open())
            picture.Draw(context, new Rect(picture.Size), new Rect(new Point(5, 7), picture.Size * 2));

        // The whole destination first, in a transparent brush, so that the pointer is over the formula
        // between its glyphs too; then the formula's shapes.
        Assert.Equal(2, target.Children.Count);
        var box = Assert.IsType<GeometryDrawing>(target.Children[0]);
        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(box.Brush).Color);
        Assert.Null(box.Pen);
        Assert.Equal(new Rect(5, 7, picture.Size.Width * 2, picture.Size.Height * 2), box.GetBounds());
        var drawn = target.Children[1].GetBounds();
        Assert.Equal(5 + 2 * ink.X, drawn.X, 3);
        Assert.Equal(7 + 2 * ink.Y, drawn.Y, 3);
        Assert.Equal(2 * ink.Width, drawn.Width, 3);
        Assert.Equal(2 * ink.Height, drawn.Height, 3);
    }

    [AvaloniaFact]
    public void A_picture_draws_nothing_from_an_empty_source_rectangle()
    {
        var picture = MathFormulaRenderer.Draw(@"x^2", Colors.Black, 16f);
        var target = new DrawingGroup();

        using (var context = target.Open())
            picture.Draw(context, default, new Rect(picture.Size));

        Assert.Empty(Shapes(target));
    }

    // The geometries a drawing holds, in nested groups or not.
    private static List<GeometryDrawing> Shapes(Drawing drawing) => drawing switch
    {
        DrawingGroup group => group.Children.SelectMany(Shapes).ToList(),
        GeometryDrawing shape => [shape],
        _ => [],
    };

    // The colour each shape of a drawing is filled or stroked with.
    private static IEnumerable<Color> Colours(Drawing drawing) =>
        Shapes(drawing).Select(shape => ((ISolidColorBrush)(shape.Brush ?? shape.Pen!.Brush!)).Color);

    [AvaloniaTheory]
    [InlineData(false, "#27272A")]
    [InlineData(true, "#FAFAFA")]
    public void GetThemeTextColor_matches_the_active_theme_variant(bool dark, string expected)
    {
        using var theme = new ThemeScope(dark ? ThemeVariant.Dark : ThemeVariant.Light);

        Assert.Equal(Color.Parse(expected), MathFormulaRenderer.GetThemeTextColor());
    }
}
