// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Globalization;
using System.Text.RegularExpressions;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

using Markdig.Syntax.Inlines;

using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Parsing;

namespace MarkView.Avalonia.Rendering.Inlines;

/// <summary>
/// Renders a Markdig <see cref="LinkInline"/> as a <see cref="MarkdownHyperlink"/> span or image.
/// YouTube video links (produced by UseMediaLinks) are rendered as clickable thumbnails.
/// An image that cannot be loaded is replaced by a <c>markdown-image-failed</c> placeholder. With
/// <see cref="AvaloniaRenderer.IsLazyRenderingEnabled"/>, an image not cached yet starts loading once it nears the viewport.
/// A link whose URL <see cref="AvaloniaRenderer.UrlTransform"/> drops is written as its text alone, and an image
/// as its placeholder, without being loaded.
/// While <see cref="AvaloniaRenderer.IsProvisional"/> holds for a link or image (its address may still be
/// growing), a link keeps its text, class and title but gets no <see cref="MarkdownHyperlink.NavigateUri"/>,
/// and an image (a YouTube one included) is written as its alt text in a plain <see cref="Run"/>, nothing being loaded.
/// </summary>
public sealed partial class LinkInlineRenderer : AvaloniaObjectRenderer<LinkInline>
{

    // Matches the "=WxH" title produced by MarkdownViewer's preprocessor.
    [GeneratedRegex(@"^=(\d+)x(\d+)$")]
    private static partial Regex DimensionTitleRegex();

    [GeneratedRegex(@"(?:youtu\.be/|[?&]v=)([A-Za-z0-9_\-]{11})")]
    private static partial Regex YoutubeIdRegex();

    protected override void Write(AvaloniaRenderer renderer, LinkInline obj)
    {
        var provisional = renderer.IsProvisional(obj);
        if (obj.IsImage)
        {
            // The first image of a pair for each theme shows the second one too.
            if (ThemeImages.IsSecond(obj))
                return;
            if (provisional)
            {
                WriteProvisionalImage(renderer, obj);
                return;
            }
            var videoId = ExtractYoutubeId(obj.Url);
            if (videoId is not null)
            {
                WriteYoutubeEmbed(renderer, obj, videoId);
                return;
            }
            WriteImage(renderer, obj);
            return;
        }

        // So does the link around the first image, for a link around the second image only.
        if (obj.FirstChild is LinkInline { IsImage: true, NextSibling: null } onlyImage && ThemeImages.IsSecond(onlyImage))
            return;

        // A provisional address is still growing: the transform judges it once complete.
        var url = provisional ? null : renderer.ResolveUrl(obj.Url ?? string.Empty);
        if (!provisional && url is null)
        {
            renderer.WriteChildren(obj);
            return;
        }

        var hyperlink = new MarkdownHyperlink
        {
            NavigateUri = url is not null && Uri.TryCreate(url, UriKind.RelativeOrAbsolute, out var uri) ? uri : null,
            Title = string.IsNullOrEmpty(obj.Title) ? null : obj.Title,
        };
        hyperlink.Classes.Add("markdown-link");

        renderer.Push(hyperlink.Inlines);
        renderer.WriteChildren(obj);
        renderer.Pop();

        renderer.WriteInline(hyperlink);
    }

    /// <summary>
    /// Writes an image of the block that contains the end of the text as its alt text in a plain
    /// <see cref="Run"/>, or nothing without one: its address may still be growing, so nothing is loaded.
    /// </summary>
    private static void WriteProvisionalImage(AvaloniaRenderer renderer, LinkInline obj)
    {
        var altText = ExtractAltText(obj);
        if (!string.IsNullOrEmpty(altText))
            renderer.WriteInline(new Run(altText));
    }

    private static void WriteImage(AvaloniaRenderer renderer, LinkInline obj)
    {
        // The <img> of an HTML <picture> shows the address of the picture's source for the theme, if any. An
        // image marked for one theme (#gh-dark-mode-only, #gh-light-mode-only) shows nothing in the other one,
        // unless it starts a pair, which shows the second image there.
        var picture = obj.GetData(typeof(HtmlPicture)) as HtmlPicture;
        var mark = ThemeImages.MarkOf(obj);
        var partner = ThemeImages.PartnerOf(obj);
        string? UrlFor(bool dark)
        {
            if (picture is not null)
                return picture.UrlFor(dark) ?? obj.Url ?? string.Empty;
            if (mark is not { } markedDark || markedDark == dark)
                return ThemeImages.Unmarked(obj);
            return partner is null ? null : ThemeImages.Unmarked(partner);
        }
        var themed = picture is not null || mark is not null;
        // The address shown in the current theme (null: nothing in this theme), and what the URL transform
        // makes of it (null as well when it drops the address, which then shows the image's placeholder).
        var shown = UrlFor(IsDarkTheme());
        var url = shown is null ? null : renderer.ResolveUrl(shown, MarkdownUrlKind.Image);
        var dropped = shown is not null && url is null;
        var altText = ExtractAltText(obj);

        var image = new Image();
        ApplyResizeMode(image, renderer.ImageResizeMode);
        image.Classes.Add("markdown-image");

        if (!string.IsNullOrEmpty(altText))
        {
            ToolTip.SetTip(image, altText);
            AutomationProperties.SetName(image, altText);
        }
        else
        {
            // An image without alt text is treated as decorative, as browsers do with alt="".
            AutomationRoles.Hide(image);
        }
        MarkdownSelection.SetCopyText(image, altText);
        // Hidden in this theme: no source (so no size), and nothing for a screen reader.
        if (shown is null)
            AutomationRoles.Hide(image);

        // Apply explicit dimensions from =WxH title (set by MarkdownViewer's preprocessor), or from the
        // width and height attributes of an HTML <img>, either of which can be missing.
        var (width, height) = ExplicitSize(obj);
        if (width is not null || height is not null)
        {
            // MaxWidth/MaxHeight (not Width/Height) so the layout box itself shrinks to
            // the image's native resolution when it's smaller than the requested size —
            // Width/Height would hard-pin the arranged size regardless of StretchDirection.
            if (width is not null)
                image.MaxWidth = width.Value;
            if (height is not null)
                image.MaxHeight = height.Value;
            image.Stretch = Stretch.Uniform;
            // "=WxH" is a ceiling, never a forced upscale, regardless of ImageResizeMode.
            image.StretchDirection = StretchDirection.DownOnly;
        }

        if (!themed && dropped)
        {
            renderer.WriteInline(image);
            ShowFailurePlaceholder(renderer, image, altText);
            return;
        }

        image.Tag = url;
        // Can be saved, under the name its address gives it.
        if (url is not null)
            ImageExport.SetFileName(image, ImageExport.FileNameFromUrl(url));

        // Shows the placeholder of a themed image once it is written; set only for a themed image.
        Action? showDropped = null;
        if (!themed)
        {
            StartLoading(renderer, image, url, () => ShowFailurePlaceholder(renderer, image, altText));
        }
        else
        {
            // Assigned at once; the failure callback, which uses it through ApplyTheme, runs after a load.
            Action<string?> load = _ => { };
            load = StartLoading(renderer, image, url, Failed);
            ThemeTracking.ReapplyOnThemeChange(image, ApplyTheme);
            showDropped = Failed;

            void Failed()
            {
                // The placeholder follows the theme too: it gives the image back for another address.
                var placeholder = ShowFailurePlaceholder(renderer, image, altText);
                ThemeTracking.ReapplyOnThemeChange(placeholder, () =>
                {
                    if (placeholder.Parent is InlineUIContainer container)
                        container.Child = image;
                    ApplyTheme();
                });
            }

            void ApplyTheme()
            {
                var themedUrl = UrlFor(IsDarkTheme());
                var resolved = themedUrl is null ? null : renderer.ResolveUrl(themedUrl, MarkdownUrlKind.Image);
                image.Tag = resolved;
                if (resolved is not null)
                    ImageExport.SetFileName(image, ImageExport.FileNameFromUrl(resolved));
                load(resolved);
                if (themedUrl is null || string.IsNullOrEmpty(altText))
                    AutomationRoles.Hide(image);
                else
                    image.ClearValue(AutomationProperties.AccessibilityViewProperty);
                // The address for this theme was dropped by the URL transform.
                if (themedUrl is not null && resolved is null)
                    Failed();
            }
        }

        // An image inside a link opens the link instead.
        if (renderer.IsImageZoomEnabled && !IsInsideLink(obj))
            ImageZoom.MakeZoomable(renderer, image);

        renderer.WriteInline(image);
        // A themed image whose address for the current theme was dropped: its placeholder, which still
        // follows the theme.
        if (dropped)
            showDropped?.Invoke();
    }

    /// <summary>
    /// The size an image is capped to: the <see cref="HtmlImageSize"/> of an HTML <c>&lt;img&gt;</c>, or its
    /// "=WxH" title.
    /// </summary>
    private static (int? Width, int? Height) ExplicitSize(LinkInline obj)
    {
        if (obj.GetData(typeof(HtmlImageSize)) is HtmlImageSize size)
            return (size.Width, size.Height);
        if (!string.IsNullOrEmpty(obj.Title) && DimensionTitleRegex().Match(obj.Title) is { Success: true } dim)
            return (int.Parse(dim.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(dim.Groups[2].Value, CultureInfo.InvariantCulture));
        return (null, null);
    }

    private static bool IsInsideLink(LinkInline image)
    {
        for (var parent = image.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is LinkInline)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Replaces <paramref name="image"/>, which could not be loaded, with a <c>markdown-image-failed</c>
    /// placeholder: a broken-image glyph followed by the alt text, if any. It copies the same text as the
    /// image. A "=WxH" size hint does not size the placeholder, which keeps its own compact size: the hint
    /// only caps it, the alt text being cut with an ellipsis beyond the width.
    /// </summary>
    private static Border ShowFailurePlaceholder(AvaloniaRenderer renderer, Image image, string altText)
    {
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4 };
        content.Children.Add(new BrokenImageGlyph { VerticalAlignment = VerticalAlignment.Center });
        if (!string.IsNullOrEmpty(altText))
        {
            var text = new TextBlock
            {
                Text = altText,
                // Not the paragraph's wrapping, which the text would otherwise inherit.
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(text, 1);
            content.Children.Add(text);
        }

        var placeholder = new Border
        {
            Child = content,
            MaxWidth = image.MaxWidth,
            MaxHeight = image.MaxHeight,
            ClipToBounds = true,
            // The address, as on the image, for copying the selection as Markdown.
            Tag = image.Tag,
        };
        placeholder.Classes.Add("markdown-image-failed");
        renderer.ApplyTheme(placeholder, "MarkdownImageFailedTheme");
        MarkdownSelection.SetCopyText(placeholder, altText);
        // Named by its alt text, the theme's style saying that it could not be loaded; decorative without one.
        if (string.IsNullOrEmpty(altText))
        {
            AutomationRoles.Hide(placeholder);
        }
        else
        {
            AutomationRoles.Set(placeholder, AutomationControlType.Image);
            AutomationProperties.SetName(placeholder, altText);
        }

        // Written by AvaloniaRenderer.WriteInline, the image is the child of an InlineUIContainer.
        if (image.Parent is InlineUIContainer container)
            container.Child = placeholder;
        return placeholder;
    }

    private static string ExtractAltText(LinkInline obj)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in obj)
            if (c is LiteralInline literal) sb.Append(literal.Content.AsSpan());
        return sb.ToString();
    }

    private static void ApplyResizeMode(Image image, ImageResizeMode mode)
    {
        switch (mode)
        {
            case ImageResizeMode.Natural:
                image.Stretch = Stretch.None;
                break;
            case ImageResizeMode.Fill:
                image.Stretch = Stretch.Uniform;
                image.StretchDirection = StretchDirection.Both;
                break;
            case ImageResizeMode.ScaleDownToFit:
            default:
                image.Stretch = Stretch.Uniform;
                image.StretchDirection = StretchDirection.DownOnly;
                break;
        }
    }

    /// <summary>
    /// Arranges for <paramref name="url"/> to be loaded into <paramref name="image"/>. With
    /// <see cref="AvaloniaRenderer.IsLazyRenderingEnabled"/>, an image already in the shared
    /// <see cref="ImageCache"/> is shown at once and any other starts loading once
    /// <paramref name="image"/> comes within a screen of the viewport; otherwise loading starts once it
    /// is attached. Removing the image from the document cancels its load.
    /// </summary>
    /// <param name="url">The address to load, or <c>null</c> to show nothing until another address is given.</param>
    /// <returns>
    /// Switches the image to another address: loaded at once if the image would already have loaded (the
    /// image it shows stays until then), otherwise when it would have loaded. <c>null</c> removes the image
    /// shown, which leaves the image with no size.
    /// </returns>
    private static Action<string?> StartLoading(AvaloniaRenderer renderer, Image image, string? url, Action? failed = null)
    {
        CancellationTokenSource? cts = null;
        // Whether the image would have loaded by now: it was in the cache, near the viewport or attached.
        var due = false;
        if (renderer.IsLazyRenderingEnabled)
        {
            if (url is not null && renderer.MayLoadImage(url)
                && ImageCache.Shared.TryGet(url, renderer.ImageLoaders, renderer.EffectiveResourceResolver) is { } cached)
            {
                AnimatedImagePlayer.Show(image, cached);
                due = true;
            }
            else
            {
                ViewportTracking.RunWhenNearViewport(image, Start);
            }
        }
        else
        {
            // Deferring to AttachedToVisualTree avoids spurious cancellations from
            // Avalonia's layout passes that detach/reattach controls during initialisation.
            image.AttachedToVisualTree += (_, _) => Start();
        }
        // DetachedFromLogicalTree fires on genuine content replacement (e.g. Markdown property
        // change), unlike DetachedFromVisualTree which also fires during layout passes. Forgetting
        // the cancelled load lets the image load again if it is put back.
        image.DetachedFromLogicalTree += (_, _) =>
        {
            if (cts is null) return;
            cts.Cancel();
            cts = null;
            // Tracking ended when the cancelled load started: it starts again where the image lands.
            if (renderer.IsLazyRenderingEnabled && image.Source is null)
            {
                due = false;
                ViewportTracking.RunWhenNearViewport(image, Start);
            }
        };

        void Start()
        {
            // Guard against both "already loaded" and "load already in flight".
            // AttachedToVisualTree can fire multiple times during layout passes (a YouTube
            // thumbnail's Button > Grid > Image nesting amplifies this); without the second guard
            // the first in-flight task would be cancelled and a new one started, causing the image
            // to never load.
            if (image.Source != null || cts != null) return;
            due = true;
            if (url is null) return;
            cts = new CancellationTokenSource();
            _ = LoadImageAsync(renderer, image, url, cts.Token, failed);
        }

        return newUrl =>
        {
            if (newUrl == url) return;
            url = newUrl;
            cts?.Cancel();
            cts = null;
            if (url is null)
            {
                image.Source = null;
                return;
            }
            if (!due) return;
            cts = new CancellationTokenSource();
            _ = LoadImageAsync(renderer, image, url, cts.Token, failed);
        };
    }

    private static bool IsDarkTheme() => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    /// <summary>
    /// Loads <paramref name="url"/> into <paramref name="image"/> through the renderer's image loaders
    /// (index 0 first), reading through its resource resolver, and the shared <see cref="ImageCache"/>. Calls <paramref name="failed"/> when no
    /// loader returns an image or a loader throws, or when the document may not load the image
    /// (<see cref="AvaloniaRenderer.MayLoadImage"/>), but not when the load is cancelled.
    /// </summary>
    private static async Task LoadImageAsync(
        AvaloniaRenderer renderer,
        Image image,
        string url,
        CancellationToken cancellationToken,
        Action? failed = null)
    {
        IImage? loaded = null;
        if (!renderer.MayLoadImage(url))
        {
            failed?.Invoke();
            return;
        }
        try
        {
            loaded = await ImageCache.Shared.GetOrLoadAsync(url, renderer.ImageLoaders, cancellationToken, renderer.EffectiveResourceResolver);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        // Whatever a loader throws (an HTTP error, undecodable data, its own bug) is a failed load: this
        // task is never awaited, so nothing else would observe it.
        catch (Exception)
        {
        }

        if (loaded != null)
            AnimatedImagePlayer.Show(image, loaded);
        else
            failed?.Invoke();
    }

    private static string? ExtractYoutubeId(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var match = YoutubeIdRegex().Match(url);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static void WriteYoutubeEmbed(AvaloniaRenderer renderer, LinkInline obj, string videoId)
    {
        if (!Uri.TryCreate(obj.Url, UriKind.Absolute, out var videoUri)) return;
        if (renderer.TransformUrl(videoUri.ToString(), MarkdownUrlKind.Link) is not { } videoUrl
            || !Uri.TryCreate(videoUrl, UriKind.Absolute, out videoUri))
        {
            // Without its link, the thumbnail would be a picture nobody asked for: written as a dropped image.
            var image = new Image();
            image.Classes.Add("markdown-image");
            renderer.WriteInline(image);
            ShowFailurePlaceholder(renderer, image, ExtractAltText(obj));
            return;
        }

        var thumbnailUrl = renderer.TransformUrl($"https://img.youtube.com/vi/{videoId}/hqdefault.jpg", MarkdownUrlKind.Image);

        var thumbnail = new Image();
        thumbnail.Classes.Add("markdown-youtube-thumbnail");

        // Honour =WxH title syntax (same as regular images); falls back to theme dimensions.
        if (!string.IsNullOrEmpty(obj.Title))
        {
            var dim = DimensionTitleRegex().Match(obj.Title);
            if (dim.Success)
            {
                thumbnail.Width = int.Parse(dim.Groups[1].Value, CultureInfo.InvariantCulture);
                thumbnail.Height = int.Parse(dim.Groups[2].Value, CultureInfo.InvariantCulture);
                thumbnail.Stretch = Stretch.Uniform;
            }
        }

        var playOverlay = new TextBlock
        {
            Text = "▶",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        playOverlay.Classes.Add("markdown-youtube-play");
        renderer.ApplyTheme(playOverlay, "MarkdownYoutubePlayTheme");

        var overlayGrid = new Grid();
        overlayGrid.Classes.Add("markdown-youtube-overlay");
        renderer.ApplyTheme(overlayGrid, "MarkdownYoutubeOverlayTheme");

        var button = new Button { Content = overlayGrid };
        button.Classes.Add("markdown-youtube");
        button.Click += (_, _) => renderer.OnLinkClicked(videoUri.ToString());
        var altText = ExtractAltText(obj);
        MarkdownSelection.SetCopyText(button, altText);
        AutomationProperties.SetControlTypeOverride(button, AutomationControlType.Hyperlink);
        AutomationProperties.SetName(button, string.IsNullOrEmpty(altText) ? videoUri.ToString() : altText);

        // A thumbnail the URL transform dropped is never loaded.
        if (thumbnailUrl is not null)
            StartLoading(renderer, thumbnail, thumbnailUrl);

        overlayGrid.Children.Add(thumbnail);
        overlayGrid.Children.Add(playOverlay);
        renderer.WriteInline(button);
    }

}
