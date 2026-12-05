// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

using MarkView.Avalonia.Rendering;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer;

/// <summary>The symbols drawn on the buttons of the image lightbox: the close cross and the zoom glyphs.</summary>
public class ImageLightboxGlyphTests
{
    private static T Styled<T>(T control, double fontSize = 20) where T : Control
    {
        control.SetValue(TextElement.FontSizeProperty, fontSize);
        control.SetValue(TextElement.ForegroundProperty, Brushes.Red);
        return control;
    }

    private static DrawingGroup Draw(Control control)
    {
        var group = new DrawingGroup();
        using (var context = group.Open())
            control.Render(context);
        return group;
    }

    [AvaloniaFact]
    public void The_close_cross_is_a_square_of_the_font_size_drawn_with_two_round_capped_strokes()
    {
        var cross = Styled(new ImageLightbox.CloseGlyph(), fontSize: 20);
        cross.Measure(Size.Infinity);
        Assert.Equal(new Size(20, 20), cross.DesiredSize);

        var lines = Draw(cross).Children.Cast<GeometryDrawing>().ToList();

        Assert.Equal(2, lines.Count);
        Assert.All(lines, line =>
        {
            Assert.Same(Brushes.Red, line.Pen!.Brush);
            Assert.Equal(2.5, line.Pen.Thickness);
            Assert.Equal(PenLineCap.Round, line.Pen.LineCap);
        });
        Assert.All(lines, line => Assert.Equal(new Rect(4, 4, 12, 12), line.Geometry!.Bounds));
        Assert.Equal(
            [(new Point(4, 4), new Point(16, 16)), (new Point(16, 4), new Point(4, 16))],
            cross.GetStrokes());
    }

    [AvaloniaFact]
    public void The_close_cross_rounds_its_size_to_whole_pixels()
    {
        var cross = Styled(new ImageLightbox.CloseGlyph(), fontSize: 20.6);

        cross.Measure(Size.Infinity);

        Assert.Equal(new Size(21, 21), cross.DesiredSize);
    }

    [AvaloniaFact]
    public void The_close_cross_is_measured_again_when_the_font_size_changes()
    {
        var cross = Styled(new ImageLightbox.CloseGlyph());
        cross.Measure(Size.Infinity);

        cross.SetValue(TextElement.FontSizeProperty, 10);

        Assert.False(cross.IsMeasureValid);
    }

    [AvaloniaFact]
    public void The_zoom_glyphs_are_a_plus_a_minus_and_four_corners()
    {
        var zoomIn = Styled(new ImageLightbox.ZoomGlyph(ImageLightbox.ZoomGlyphKind.ZoomIn), fontSize: 20);
        var zoomOut = Styled(new ImageLightbox.ZoomGlyph(ImageLightbox.ZoomGlyphKind.ZoomOut), fontSize: 20);
        var fit = Styled(new ImageLightbox.ZoomGlyph(ImageLightbox.ZoomGlyphKind.Fit), fontSize: 20);
        zoomIn.Measure(Size.Infinity);
        Assert.Equal(new Size(20, 20), zoomIn.DesiredSize);

        Assert.Equal([(new Point(4, 10), new Point(16, 10)), (new Point(10, 4), new Point(10, 16))], zoomIn.GetStrokes());
        Assert.Equal([(new Point(4, 10), new Point(16, 10))], zoomOut.GetStrokes());
        Assert.Equal(
            [
                (new Point(3, 8), new Point(3, 3)), (new Point(3, 3), new Point(8, 3)),
                (new Point(12, 3), new Point(17, 3)), (new Point(17, 3), new Point(17, 8)),
                (new Point(17, 12), new Point(17, 17)), (new Point(17, 17), new Point(12, 17)),
                (new Point(8, 17), new Point(3, 17)), (new Point(3, 17), new Point(3, 12)),
            ],
            fit.GetStrokes().Select(s => (Round(s.Start), Round(s.End))));
        var lines = Draw(fit).Children.Cast<GeometryDrawing>().ToList();
        Assert.Equal(8, lines.Count);
        Assert.All(lines, line => Assert.Same(Brushes.Red, line.Pen!.Brush));

        static Point Round(Point p) => new(Math.Round(p.X, 9), Math.Round(p.Y, 9));
    }
}
