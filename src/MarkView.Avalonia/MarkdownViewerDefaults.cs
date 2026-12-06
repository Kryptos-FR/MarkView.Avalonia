// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Markdig;

using MarkView.Avalonia.Extensions;

namespace MarkView.Avalonia;

/// <summary>
/// Application-wide defaults applied to every <see cref="MarkdownViewer"/> render pass.
/// Set these once at startup (e.g. in <c>App.axaml.cs OnFrameworkInitializationCompleted</c>).
/// </summary>
/// <example>
/// <code>
/// // App.axaml.cs
/// MarkdownViewerDefaults.Pipeline = new MarkdownPipelineBuilder()
///     .UseGitHubExtensions()
///     .UseAbbreviations()
///     .Build();
/// MarkdownViewerDefaults.Extensions.Add(new SyntaxHighlightingExtension(theme));
/// </code>
/// </example>
public static class MarkdownViewerDefaults
{
    /// <summary>
    /// Global pipeline used by all <see cref="MarkdownViewer"/> instances that do not set their own
    /// <see cref="MarkdownViewer.Pipeline"/>. If <see langword="null"/>, the built-in default
    /// pipeline (<c>UseGitHubExtensions</c>) is used.
    /// </summary>
    public static MarkdownPipeline? Pipeline { get; set; }

    /// <summary>
    /// Extensions applied to every <see cref="MarkdownViewer"/> render pass, before per-instance
    /// extensions. The same extension object must not appear in both this list and an instance's
    /// <see cref="MarkdownViewer.Extensions"/> list; duplicate references are silently skipped.
    /// </summary>
    public static IList<IMarkViewExtension> Extensions { get; } = [];

    /// <summary>
    /// What opens documents and images for every <see cref="MarkdownViewer"/> that does not set its own
    /// <see cref="MarkdownViewer.ResourceResolver"/>, before the viewer's own loading of <c>avares://</c>,
    /// <c>file://</c> and <c>http(s)://</c> URLs. <see langword="null"/> (the default) uses only the viewer's
    /// own loading. Read at each render and each load of <see cref="MarkdownViewer.Source"/>.
    /// </summary>
    public static IResourceResolver? ResourceResolver { get; set; }

    /// <summary>
    /// Rewrites or drops the URL of each link and image for every <see cref="MarkdownViewer"/> that does
    /// not set its own <see cref="MarkdownViewer.UrlTransform"/>. <see langword="null"/> (the default) keeps
    /// every URL. Read at each render.
    /// </summary>
    public static MarkdownUrlTransform? UrlTransform { get; set; }

    /// <summary>
    /// The schemes of the links a <see cref="MarkdownViewer"/> opens with the platform's launcher when no
    /// <see cref="MarkdownViewer.LinkClicked"/> handler handled the click. Compared without regard to case.
    /// Defaults to <c>http</c>, <c>https</c> and <c>mailto</c>. A link of any other scheme still raises
    /// <see cref="MarkdownViewer.LinkClicked"/>, but nothing happens unless a handler opens it: the launcher
    /// hands a URL to whatever the operating system registered for its scheme, and <c>file:</c> links or
    /// installer protocols there can run programs. Add a scheme (e.g. <c>file</c>) only when the documents
    /// shown are trusted.
    /// </summary>
    public static ISet<string> LaunchableLinkSchemes { get; } =
        new HashSet<string>(["http", "https", "mailto"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The memory, in bytes, of the loaded images kept in memory and shared by every
    /// <see cref="MarkdownViewer"/>, so that rendering an image again (a document edited and
    /// re-rendered, a viewer recreated) neither downloads nor decodes it again. A bitmap counts 4 bytes
    /// per pixel, and any other image as much as a bitmap of its size. Images are keyed by their resolved
    /// URL and the image loaders in use; the least recently used one is evicted first. An image heavier
    /// than a tenth of the size is not cached, so the cache always has room for ten images. <c>0</c>
    /// disables the cache. Defaults to 100 MB. Lowering it evicts the images beyond the new size.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public static long ImageCacheSize
    {
        get => ImageCache.Shared.Capacity;
        set => ImageCache.Shared.Capacity = value;
    }

    /// <summary>
    /// The most pixels (width times height) a bitmap image may have for a <see cref="MarkdownViewer"/> to
    /// decode it. A larger one shows the image failure placeholder, read from its header before any pixel is
    /// decoded: a decoded bitmap takes 4 bytes per pixel, and a small file can claim a huge size (a 1.5 MB PNG
    /// of a single colour decodes to 1.6 GB). Defaults to 67,108,864 (64 megapixels, e.g. 8192 by 8192),
    /// which decodes to 256 MB. <see cref="long.MaxValue"/> removes the limit. Read at each image load.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public static long MaxImagePixels
    {
        get => s_maxImagePixels;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            s_maxImagePixels = value;
        }
    }

    private static long s_maxImagePixels = DefaultMaxImagePixels;

    internal const long DefaultMaxImagePixels = 64L * 1024 * 1024;

    /// <summary>
    /// Removes every image from the cache sized by <see cref="ImageCacheSize"/>, e.g. after the images
    /// behind some URLs have changed. Images already shown stay; the next render loads them again.
    /// </summary>
    public static void ClearImageCache() => ImageCache.Shared.Clear();
}
