// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.
//
// Adapted from CSharpMath.Avalonia's AvaloniaCanvas and CSharpMath.SkiaSharp's SkiaCanvas
// (https://github.com/verybadcat/CSharpMath), Copyright (c) 2017 William Jockusch, Hadrian Tang,
// under the MIT license: see THIRD-PARTY-NOTICES.md in this package.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

using CSharpMath.Rendering.FrontEnd;

using CSharpMathColor = System.Drawing.Color;
using Path = CSharpMath.Rendering.FrontEnd.Path;

namespace MarkView.Avalonia.Math.Painting;

/// <summary>
/// The surface CSharpMath draws a formula on: forwards its lines, rectangles and glyph outlines to an
/// Avalonia <see cref="DrawingContext"/>, as vector shapes.
/// </summary>
internal sealed class FormulaCanvas(DrawingContext context, Size size) : ICanvas
{
    // One list of pushed transforms per Save(), all popped by the matching Restore().
    private readonly Stack<List<DrawingContext.PushedState>> _saved = new();

    public float Width { get; } = (float)size.Width;

    public float Height { get; } = (float)size.Height;

    public CSharpMathColor DefaultColor { get; set; }

    /// <summary>The colour of a <c>\color</c> group being drawn, or <c>null</c> for <see cref="DefaultColor"/>.</summary>
    public CSharpMathColor? CurrentColor { get; set; }

    public PaintStyle CurrentStyle { get; set; }

    internal DrawingContext Context => context;

    internal CSharpMathColor Color => CurrentColor ?? DefaultColor;

    internal IImmutableBrush Brush => BrushOf(Color);

    internal static IImmutableBrush BrushOf(CSharpMathColor color) =>
        new ImmutableSolidColorBrush(new Color(color.A, color.R, color.G, color.B));

    public Path StartNewPath() => new FormulaPath(this);

    public void DrawLine(float x1, float y1, float x2, float y2, float lineThickness)
    {
        // As in CSharpMath.SkiaSharp, a line of no thickness draws nothing, where a pen would draw a hairline.
        if (lineThickness == 0 || Color.A == 0)
            return;
        if (CurrentStyle == PaintStyle.Fill)
            context.DrawLine(new ImmutablePen(Brush, lineThickness), new Point(x1, y1), new Point(x2, y2));
        else
            this.StrokeLineOutline(x1, y1, x2, y2, lineThickness);
    }

    // CSharpMath only strokes and fills rectangles for glyph boxes and highlights, which are off by default:
    // it fills the highlight in transparent black then, which is left out as it would show nothing.
    public void StrokeRect(float left, float top, float width, float height)
    {
        if (Color.A != 0)
            context.DrawRectangle(null, new ImmutablePen(Brush, 1), new Rect(left, top, width, height));
    }

    public void FillRect(float left, float top, float width, float height)
    {
        if (Color.A != 0)
            context.DrawRectangle(Brush, null, new Rect(left, top, width, height));
    }

    public void Save() => _saved.Push([]);

    public void Translate(float dx, float dy) => Push(Matrix.CreateTranslation(dx, dy));

    public void Scale(float sx, float sy) => Push(Matrix.CreateScale(sx, sy));

    public void Restore()
    {
        var pushed = _saved.Pop();
        for (var i = pushed.Count - 1; i >= 0; i--)
            pushed[i].Dispose();
    }

    private void Push(Matrix matrix) => _saved.Peek().Add(context.PushTransform(matrix));
}
