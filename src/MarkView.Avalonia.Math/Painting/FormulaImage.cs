// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Media;

namespace MarkView.Avalonia.Math.Painting;

/// <summary>
/// A typeset formula as a picture an <c>Image</c> shows: the vector shapes CSharpMath drew, in a box of
/// <see cref="Size"/> whose top left corner is the drawing's origin, so it scales without blurring.
/// </summary>
/// <remarks>
/// Unlike a <see cref="DrawingImage"/>, which is as large as the ink of its drawing, the box keeps the
/// formula's blank edges, so that formulas line up as CSharpMath placed them. The whole box is filled
/// with a transparent brush first, so that the pointer is over the formula anywhere in it, not only over
/// its ink: a zoomable formula shows its cursor and takes clicks between its glyphs too.
/// </remarks>
internal sealed class FormulaImage(Drawing drawing, Size size) : IImage
{
    /// <summary>The shapes of the formula.</summary>
    public Drawing Drawing => drawing;

    public Size Size => size;

    public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
    {
        if (sourceRect.Width <= 0 || sourceRect.Height <= 0)
            return;
        var transform = Matrix.CreateTranslation(-sourceRect.X, -sourceRect.Y)
            * Matrix.CreateScale(destRect.Width / sourceRect.Width, destRect.Height / sourceRect.Height)
            * Matrix.CreateTranslation(destRect.X, destRect.Y);
        context.FillRectangle(Brushes.Transparent, destRect);
        using (context.PushClip(destRect))
        using (context.PushTransform(transform))
            drawing.Draw(context);
    }
}
