// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

using MarkView.Avalonia.Extensions;

namespace MarkView.Avalonia.Rendering;

/// <summary>
/// Plays an <see cref="AnimatedImage"/> in the <see cref="Image"/> that shows it, as that image's source: it redraws
/// the image at each frame, and raises <see cref="FrameChanged"/> for any other image that shows it too (the
/// lightbox). It plays while the image is in a
/// <see cref="MarkdownViewer"/> whose <see cref="MarkdownViewer.IsImageAnimationEnabled"/> is <c>true</c>, within the
/// viewport and effectively visible, and pauses on the frame it shows otherwise. Each frame is decoded on the thread
/// pool while the one before it is shown. When the image leaves the document, it releases its decoder and frames and
/// goes back to the first frame, which it plays from if the image comes back. It stops for good once the image shows
/// another source, or once the animation has played as many times as its file says.
/// </summary>
internal sealed class AnimatedImagePlayer : IImage
{
    private readonly AnimatedImage _animation;
    private readonly Image _image;
    // Made when the first frame after the first one is decoded, on the thread pool.
    private AnimationFrames? _frames;
    // The frame shown once the first one has been, which the animation itself draws.
    private WriteableBitmap? _shown;
    private MarkdownViewer? _viewer;
    private bool _running;
    private bool _inViewport = true;
    // The animation played to its end, or could not be decoded: it stays on the frame shown.
    private bool _ended;
    // The image left the document.
    private bool _detached;
    // The image shows another source.
    private bool _released;
    private int _plays;

    private AnimatedImagePlayer(AnimatedImage animation, Image image)
    {
        _animation = animation;
        _image = image;
    }

    /// <summary>
    /// Shows <paramref name="picture"/> in <paramref name="image"/>: an <see cref="AnimatedImage"/> through a player
    /// of its own, which plays it there, any other picture as it is.
    /// </summary>
    public static void Show(Image image, IImage picture)
    {
        if (picture is not AnimatedImage animation)
        {
            image.Source = picture;
            return;
        }
        var player = new AnimatedImagePlayer(animation, image);
        image.Source = player;
        image.AttachedToVisualTree += player.OnAttached;
        image.DetachedFromVisualTree += player.OnDetached;
        image.AttachedToLogicalTree += player.OnAttachedToDocument;
        image.DetachedFromLogicalTree += player.OnDetachedFromDocument;
        image.EffectiveViewportChanged += player.OnEffectiveViewportChanged;
        image.PropertyChanged += player.OnImagePropertyChanged;
        if (TopLevel.GetTopLevel(image) is not null)
            player.FindViewer();
    }

    /// <summary>Raised when the player shows another frame.</summary>
    public event EventHandler? FrameChanged;

    public Size Size => _animation.Size;

    /// <summary>The frame shown, for a saved copy of the image.</summary>
    public Bitmap CurrentFrame => _shown ?? _animation.FirstFrame;

    /// <summary>The index of the frame shown, for tests.</summary>
    internal int FrameIndex { get; private set; }

    /// <summary>Whether the player holds a decoder or a frame of its own, for tests.</summary>
    internal bool HoldsFrames => _frames is not null || _shown is not null;

    public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) =>
        context.DrawImage(CurrentFrame, sourceRect, destRect);

    private bool ShouldPlay => !_ended && !_detached && !_released && _inViewport && _viewer is { IsImageAnimationEnabled: true };

    private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e) => FindViewer();

    private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => ForgetViewer();

    private void OnAttachedToDocument(object? sender, LogicalTreeAttachmentEventArgs e)
    {
        _detached = false;
        Play();
    }

    // The document was replaced or rendered again, or virtualization took the image's block out.
    private void OnDetachedFromDocument(object? sender, LogicalTreeAttachmentEventArgs e)
    {
        _detached = true;
        if (!_running)
            ReleaseFrames();
    }

    private void FindViewer()
    {
        ForgetViewer();
        _viewer = _image.FindAncestorOfType<MarkdownViewer>();
        if (_viewer is not null)
            _viewer.PropertyChanged += OnViewerPropertyChanged;
        Play();
    }

    private void ForgetViewer()
    {
        if (_viewer is not null)
            _viewer.PropertyChanged -= OnViewerPropertyChanged;
        _viewer = null;
    }

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        var viewport = e.EffectiveViewport;
        var bounds = new Rect(_image.Bounds.Size);
        // Before its first arrange, the image has no size: it counts as in a viewport that is not empty.
        _inViewport = bounds.Width > 0 && bounds.Height > 0
            ? viewport.Intersects(bounds)
            : viewport.Width > 0 && viewport.Height > 0;
        Play();
    }

    private void OnViewerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == MarkdownViewer.IsImageAnimationEnabledProperty)
            Play();
    }

    private void OnImagePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != Image.SourceProperty || ReferenceEquals(e.NewValue, this))
            return;
        _image.AttachedToVisualTree -= OnAttached;
        _image.DetachedFromVisualTree -= OnDetached;
        _image.AttachedToLogicalTree -= OnAttachedToDocument;
        _image.DetachedFromLogicalTree -= OnDetachedFromDocument;
        _image.EffectiveViewportChanged -= OnEffectiveViewportChanged;
        _image.PropertyChanged -= OnImagePropertyChanged;
        ForgetViewer();
        _released = true;
        if (!_running)
            ReleaseFrames();
    }

    private void Play()
    {
        if (ShouldPlay && !_running)
            _ = RunAsync();
    }

    // Shows each frame for its duration while the next one is decoded, as long as the image should play. A pause
    // keeps the next frame decoded, and shows it a frame's duration after the animation plays again.
    private async Task RunAsync()
    {
        _running = true;
        try
        {
            var count = _animation.Durations.Count;
            while (ShouldPlay)
            {
                var next = (FrameIndex + 1) % count;
                var decode = Task.Run(() => (_frames ??= AnimationFrames.Create(_animation.Data))?.Decode(next) == true);
                await Task.WhenAll(Task.Delay(_animation.Durations[FrameIndex]), decode);
                if (!decode.Result)
                {
                    _ended = true;
                    break;
                }
                if (!ShouldPlay)
                    break;
                // Hidden by an ancestor (an inactive tab, a collapsed panel): waits a frame's duration again.
                if (!_image.IsEffectivelyVisible)
                    continue;

                _shown ??= _frames!.CreateBitmap();
                _frames!.CopyTo(_shown);
                FrameIndex = next;
                _image.InvalidateVisual();
                FrameChanged?.Invoke(this, EventArgs.Empty);
                if (next == count - 1 && _animation.Repetitions >= 0 && _plays++ >= _animation.Repetitions)
                    _ended = true;
            }
        }
        finally
        {
            _running = false;
            if (_detached || _released)
                ReleaseFrames();
        }
    }

    // Goes back to the first frame, which the animation draws, and to the start of the animation.
    private void ReleaseFrames()
    {
        _frames?.Dispose();
        _frames = null;
        if (_shown is null)
            return;
        _shown.Dispose();
        _shown = null;
        FrameIndex = 0;
        _plays = 0;
        _ended = false;
        _image.InvalidateVisual();
        FrameChanged?.Invoke(this, EventArgs.Empty);
    }
}
