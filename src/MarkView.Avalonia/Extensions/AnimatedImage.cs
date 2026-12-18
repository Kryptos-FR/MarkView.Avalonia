// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

using SkiaSharp;

namespace MarkView.Avalonia.Extensions;

/// <summary>
/// An animated GIF or WebP, as <see cref="BitmapImageLoader"/> loads it. Drawn alone, it is its first frame; each
/// image of a document that shows it plays it on its own (<see cref="Rendering.AnimatedImagePlayer"/>), so the
/// <see cref="ImageCache"/> shares the file, not the playback.
/// </summary>
internal sealed class AnimatedImage : IImage
{
    private AnimatedImage(SKData data, Bitmap firstFrame, int[] durations, int repetitions)
    {
        Data = data;
        FirstFrame = firstFrame;
        Durations = durations;
        Repetitions = repetitions;
    }

    /// <summary>The file, which each player decodes on its own.</summary>
    public SKData Data { get; }

    /// <summary>The first frame, which the image draws.</summary>
    public Bitmap FirstFrame { get; }

    /// <summary>How long each frame is shown, in milliseconds (see <see cref="AnimationFrames.Duration"/>).</summary>
    public IReadOnlyList<int> Durations { get; }

    /// <summary>How many times the animation plays again after the first time; -1 for ever.</summary>
    public int Repetitions { get; }

    public Size Size => FirstFrame.Size;

    public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) => context.DrawImage(FirstFrame, sourceRect, destRect);

    /// <summary>Whether <paramref name="data"/> may be an animation: a GIF, or a WebP whose header says it is animated.</summary>
    public static bool MayBeAnimated(ReadOnlySpan<byte> data) =>
        data.Length >= 6 && (data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8))
        // The extended header's flags: bit 1 is the animation.
        || data.Length >= 21 && data[..4].SequenceEqual("RIFF"u8) && data[8..16].SequenceEqual("WEBPVP8X"u8) && (data[20] & 0x02) != 0;

    /// <summary>
    /// The animation in <paramref name="bytes"/>, or <c>null</c> when it has a single frame, cannot be decoded, or
    /// SkiaSharp's native library is missing (the bitmap decoder then shows it still).
    /// </summary>
    public static AnimatedImage? TryCreate(byte[] bytes)
    {
        try
        {
            var data = SKData.CreateCopy(bytes);
            using var frames = AnimationFrames.Create(data);
            if (frames is null || !frames.Decode(0))
                return null;
            var first = frames.CreateBitmap();
            frames.CopyTo(first);
            var durations = new int[frames.Count];
            for (var i = 0; i < durations.Length; i++)
                durations[i] = frames.Duration(i);
            return new AnimatedImage(data, first, durations, frames.Repetitions);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            return null;
        }
    }
}
