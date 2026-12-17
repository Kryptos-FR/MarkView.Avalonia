// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

using SkiaSharp;

namespace MarkView.Avalonia.Extensions;

/// <summary>
/// Decodes the frames of an animated GIF or WebP, one at a time, into a single buffer: a frame drawn over the
/// frames before it is composed on them, as the file says. Only the buffer's frame is held, so the memory does not
/// grow with the number of frames. Not thread-safe: one caller at a time.
/// </summary>
internal sealed class AnimationFrames : IDisposable
{
    private readonly SKCodec _codec;
    private readonly SKCodecFrameInfo[] _frames;
    private readonly SKImageInfo _info;
    private readonly SKBitmap _canvas;
    // The frame the canvas holds, -1 for none.
    private int _current = -1;

    private AnimationFrames(SKCodec codec)
    {
        _codec = codec;
        _frames = codec.FrameInfo;
        _info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        _canvas = new SKBitmap(_info);
    }

    /// <summary>The frames of the animation in <paramref name="data"/>, or <c>null</c> when it has fewer than two frames or cannot be decoded.</summary>
    public static AnimationFrames? Create(SKData data)
    {
        var codec = SKCodec.Create(data);
        if (codec is null)
            return null;
        if (codec.FrameCount < 2)
        {
            codec.Dispose();
            return null;
        }
        return new AnimationFrames(codec);
    }

    /// <summary>The number of frames.</summary>
    public int Count => _frames.Length;

    /// <summary>How many times the animation plays again after the first time; -1 for ever.</summary>
    public int Repetitions => _codec.RepetitionCount;

    /// <summary>The size of the animation, in pixels.</summary>
    public PixelSize Size => new(_info.Width, _info.Height);

    /// <summary>
    /// How long frame <paramref name="index"/> is shown, in milliseconds. As in browsers, a frame that asks for
    /// 10 ms or less is shown for 100 ms: such files expect it.
    /// </summary>
    public int Duration(int index) => _frames[index].Duration is var duration && duration > 10 ? duration : 100;

    /// <summary>A pixel of the buffer's frame, for tests.</summary>
    internal SKColor PixelAt(int x, int y) => _canvas.GetPixel(x, y);

    /// <summary>
    /// Decodes frame <paramref name="index"/> into the buffer, on the frame it holds when that one is a frame this
    /// one is drawn over, otherwise on the frames this one needs, decoded first. Returns whether it was decoded.
    /// </summary>
    public bool Decode(int index)
    {
        if (index == _current)
            return true;
        int prior;
        var required = _frames[index].RequiredFrame;
        if (required < 0)
        {
            _canvas.Erase(SKColors.Transparent);
            prior = -1;
        }
        // Skia composes on any frame from the required one on, but for one that restores the frame before it.
        else if (_current >= required && _current < index && _frames[_current].DisposalMethod != SKCodecAnimationDisposalMethod.RestorePrevious)
        {
            prior = _current;
        }
        else
        {
            if (!Decode(required))
                return false;
            prior = required;
        }

        var result = _codec.GetPixels(_info, _canvas.GetPixels(), _info.RowBytes, new SKCodecOptions(index, prior));
        // A truncated file still decodes the rows it has.
        _current = result is SKCodecResult.Success or SKCodecResult.IncompleteInput ? index : -1;
        return _current == index;
    }

    /// <summary>A bitmap of the animation's size, for <see cref="CopyTo"/>.</summary>
    public WriteableBitmap CreateBitmap() => new(Size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    /// <summary>Copies the buffer's frame into <paramref name="bitmap"/>, made by <see cref="CreateBitmap"/>.</summary>
    public void CopyTo(WriteableBitmap bitmap)
    {
        using var framebuffer = bitmap.Lock();
        // The platform may lay out the pixels its own way (the headless one does).
        var target = _info.WithColorType(framebuffer.Format == PixelFormat.Rgba8888 ? SKColorType.Rgba8888 : SKColorType.Bgra8888);
        using var pixels = _canvas.PeekPixels();
        pixels.ReadPixels(target, framebuffer.Address, framebuffer.RowBytes);
    }

    public void Dispose()
    {
        _canvas.Dispose();
        _codec.Dispose();
    }
}
