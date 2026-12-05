// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Inlines;

using Xunit;

namespace MarkView.Avalonia.Tests.Rendering.Inlines;

/// <summary>
/// The symbols drawn for images: the broken-image glyph of a failed image and the zoom-in cursor (the
/// lightbox's own are in <see cref="ImageLightboxGlyphTests"/>).
/// </summary>
public class ImageGlyphTests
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

    [AvaloniaTheory]
    [InlineData(14, 16)]
    [InlineData(20, 23)]
    public void The_broken_image_glyph_is_a_square_a_little_taller_than_the_font_size(double fontSize, double size)
    {
        var glyph = Styled(new BrokenImageGlyph(), fontSize);

        glyph.Measure(Size.Infinity);

        Assert.Equal(new Size(size, size), glyph.DesiredSize);
    }

    [AvaloniaFact]
    public void The_broken_image_glyph_is_measured_again_when_the_font_size_changes()
    {
        var glyph = Styled(new BrokenImageGlyph());
        glyph.Measure(Size.Infinity);

        glyph.SetValue(TextElement.FontSizeProperty, 10);

        Assert.False(glyph.IsMeasureValid);
    }

    [AvaloniaFact]
    public void The_broken_image_glyph_strokes_its_outline_in_the_foreground_scaled_to_its_size()
    {
        var glyph = Styled(new BrokenImageGlyph(), fontSize: 14);

        var group = Draw(glyph);

        var scaled = Assert.IsType<DrawingGroup>(Assert.Single(group.Children));
        Assert.Equal(Matrix.CreateScale(1, 1), scaled.Transform!.Value);
        var drawing = Assert.IsType<GeometryDrawing>(Assert.Single(scaled.Children));
        Assert.Null(drawing.Brush);
        Assert.Same(Brushes.Red, drawing.Pen!.Brush);
        Assert.Equal(1.25, drawing.Pen.Thickness);
        Assert.Equal(new Rect(2, 2, 12, 12), drawing.Geometry!.Bounds);
        Assert.Same(glyph.Geometry, glyph.Geometry);
        Assert.Equal(new Rect(2, 2, 12, 12), glyph.Geometry.Bounds);
    }

    [AvaloniaFact]
    public void The_broken_image_glyph_scales_its_16_unit_drawing_to_its_size()
    {
        var glyph = Styled(new BrokenImageGlyph(), fontSize: 28);

        var scaled = Assert.IsType<DrawingGroup>(Assert.Single(Draw(glyph).Children));

        // 28 × 1.15 rounds to 32: twice the drawing's 16 units.
        Assert.Equal(Matrix.CreateScale(2, 2), scaled.Transform!.Value);
    }

    [AvaloniaFact]
    public void The_zoom_cursor_is_drawn_from_its_pixel_map()
    {
        Assert.All(ZoomCursor.Pixels, row => Assert.Equal(ZoomCursor.Pixels.Length, row.Length));
        Assert.Equal(new PixelPoint(8, 8), ZoomCursor.HotSpot);
        // The hot spot is the centre of the plus, inside the lens.
        Assert.Equal('#', ZoomCursor.Pixels[8][8]);

        var pixels = ZoomCursor.GetPixels();
        uint At(int x, int y) => unchecked((uint)pixels[y * 22 + x]);
        Assert.Equal(22 * 22, pixels.Length);
        Assert.Equal(0xFF000000, At(8, 8));
        Assert.Equal(0xFFFFFFFF, At(5, 1));
        Assert.Equal(0u, At(0, 0));
        Assert.Equal(0xFF000000, At(19, 18));
        Assert.Equal(0xFFFFFFFF, At(20, 20));
        Assert.Equal(0u, At(21, 21));

        // The headless platform keeps neither the pixels nor the size of a bitmap.
        using var bitmap = ZoomCursor.CreateBitmap();
        Assert.NotNull(bitmap);
    }

    [AvaloniaFact]
    public void The_zoom_cursor_is_created_once()
    {
        Assert.Same(ZoomCursor.Instance, ZoomCursor.Instance);
    }
}
