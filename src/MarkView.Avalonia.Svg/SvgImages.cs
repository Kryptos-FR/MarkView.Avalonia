// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using MarkView.Avalonia.Extensions;

namespace MarkView.Avalonia.Svg;

/// <summary>
/// Loads the images an SVG draws from other files (<c>&lt;image href="…"&gt;</c>) the way the document loads its own
/// (<see cref="DocumentImageResources"/>), and writes them into the SVG as <c>data:</c> URLs, the only references
/// Svg.Skia is then allowed to follow. An image the document may not load is left out.
/// </summary>
internal static class SvgImages
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    /// <summary>How deep SVG images inside SVG images have their own images loaded.</summary>
    internal const int MaxDepth = 4;

    /// <summary>The most images loaded for one SVG, those of the SVG images it draws included.</summary>
    internal const int MaxImages = 32;

    /// <summary>The most characters entities may expand to, as Svg.Skia's own parser allows.</summary>
    private const long MaxCharactersFromEntities = 10_000_000;

    /// <summary>
    /// <paramref name="svg"/>, read from <paramref name="location"/> (<c>null</c> for a <c>data:</c> image), with the
    /// images it draws from other files written in, or <paramref name="svg"/> itself when it draws none.
    /// </summary>
    /// <exception cref="XmlException"><paramref name="svg"/> is not well-formed XML.</exception>
    public static Task<byte[]> EmbedAsync(byte[] svg, Uri? location, DocumentImageResources resources, CancellationToken cancellationToken) =>
        EmbedAsync(svg, location, resources, new Budget(), 0, cancellationToken);

    private static async Task<byte[]> EmbedAsync(byte[] svg, Uri? location, DocumentImageResources resources, Budget budget, int depth,
        CancellationToken cancellationToken)
    {
        // Most SVGs draw no image: they are not parsed twice.
        if (svg is not [0x1f, 0x8b, ..] && svg.AsSpan().IndexOf("image"u8) < 0)
            return svg;
        var document = await Task.Run(() => Load(svg), cancellationToken).ConfigureAwait(false);
        var references = document.Descendants(Svg + "image").SelectMany(e => e.Attributes().Where(IsHref))
            .Where(href => IsExternal(href.Value)).ToList();
        if (references.Count == 0)
            return svg;

        var loaded = new Dictionary<string, Task<string?>>();
        foreach (var href in references)
        {
            if (!loaded.ContainsKey(href.Value))
                loaded[href.Value] = budget.Take() ? EmbeddedAsync(href.Value, location, resources, budget, depth, cancellationToken) : Task.FromResult<string?>(null);
        }
        await Task.WhenAll(loaded.Values).ConfigureAwait(false);

        foreach (var href in references)
        {
            if (loaded[href.Value].Result is { } data)
                href.Value = data;
            else
                href.Remove();
        }
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { OmitXmlDeclaration = true, Encoding = new UTF8Encoding(false) }))
            document.Save(writer);
        return output.ToArray();
    }

    // The referenced image as a data: URL, or null when it is left out.
    private static async Task<string?> EmbeddedAsync(string href, Uri? location, DocumentImageResources resources, Budget budget, int depth,
        CancellationToken cancellationToken)
    {
        var image = resources.ResolveReference(href, location);
        if (image is null || await resources.ReadReferenceAsync(image, cancellationToken).ConfigureAwait(false) is not { } bytes)
            return null;
        if (BitmapType(bytes) is { } type)
            return $"data:{type};base64,{Convert.ToBase64String(bytes)}";
        if (depth + 1 >= MaxDepth)
            return null;
        try
        {
            var svg = await EmbedAsync(bytes, image, resources, budget, depth + 1, cancellationToken).ConfigureAwait(false);
            return "data:image/svg+xml;base64," + Convert.ToBase64String(svg);
        }
        catch (Exception e) when (e is XmlException or InvalidDataException)
        {
            return null;
        }
    }

    private static XDocument Load(byte[] svg)
    {
        using var input = new MemoryStream(svg);
        // An .svgz file.
        using Stream text = svg is [0x1f, 0x8b, ..] ? new GZipStream(input, CompressionMode.Decompress) : input;
        // Internal entities are expanded, up to a limit; nothing outside the file is read.
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            MaxCharactersFromEntities = MaxCharactersFromEntities,
        };
        using var reader = XmlReader.Create(text, settings);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    private static bool IsHref(XAttribute attribute) =>
        attribute.Name.LocalName == "href" && (attribute.Name.Namespace == XNamespace.None || attribute.Name.Namespace == XLink);

    // Fragments and data: URLs stay inside the SVG.
    private static bool IsExternal(string href)
    {
        var value = href.Trim();
        return value.Length > 0 && !value.StartsWith('#') && !value.StartsWith("data:", StringComparison.OrdinalIgnoreCase);
    }

    // The bitmap formats Skia decodes, by their signature; anything else is read as SVG.
    private static string? BitmapType(byte[] data) => data switch
    {
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x47, 0x49, 0x46, 0x38, ..] => "image/gif",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "image/webp",
        [0x42, 0x4D, ..] => "image/bmp",
        _ => null,
    };

    // Shared by an SVG and the SVG images it draws, so that nested images cannot multiply the loads.
    private sealed class Budget
    {
        private int _left = MaxImages;
        public bool Take() => Interlocked.Decrement(ref _left) >= 0;
    }
}
