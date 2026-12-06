// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using MarkView.Avalonia.Extensions;

namespace MarkView.Avalonia.Svg;

/// <summary>
/// Removes from an SVG what would make it read anything but itself. Svg.Skia loads the target of an
/// <c>&lt;image&gt;</c> or a <c>&lt;use&gt;</c> by itself, from <c>http(s)</c> or a local file, past the viewer's
/// <see cref="MarkdownViewer.UrlTransform"/>, <see cref="MarkdownViewer.ResourceResolver"/> and the document's own
/// rules for <c>file:</c> images: a document that can show an SVG could otherwise make the viewer send a request
/// anywhere, or read a network share, which signs in to it on Windows.
/// </summary>
/// <remarks>
/// Svg.Skia's own switches for this (<c>SvgDocument.ResolveExternalImages</c> and
/// <c>ResolveExternalElements</c>) are static, so turning them off would change every SVG the application loads.
/// </remarks>
internal static class SvgReferences
{
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    /// <summary>The most characters entities may expand to, as Svg.Skia's own parser allows.</summary>
    private const long MaxCharactersFromEntities = 10_000_000;

    /// <summary>How deep SVG images inside SVG images (<c>data:image/svg+xml</c>) are made safe; deeper ones are removed.</summary>
    private const int MaxDepth = 4;

    /// <summary>
    /// <paramref name="svg"/> (an SVG file, gzipped or not) as SVG text whose references stay inside it: an
    /// <c>href</c> to anything but a fragment (<c>#id</c>) or a <c>data:</c> image is removed, a
    /// <c>data:image/svg+xml</c> image is made safe in turn, and processing instructions (such as
    /// <c>&lt;?xml-stylesheet href?&gt;</c>) and the document type, after its entities are expanded, are removed.
    /// </summary>
    /// <exception cref="XmlException"><paramref name="svg"/> is not well-formed XML.</exception>
    public static byte[] Contain(byte[] svg) => Contain(svg, 0);

    private static byte[] Contain(byte[] svg, int depth)
    {
        var document = Load(svg);
        foreach (var node in document.DescendantNodes().Where(n => n is XProcessingInstruction or XDocumentType).ToList())
            node.Remove();
        foreach (var element in document.Descendants())
        {
            foreach (var href in element.Attributes().Where(IsHref).ToList())
            {
                if (Contained(href.Value, depth) is { } value)
                    href.Value = value;
                else
                    href.Remove();
            }
        }

        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { OmitXmlDeclaration = true, Encoding = new UTF8Encoding(false) }))
            document.Save(writer);
        return output.ToArray();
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
        return XDocument.Load(reader);
    }

    private static bool IsHref(XAttribute attribute) =>
        attribute.Name.LocalName == "href" && (attribute.Name.Namespace == XNamespace.None || attribute.Name.Namespace == XLink);

    /// <summary>The value an <c>href</c> keeps, or <c>null</c> when it is removed.</summary>
    private static string? Contained(string href, int depth)
    {
        var value = href.Trim();
        if (value.StartsWith('#'))
            return href;
        if (!value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!value.StartsWith("data:image/svg+xml", StringComparison.OrdinalIgnoreCase))
            return href;
        if (depth >= MaxDepth)
            return null;
        try
        {
            return "data:image/svg+xml;base64," + Convert.ToBase64String(Contain(DataUri.Decode(value), depth + 1));
        }
        catch (Exception e) when (e is XmlException or FormatException or InvalidDataException)
        {
            return null;
        }
    }
}
