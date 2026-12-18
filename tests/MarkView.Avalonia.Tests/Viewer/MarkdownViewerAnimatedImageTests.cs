// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;

using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Tests.Shared;

using SkiaSharp;

using Xunit;

namespace MarkView.Avalonia.Tests.Viewer;

/// <summary>
/// Animated GIF and WebP images: loaded as animations, played in the viewer, and paused by
/// <see cref="MarkdownViewer.IsImageAnimationEnabled"/>. The test files have two 4×4 frames of 100 ms each: red,
/// then red with a blue square of 2×2 at the top left.
/// </summary>
public class MarkdownViewerAnimatedImageTests
{
    private const string Assets = "avares://MarkView.Avalonia.Tests/TestAssets/";

    private static byte[] Read(string name)
    {
        using var stream = AssetLoader.Open(new Uri(Assets + name));
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [AvaloniaTheory]
    [InlineData("animated.gif", true)]
    [InlineData("animated.webp", true)]
    [InlineData("still.gif", false)]
    public async Task An_animated_GIF_or_WebP_loads_as_an_animation_and_a_single_frame_as_a_bitmap(string name, bool animated)
    {
        var image = await new BitmapImageLoader().LoadAsync(Assets + name, TestContext.Current.CancellationToken);

        Assert.Equal(animated, image is AnimatedImage);
        Assert.Equal(animated, image is not Bitmap);
        // The headless platform's bitmaps have no size of their own.
        if (animated)
            Assert.Equal(new Size(4, 4), image!.Size);
    }

    [AvaloniaTheory]
    [InlineData("animated.gif")]
    [InlineData("animated.webp")]
    public void A_frame_is_composed_on_the_frames_before_it_in_any_order(string name)
    {
        using var frames = AnimationFrames.Create(SKData.CreateCopy(Read(name)))!;

        Assert.Equal(2, frames.Count);
        Assert.Equal(100, frames.Duration(0));
        foreach (var index in (int[])[1, 0, 1])
        {
            Assert.True(frames.Decode(index));
            Assert.Equal(index == 1 ? "blue" : "red", ColorOf(frames.PixelAt(0, 0)));
            Assert.Equal("red", ColorOf(frames.PixelAt(3, 3)));
        }
    }

    // The GIF's palette has no pure blue: #0000AA.
    private static string ColorOf(SKColor pixel) => (pixel.Red, pixel.Blue) switch
    {
        ( > 150, < 80) => "red",
        ( < 80, > 150) => "blue",
        _ => pixel.ToString(),
    };

    private static (Window Window, MarkdownViewer Viewer, Image Image) Show(string name)
    {
        var viewer = new MarkdownViewer { Markdown = $"![animation]({Assets}{name})" };
        var window = new Window { Width = 400, Height = 300, Content = viewer };
        window.Show();
        return (window, viewer, viewer.GetVisualDescendants().OfType<Image>().Single());
    }

    [AvaloniaFact]
    public async Task An_animation_plays_in_the_viewer()
    {
        var (window, _, image) = Show("animated.gif");

        await AsyncTestHelpers.WaitUntilAsync(() => image.Source is AnimatedImagePlayer);
        var player = (AnimatedImagePlayer)image.Source!;
        await AsyncTestHelpers.WaitUntilAsync(() => player.FrameIndex == 1);
        await AsyncTestHelpers.WaitUntilAsync(() => player.FrameIndex == 0);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Disabling_animation_pauses_on_the_frame_shown_and_enabling_it_resumes()
    {
        var (window, viewer, image) = Show("animated.webp");
        await AsyncTestHelpers.WaitUntilAsync(() => image.Source is AnimatedImagePlayer);
        var player = (AnimatedImagePlayer)image.Source!;
        await AsyncTestHelpers.WaitUntilAsync(() => player.FrameIndex == 1);

        viewer.IsImageAnimationEnabled = false;
        // Three frames' time.
        await AsyncTestHelpers.PumpAsync(30);
        Assert.Equal(1, player.FrameIndex);

        viewer.IsImageAnimationEnabled = true;
        await AsyncTestHelpers.WaitUntilAsync(() => player.FrameIndex == 0);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_animation_that_leaves_the_document_releases_its_frames_and_plays_again_when_it_comes_back()
    {
        var (window, viewer, image) = Show("animated.gif");
        await AsyncTestHelpers.WaitUntilAsync(() => image.Source is AnimatedImagePlayer);
        var player = (AnimatedImagePlayer)image.Source!;
        await AsyncTestHelpers.WaitUntilAsync(() => player.FrameIndex == 1);

        window.Content = null;
        await AsyncTestHelpers.WaitUntilAsync(() => !player.HoldsFrames);
        Assert.Equal(0, player.FrameIndex);

        window.Content = viewer;
        await AsyncTestHelpers.WaitUntilAsync(() => player.FrameIndex == 1);
        window.Close();
    }
}
