// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Xml;

using Avalonia.Media;
using Avalonia.Svg.Skia;

using Svg.Model;

using SvgDocumentLoadOptions = Svg.SvgDocumentLoadOptions;
using SvgExternalResourcePolicy = Svg.SvgExternalResourcePolicy;

using MarkView.Avalonia.Extensions;
using MarkView.Avalonia.Rendering;

namespace MarkView.Avalonia.Svg;

/// <summary>
/// Loads SVG images from URLs ending in <c>.svg</c> (<c>avares://</c>, <c>file://</c>, <c>http(s)://</c> and the
/// application's own schemes, read through the viewer's <see cref="IResourceResolver"/>), from any
/// <c>http/https</c> URL (falling back to the bitmap loader when the response is not SVG), and from
/// <c>data:image/svg+xml</c> data URIs.
/// </summary>
public sealed class SvgImageLoader : IImageLoader
{

    public bool CanLoad(string url)
    {
        if (string.IsNullOrEmpty(url))
            return false;

        if (url.StartsWith("data:image/svg+xml", StringComparison.OrdinalIgnoreCase))
            return true;

        // Check extension — ignore query string
        var path = url.Split('?')[0];
        if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            return true;

        // Accept any absolute HTTP/HTTPS URL speculatively — LoadAsync will return null
        // if the response is not valid SVG, letting the bitmap fallback take over.
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            return true;

        return false;
    }

    public Task<IImage?> LoadAsync(string url, CancellationToken cancellationToken = default) =>
        LoadAsync(url, DefaultResourceResolver.Instance, cancellationToken);

    public async Task<IImage?> LoadAsync(string url, IResourceResolver resources, CancellationToken cancellationToken = default)
    {
        try
        {
            byte[] bytes;
            Uri? location = null;

            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                bytes = DataUri.Decode(url);
            }
            else
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out location))
                    return null;
                using var responseStream = await resources.OpenAsync(location, cancellationToken);
                if (responseStream is null)
                    return null;
                using var buffer = new MemoryStream();
                await responseStream.CopyToAsync(buffer, cancellationToken);
                bytes = buffer.ToArray();
            }

            // In a document, the images the SVG draws from other files are loaded under the document's rules.
            var drawn = resources is DocumentImageResources document
                ? await SvgImages.EmbedAsync(bytes, location, document, cancellationToken)
                : bytes;
            var source = await Task.Run(() => Load(drawn), cancellationToken);

            // SvgImage is an AvaloniaObject — must be created on the UI thread.
            // LoadAsync is always awaited from LoadImageAsync which starts on the Avalonia UI
            // thread, so the SynchronizationContext is captured and continuations resume there.
            var image = new SvgImage { Source = source };
            // A saved copy of the image is its own file.
            ImageExport.SetSvg(image, bytes);
            return image;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        // Stryker disable once Block : removing the body leaves an empty catch, and Stryker substitutes the default return value (null) for the missing return, which is exactly what the body returns
        catch (Exception e) when (e is HttpRequestException or IOException or XmlException or InvalidDataException) { return null; }
    }

    // Only what the SVG holds itself. Svg.Skia otherwise loads the targets of its references by itself (an
    // <image> or a <use> href, a url() in a clip-path, mask, filter or marker, in an attribute or in CSS), from
    // http(s) or a file, past the viewer's UrlTransform, its resource resolver and the document's rules for file:
    // images. The policy is the document's own: Svg.Skia's static switches would change every SVG the application loads.
    // In a document, SvgImages has written in beforehand the images the SVG draws from other files that the document
    // may load.
    private static SvgSource Load(byte[] svg)
    {
        using var stream = new MemoryStream(svg);
        return SvgSource.LoadFromStream(stream, SelfContained());
    }

    /// <summary>Svg.Skia parameters that keep an SVG from loading anything but itself and <c>data:</c> URLs.</summary>
    private static SvgParameters SelfContained() =>
        new(null, null, null, new SvgDocumentLoadOptions { ExternalResources = SvgExternalResourcePolicy.SameDocumentAndDataOnly });
}
