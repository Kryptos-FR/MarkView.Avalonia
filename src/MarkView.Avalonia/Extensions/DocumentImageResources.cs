// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using MarkView.Avalonia.Rendering;

namespace MarkView.Avalonia.Extensions;

/// <summary>
/// The resolver a renderer gives its image loaders: it opens the document's images through <see cref="Resolver"/>,
/// and lets a loader open what an image references (the images an SVG draws) under the rules of the document's own
/// images: <see cref="Transform"/>, then <see cref="AvaloniaRenderer.MayLoadImage(string, Uri?)"/> for a document
/// from <see cref="Document"/>. Equal to another instance with equal parts, so that the <see cref="ImageCache"/>
/// shares images between renders of documents under the same rules, and only those.
/// </summary>
internal sealed record DocumentImageResources(IResourceResolver Resolver, MarkdownUrlTransform? Transform, Uri? Document) : IResourceResolver
{
    /// <summary>The most bytes read for one referenced image, as for a remote image of the document itself.</summary>
    internal const int MaxReferenceLength = 64 * 1024 * 1024;

    public Task<Stream?> OpenAsync(Uri uri, CancellationToken cancellationToken = default) => Resolver.OpenAsync(uri, cancellationToken);

    /// <summary>
    /// The address that <paramref name="href"/>, written in the image at <paramref name="image"/> (<c>null</c> for a
    /// <c>data:</c> image, whose relative references lead nowhere), leads to once resolved against it and passed
    /// through <see cref="Transform"/> as an image; <c>null</c> when the transform drops it or the document may not
    /// load it.
    /// </summary>
    public Uri? ResolveReference(string href, Uri? image)
    {
        href = href.Trim();
        // Against the image first: on Linux and macOS, .NET reads a rooted path on its own as a local file.
        Uri? target = image is not null && Uri.TryCreate(image, href, out var relative) ? relative
            : Uri.TryCreate(href, UriKind.Absolute, out var absolute) ? absolute
            : null;
        if (target is null)
            return null;
        var url = target.AbsoluteUri;
        if (Transform is { } transform)
        {
            if (transform(url, MarkdownUrlKind.Image) is not { } transformed)
                return null;
            url = transformed;
        }
        return AvaloniaRenderer.MayLoadImage(url, Document) && Uri.TryCreate(url, UriKind.Absolute, out var allowed) ? allowed : null;
    }

    /// <summary>
    /// The content of the image at <paramref name="uri"/>, which <see cref="ResolveReference"/> allowed, or <c>null</c>
    /// when it cannot be read or is over <see cref="MaxReferenceLength"/>.
    /// </summary>
    public async Task<byte[]?> ReadReferenceAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = await Resolver.OpenAsync(uri, cancellationToken).ConfigureAwait(false);
            if (stream is null)
                return null;
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxReferenceLength)
                    return null;
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }
        // Whatever the resolver throws is an image that cannot be read.
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }
}
