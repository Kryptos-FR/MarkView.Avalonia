// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

using MarkView.Avalonia.Rendering.Inlines;

namespace MarkView.Avalonia.Rendering;

/// <summary>
/// Makes a rendered image or diagram open in <see cref="MarkdownViewer"/>'s lightbox (see
/// <see cref="MarkdownViewer.IsImageZoomEnabled"/>).
/// </summary>
internal static class ImageZoom
{
    /// <summary>
    /// How many times its natural size the lightbox may enlarge the image to fit it: 1, never past its
    /// natural size, unless the picture is drawn as vectors.
    /// </summary>
    internal static readonly AttachedProperty<double> MaxFitEnlargementProperty =
        AvaloniaProperty.RegisterAttached<Image, double>("MaxFitEnlargement", typeof(ImageZoom), 1);

    internal static double GetMaxFitEnlargement(Image image) => image.GetValue(MaxFitEnlargementProperty);

    /// <summary>
    /// How far the lightbox's backing extends past the picture on each side, in the picture's natural size
    /// (so it scales with the zoom), for a picture drawn right up to its edges, such as a formula.
    /// </summary>
    internal static readonly AttachedProperty<Thickness> BackingPaddingProperty =
        AvaloniaProperty.RegisterAttached<Image, Thickness>("BackingPadding", typeof(ImageZoom));

    internal static Thickness GetBackingPadding(Image image) => image.GetValue(BackingPaddingProperty);

    internal static void SetBackingPadding(Image image, Thickness value) => image.SetValue(BackingPaddingProperty, value);

    /// <summary>
    /// What the lightbox paints behind the image, for a picture that is transparent where the document
    /// behind it shows through, such as a diagram.
    /// </summary>
    internal static readonly AttachedProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.RegisterAttached<Image, IBrush?>("Background", typeof(ImageZoom));

    internal static IBrush? GetBackground(Image image) => image.GetValue(BackgroundProperty);

    internal static void SetBackground(Image image, IBrush? value) => image.SetValue(BackgroundProperty, value);

    /// <summary>
    /// Makes a loaded image ask the renderer to zoom it when clicked, or when Enter or Space is pressed
    /// while it has focus. Screen readers see it as an image named by its alt text, whose help text
    /// (from the theme's <c>markdown-image-zoomable</c> style) says what it does.
    /// </summary>
    /// <param name="renderer">The renderer whose <see cref="AvaloniaRenderer.ImageZoomRequested"/> the image raises.</param>
    /// <param name="image">The image.</param>
    /// <param name="maxFitEnlargement">How many times its natural size the lightbox may enlarge the image to fit it.</param>
    internal static void MakeZoomable(AvaloniaRenderer renderer, Image image, double maxFitEnlargement = 1)
    {
        image.Cursor = ZoomCursor.Instance;
        image.Focusable = true;
        image.Classes.Add("markdown-image-zoomable");
        image.SetValue(MaxFitEnlargementProperty, maxFitEnlargement);
        // A Tab stop, so not decorative even without alt text.
        AutomationRoles.Set(image, AutomationControlType.Image);
        // A click, like a foldable alert header's (see CollapsibleAlert): the press implicitly captures
        // the pointer to the image, so the image sees no release once the viewer has turned the press
        // into a selection drag.
        image.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || image.Source is null
                || !new Rect(image.Bounds.Size).Contains(e.GetPosition(image)))
                return;
            renderer.OnImageZoomRequested(image);
            e.Handled = true;
        };
        image.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space) || image.Source is null) return;
            renderer.OnImageZoomRequested(image);
            e.Handled = true;
        };
    }
}
