// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.
//
// Adapted from CSharpMath.Avalonia's AvaloniaPath and CSharpMath.SkiaSharp's SkiaPath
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
/// A glyph outline or other shape CSharpMath draws on a <see cref="FormulaCanvas"/>, drawn as one
/// geometry when it is disposed.
/// </summary>
internal sealed class FormulaPath : Path
{
    private readonly FormulaCanvas _canvas;
    private readonly StreamGeometry _geometry = new();
    private readonly StreamGeometryContext _context;
    private bool _inFigure;

    public FormulaPath(FormulaCanvas canvas)
    {
        _canvas = canvas;
        _context = _geometry.Open();
        // Glyph outlines are filled by the non-zero winding rule, as Skia fills them.
        _context.SetFillRule(FillRule.NonZero);
    }

    public override CSharpMathColor? Foreground { get; set; }

    public override void MoveTo(float x0, float y0)
    {
        EndFigure(false);
        _context.BeginFigure(new Point(x0, y0), _canvas.CurrentStyle == PaintStyle.Fill);
        _inFigure = true;
    }

    public override void LineTo(float x1, float y1) => _context.LineTo(new Point(x1, y1));

    public override void Curve3(float x1, float y1, float x2, float y2) =>
        _context.QuadraticBezierTo(new Point(x1, y1), new Point(x2, y2));

    public override void Curve4(float x1, float y1, float x2, float y2, float x3, float y3) =>
        _context.CubicBezierTo(new Point(x1, y1), new Point(x2, y2), new Point(x3, y3));

    public override void CloseContour() => EndFigure(true);

    public override void Dispose()
    {
        EndFigure(false);
        _context.Dispose();
        var brush = Foreground is { } foreground ? FormulaCanvas.BrushOf(foreground) : _canvas.Brush;
        if (_canvas.CurrentStyle == PaintStyle.Fill)
            _canvas.Context.DrawGeometry(brush, null, _geometry);
        else
            _canvas.Context.DrawGeometry(null, new ImmutablePen(brush, 1), _geometry);
    }

    private void EndFigure(bool closed)
    {
        if (!_inFigure)
            return;
        _context.EndFigure(closed);
        _inFigure = false;
    }
}
