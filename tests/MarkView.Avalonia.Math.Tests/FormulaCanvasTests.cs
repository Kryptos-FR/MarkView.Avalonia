// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

using CSharpMath.Rendering.FrontEnd;

using MarkView.Avalonia.Math.Painting;

using Xunit;

using CSharpMathColor = System.Drawing.Color;

namespace MarkView.Avalonia.Math.Tests;

public class FormulaCanvasTests
{
    // Draws on a new canvas, in black unless the drawing sets another colour, and returns what it drew.
    private static DrawingGroup Draw(Action<FormulaCanvas> draw)
    {
        var group = new DrawingGroup();
        using (var context = group.Open())
            draw(new FormulaCanvas(context, new Size(40, 20)) { DefaultColor = CSharpMathColor.Black });
        return group;
    }

    private static List<GeometryDrawing> Shapes(Drawing drawing) => drawing switch
    {
        DrawingGroup group => group.Children.SelectMany(Shapes).ToList(),
        GeometryDrawing shape => [shape],
        _ => [],
    };

    [AvaloniaFact]
    public void The_canvas_has_the_size_it_was_given()
    {
        Draw(canvas =>
        {
            Assert.Equal(40f, canvas.Width);
            Assert.Equal(20f, canvas.Height);
        });
    }

    [AvaloniaFact]
    public void Rectangles_are_filled_and_stroked_in_the_current_colour()
    {
        var shapes = Shapes(Draw(canvas =>
        {
            canvas.FillRect(1, 2, 3, 4);
            canvas.CurrentColor = CSharpMathColor.Red;
            canvas.StrokeRect(5, 6, 7, 8);
        }));

        Assert.Equal(2, shapes.Count);
        Assert.Equal(Colors.Black, Assert.IsAssignableFrom<ISolidColorBrush>(shapes[0].Brush).Color);
        Assert.Null(shapes[0].Pen);
        Assert.Equal(new Rect(1, 2, 3, 4), shapes[0].Geometry!.Bounds);
        Assert.Null(shapes[1].Brush);
        Assert.Equal(Colors.Red, Assert.IsAssignableFrom<ISolidColorBrush>(shapes[1].Pen!.Brush).Color);
        Assert.Equal(1, shapes[1].Pen!.Thickness);
        Assert.Equal(new Rect(5, 6, 7, 8), shapes[1].Geometry!.Bounds);
    }

    [AvaloniaFact]
    public void Nothing_is_drawn_in_a_transparent_colour()
    {
        var shapes = Shapes(Draw(canvas =>
        {
            canvas.CurrentColor = CSharpMathColor.Transparent;
            canvas.FillRect(1, 2, 3, 4);
            canvas.StrokeRect(1, 2, 3, 4);
            canvas.DrawLine(0, 0, 10, 0, 1);
        }));

        Assert.Empty(shapes);
    }

    [AvaloniaFact]
    public void The_default_colour_comes_back_once_the_current_one_is_cleared()
    {
        var shapes = Shapes(Draw(canvas =>
        {
            canvas.CurrentColor = CSharpMathColor.Red;
            canvas.CurrentColor = null;
            canvas.FillRect(1, 2, 3, 4);
        }));

        Assert.Equal(Colors.Black, Assert.IsAssignableFrom<ISolidColorBrush>(Assert.Single(shapes).Brush).Color);
    }

    [AvaloniaFact]
    public void A_line_is_drawn_with_a_pen_of_its_thickness()
    {
        var line = Assert.Single(Shapes(Draw(canvas => canvas.DrawLine(0, 5, 10, 5, 2))));

        Assert.Null(line.Brush);
        Assert.Equal(2, line.Pen!.Thickness);
        Assert.Equal(Colors.Black, Assert.IsAssignableFrom<ISolidColorBrush>(line.Pen.Brush).Color);
    }

    [AvaloniaFact]
    public void A_line_of_no_thickness_draws_nothing()
    {
        Assert.Empty(Shapes(Draw(canvas => canvas.DrawLine(0, 5, 10, 5, 0))));
    }

    [AvaloniaFact]
    public void In_stroke_style_a_line_is_drawn_as_its_outline()
    {
        var outline = Assert.Single(Shapes(Draw(canvas =>
        {
            canvas.CurrentStyle = PaintStyle.Stroke;
            canvas.DrawLine(0, 5, 10, 5, 2);
        })));

        Assert.Null(outline.Brush);
        Assert.Equal(1, outline.Pen!.Thickness);
        Assert.Equal(new Rect(0, 4, 10, 2), outline.Geometry!.Bounds);
    }

    [AvaloniaFact]
    public void A_path_is_filled_in_the_current_colour_or_its_own()
    {
        var shapes = Shapes(Draw(canvas =>
        {
            using (var path = canvas.StartNewPath())
            {
                path.MoveTo(0, 0);
                path.LineTo(4, 0);
                path.Curve3(6, 2, 4, 4);
                path.Curve4(3, 5, 1, 5, 0, 4);
                path.CloseContour();
                path.MoveTo(10, 10);
                path.LineTo(12, 12);
            }
            using (var path = canvas.StartNewPath())
            {
                path.Foreground = CSharpMathColor.Blue;
                path.MoveTo(20, 0);
                path.LineTo(24, 4);
                path.LineTo(20, 4);
            }
        }));

        Assert.Equal(2, shapes.Count);
        Assert.Equal(Colors.Black, Assert.IsAssignableFrom<ISolidColorBrush>(shapes[0].Brush).Color);
        Assert.Null(shapes[0].Pen);
        // Both figures of the first path, its curves bounded by their control points on the headless platform.
        Assert.Equal(new Rect(0, 0, 12, 12), shapes[0].Geometry!.Bounds);
        Assert.Equal(Colors.Blue, Assert.IsAssignableFrom<ISolidColorBrush>(shapes[1].Brush).Color);
    }

    [AvaloniaFact]
    public void In_stroke_style_a_path_is_stroked()
    {
        var shape = Assert.Single(Shapes(Draw(canvas =>
        {
            canvas.CurrentStyle = PaintStyle.Stroke;
            using var path = canvas.StartNewPath();
            path.MoveTo(0, 0);
            path.LineTo(4, 4);
        })));

        Assert.Null(shape.Brush);
        Assert.Equal(1, shape.Pen!.Thickness);
        Assert.Equal(Colors.Black, Assert.IsAssignableFrom<ISolidColorBrush>(shape.Pen.Brush).Color);
    }

    [AvaloniaFact]
    public void Restore_undoes_the_transforms_since_the_matching_save()
    {
        var drawing = Draw(canvas =>
        {
            canvas.Save();
            canvas.Translate(10, 0);
            canvas.Save();
            canvas.Scale(2, 2);
            canvas.Restore();
            canvas.FillRect(0, 0, 1, 1);
            canvas.Restore();
            canvas.FillRect(0, 0, 1, 1);
        });

        var shapes = Shapes(drawing);
        Assert.Equal(2, shapes.Count);
        // Translated only, then not transformed at all.
        Assert.Equal(new Rect(0, 0, 11, 1), drawing.GetBounds());
    }
}
